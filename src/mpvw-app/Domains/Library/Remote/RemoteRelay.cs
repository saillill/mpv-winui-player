using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// Plays an authenticated remote file without ever handing mpv the credential.
///
/// <para><b>One relay, every protocol that has a secret.</b> The measurement that
/// forced this design was taken against WebDAV and it is not a WebDAV fact: mpv
/// re-sends a per-file <c>Authorization</c> header to whatever origin a 302 names
/// (measured with two servers on different ports - the second origin received the same
/// value), <c>--stream-lavf-o=max_redirects=0</c> stops that only by also breaking
/// legitimate same-origin redirects, and at <c>all=v</c> mpv logs the header verbatim.
/// A Jellyfin session token is the same kind of secret travelling the same way, so it
/// gets the same treatment. Two relays would be two places for those rules to drift,
/// which is why the WebDAV relay is now a thin adapter over this type rather than a
/// sibling.</para>
///
/// <para><b>What this does.</b> It starts a loopback HTTP server on a random port with
/// a random path token, and hands mpv a URL on <c>127.0.0.1</c>. The relay forwards each
/// request - including its <c>Range</c> header - to the real file with whatever headers
/// the caller's <see cref="RemoteRelayHeaders"/> adds, and refuses anything outside the
/// configured target that it did not itself issue. Redirects are answered by the relay:
/// it does not follow them, it reports them as a failure, because a redirect on a
/// playback URL is exactly the event this design must not let move the credential.</para>
///
/// <para><b>Relay rules, all of them load-bearing:</b></para>
/// <list type="bullet">
/// <item>Binds to <see cref="IPAddress.Loopback"/>: a relay reachable from the LAN
/// would be an open proxy to the collection.</item>
/// <item>Every request must carry the per-session token in the path. It is 32 random
/// bytes, compared ordinally: a page in a browser that guesses the port cannot use the
/// relay as a proxy.</item>
/// <item>The relay only ever forwards to the ONE URL it was created for. There is no
/// request path to remap, so there is nothing for a request to steer.</item>
/// <item><c>Range</c> and <c>If-Range</c> are forwarded so seeking costs the seek and
/// not the whole file; the response's status, <c>Content-Range</c> and
/// <c>Content-Length</c> are passed back so mpv's demuxer sees a normal 200 or 206.</item>
/// <item>The credential is attached per request from the caller's closure and is never
/// written to a field that a log or a header mpv can see would reach.</item>
/// <item>It stops when the session is disposed, or after <see cref="IdleTimeout"/>
/// with no request, so a relay cannot outlive the playback that opened it.</item>
/// </list>
///
/// <para><b>Anonymous sources do not use a relay.</b> A collection that accepts
/// anonymous requests is played by URL directly through the same player entry every
/// other file uses: no relay, no token, nothing extra to trust.</para>
///
/// <para><b>A relay with an owner re-asks before every forward.</b> Disposing a relay
/// is something the page can do, but only after the change that makes it wrong has
/// reached the page - and between an Edit in the source manager and the next repaint
/// the socket is still listening with a closure that holds the previous credential.
/// So a caller may name an owner and pass a predicate: <see cref="TryStart(Uri?,
/// RemoteRelayHeaders?, object, Func{object, bool})"/> stores both, and each forwarded
/// request first asks whether that owner is still the one it was opened for. A relay
/// whose owner has changed answers 410 and contacts nothing, which is the same
/// guarantee <see cref="DisposeAsync"/> gives without waiting for the page to notice.
/// The predicate runs on a socket thread, so it must be a question about values -
/// the Emby path passes <see cref="EmbyRelayAuthority"/>, which never touches a
/// WinUI element.</para>
/// </summary>
internal sealed partial class RemoteRelay : IAsyncDisposable
{
    /// <summary>
    /// How long the relay waits for a request before it gives up and closes.
    ///
    /// <para>Five minutes: mpv opens the URL when it starts the file and again when it
    /// seeks past what it buffered, and a paused video can sit for a long time between
    /// those. Long enough not to strand a paused file, short enough that a relay whose
    /// player has gone is not permanent.</para>
    /// </summary>
    internal static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(5);

    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        // The relay is the ONLY hop that may add the credential, so it must not let a
        // second hop name itself with a 3xx. Also refused for the reason measured in
        // the WebDAV round: a redirect is how a credential changes origin.
        AllowAutoRedirect = false,
        UseProxy = false,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(10),
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private readonly TcpListener _listener;
    private readonly Uri _target;
    private readonly RemoteRelayHeaders? _headers;
    private readonly string _token;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _acceptLoop;
    private readonly DateTimeOffset _createdAt = DateTimeOffset.Now;

    /// <summary>
    /// The thing this relay was opened for, and the question that says whether it still is.
    ///
    /// <para>Both null for a relay started without an owner (WebDAV, Jellyfin, and the tests
    /// that drive the engine directly): those have no authority that can be edited away
    /// between a click and a repaint, so they keep the pre-existing behaviour exactly.</para>
    /// </summary>
    private readonly object? _owner;
    private readonly Func<object, bool>? _ownerIsCurrent;

    private DateTimeOffset _lastUsedAt;
    private int _disposed;

    private RemoteRelay(
        Uri target,
        RemoteRelayHeaders? headers,
        object? owner = null,
        Func<object, bool>? ownerIsCurrent = null)
    {
        _target = target;
        _headers = headers;
        _owner = owner;
        _ownerIsCurrent = owner is not null ? ownerIsCurrent : null;
        _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start(backlog: 8);

        var endpoint = (IPEndPoint)_listener.LocalEndpoint;

        Url = new Uri($"http://127.0.0.1:{endpoint.Port}/{_token}/{Uri.EscapeDataString(
            System.IO.Path.GetFileName(target.AbsolutePath))}");

        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>The URL to hand the player. Loopback, plus this session's token.</summary>
    internal Uri Url { get; }

    /// <summary>The file this relay serves. Never more than one.</summary>
    internal Uri Target => _target;

    /// <summary>When this session was created, for the tests and the log.</summary>
    internal DateTimeOffset CreatedAt => _createdAt;

    /// <summary>True while the relay is accepting requests.</summary>
    internal bool IsRunning => Volatile.Read(ref _disposed) == 0;

    /// <summary>
    /// Starts a relay for one URL, or null when the target is not a usable URL.
    ///
    /// <para><paramref name="headers"/> may be null: an anonymous target still gets a
    /// relay when the caller asks for one, which is what makes the playback path
    /// identical for both. The page does not ask - see the class notes.</para>
    /// </summary>
    internal static RemoteRelay? TryStart(Uri? target, RemoteRelayHeaders? headers) =>
        TryStart(target, headers, owner: null, ownerIsCurrent: null);

    /// <summary>
    /// Starts a relay bound to an owner, or null when the target is not a usable URL or no
    /// predicate was supplied for the owner.
    ///
    /// <para><b>An owner without a predicate is refused rather than ignored.</b> The caller
    /// that passes one is asking for the re-check on every forward; silently starting an
    /// unowned relay would grant exactly the lifetime the caller was trying to refuse, and
    /// it would look like it worked. Refusing returns null, which every caller already
    /// handles as "no relay" - the playback is reported as failed instead of outliving its
    /// authority.</para>
    /// </summary>
    internal static RemoteRelay? TryStart(
        Uri? target,
        RemoteRelayHeaders? headers,
        object? owner,
        Func<object, bool>? ownerIsCurrent)
    {
        if (owner is not null && ownerIsCurrent is null)
            return null;

        if (target is null || !target.IsAbsoluteUri || target.Scheme is not ("http" or "https"))
            return null;

        try
        {
            return new RemoteRelay(target, headers, owner, ownerIsCurrent);
        }
        catch (SocketException)
        {
            // No loopback socket available: the caller falls back to a direct URL,
            // which is correct for an anonymous target and an honest failure for one
            // that needs a credential.
            return null;
        }
    }

    private async Task AcceptLoopAsync()
    {
        var token = _stopping.Token;

        while (!token.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
                idle.CancelAfter(IdleTimeout);

                client = await _listener.AcceptTcpClientAsync(idle.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Either the caller disposed the session or it went idle. Both end
                // the same way: stop accepting.
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                break;
            }

            _lastUsedAt = DateTimeOffset.Now;

            _ = Task.Run(() => ServeAsync(client, token));
        }

        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken token)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 15000;
                client.SendTimeout = 15000;

                await using var stream = client.GetStream();

                var request = await ReadRequestAsync(stream, token).ConfigureAwait(false);

                if (request is null)
                    return;

                if (!IsAuthorisedRequest(request.Path))
                {
                    await WriteStatusAsync(stream, 404, "Not Found", token).ConfigureAwait(false);

                    return;
                }

                if (!IsStillAuthorised())
                {
                    // The owner this relay was opened for is not the current one: it was
                    // removed, repointed, switched to another protocol, signed in as somebody
                    // else, or its token was replaced. 410 rather than 404, because the URL is
                    // not a guess - it is this session's own URL, and what ended is the grant
                    // behind it. Nothing is forwarded, so the previous account's token never
                    // reaches the server on a socket that was opened for it.
                    await WriteStatusAsync(stream, 410, "Gone", token).ConfigureAwait(false);

                    return;
                }

                await ForwardAsync(stream, request, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (System.IO.IOException)
            {
                // The player closed the socket mid-response: normal when seeking.
            }
            catch (SocketException)
            {
            }
        }
    }

    /// <summary>
    /// True when the request path carries this session's token and nothing else is
    /// being asked of the relay.
    ///
    /// <para>Compared ordinally and on the whole first segment: a path that only
    /// STARTS with the token is a different path, and accepting it would let a caller
    /// append anything it liked to a URL that reaches the collection.</para>
    /// </summary>
    private bool IsAuthorisedRequest(string path)
    {
        var trimmed = path.StartsWith('/') ? path[1..] : path;
        var slash = trimmed.IndexOf('/');
        var segment = slash < 0 ? trimmed : trimmed[..slash];

        return segment.Equals(_token, StringComparison.Ordinal);
    }

    /// <summary>
    /// True when this relay may still forward: no owner was named, or the owner is still the
    /// one the relay was opened for.
    ///
    /// <para><b>The predicate is a fact, not an intention.</b> It is called on the socket
    /// thread for every request, and a throw is treated as "no" - a predicate that reached a
    /// credential store that refused, or a list that was replaced mid-enumeration, must fail
    /// the forward rather than escape as an unobserved task exception and leave the player
    /// waiting on a connection that never answers.</para>
    /// </summary>
    private bool IsStillAuthorised()
    {
        if (_owner is null || _ownerIsCurrent is null)
            return true;

        try
        {
            return _ownerIsCurrent(_owner);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task ForwardAsync(
        NetworkStream stream,
        RelayRequest request,
        CancellationToken token)
    {
        using var forward = new HttpRequestMessage(new HttpMethod(request.Method), _target);

        if (request.Range is { Length: > 0 } range)
        {
            // The whole point of the relay: a seek becomes a range request on the
            // collection, so seeking a two-hour file costs one range and not the file.
            if (RangeHeaderValue.TryParse(range, out var parsed))
                forward.Headers.Range = parsed;
        }

        if (request.IfRange is { Length: > 0 } ifRange)
        {
            if (EntityTagHeaderValue.TryParse(ifRange, out var tag))
                forward.Headers.IfRange = new RangeConditionHeaderValue(tag);
            else if (DateTimeOffset.TryParse(ifRange, out var when))
                forward.Headers.IfRange = new RangeConditionHeaderValue(when);
        }

        // Per request, from the caller's closure. The header exists on this message and
        // nowhere else - not on a default header collection, not on the handler. Either
        // way mpv never sees it: the player only ever talks to 127.0.0.1.
        _headers?.Apply(forward);

        HttpResponseMessage response;

        try
        {
            response = await Client
                .SendAsync(forward, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            await WriteStatusAsync(stream, 502, "Bad Gateway", token).ConfigureAwait(false);

            return;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            await WriteStatusAsync(stream, 504, "Gateway Timeout", token).ConfigureAwait(false);

            return;
        }

        using (response)
        {
            var status = (int)response.StatusCode;

            if (status is 301 or 302 or 303 or 307 or 308)
            {
                // Not followed. The server answered with a move, and following it is
                // the measured way a credential changes origin. Reported as a failure
                // the player will show as a load error.
                await WriteStatusAsync(stream, 502, "Bad Gateway", token).ConfigureAwait(false);

                return;
            }

            using var upstream = await response.Content
                .ReadAsStreamAsync(token)
                .ConfigureAwait(false);

            await WriteResponseAsync(stream, response, upstream, token).ConfigureAwait(false);
        }
    }

    private static async Task WriteResponseAsync(
        NetworkStream stream,
        HttpResponseMessage response,
        System.IO.Stream body,
        CancellationToken token)
    {
        var header = new StringBuilder();

        header.Append("HTTP/1.1 ").Append((int)response.StatusCode).Append(' ')
            .Append(response.ReasonPhrase ?? "OK").Append("\r\n");

        if (response.Content.Headers.ContentType is { } contentType)
            header.Append("Content-Type: ").Append(contentType).Append("\r\n");

        if (response.Content.Headers.ContentLength is { } length)
            header.Append("Content-Length: ").Append(length).Append("\r\n");

        if (response.Content.Headers.ContentRange is { } contentRange)
            header.Append("Content-Range: ").Append(contentRange).Append("\r\n");

        if (response.Headers.AcceptRanges.Count > 0)
            header.Append("Accept-Ranges: ").Append(string.Join(", ", response.Headers.AcceptRanges))
                .Append("\r\n");

        if (response.Headers.ETag is { } etag)
            header.Append("ETag: ").Append(etag).Append("\r\n");

        if (response.Content.Headers.LastModified is { } modified)
            header.Append("Last-Modified: ")
                .Append(modified.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                .Append("\r\n");

        // Connection: close, because mpv is free to seek by opening another connection
        // and keeping this one alive would leave a socket per abandoned seek.
        header.Append("Connection: close\r\n\r\n");

        var head = Encoding.ASCII.GetBytes(header.ToString());
        await stream.WriteAsync(head, token).ConfigureAwait(false);

        var buffer = new byte[64 * 1024];

        while (true)
        {
            var read = await body.ReadAsync(buffer, token).ConfigureAwait(false);

            if (read <= 0)
                break;

            await stream.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
        }
    }

    private static async Task WriteStatusAsync(
        NetworkStream stream,
        int code,
        string reason,
        CancellationToken token)
    {
        var body = Encoding.UTF8.GetBytes(reason);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {code} {reason}\r\nContent-Length: {body.Length}\r\n"
            + "Content-Type: text/plain; charset=utf-8\r\nConnection: close\r\n\r\n");

        await stream.WriteAsync(head, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
    }

    /// <summary>One relayed request: the little of HTTP this relay needs to understand.</summary>
    internal sealed record RelayRequest(
        string Method,
        string Path,
        string? Range,
        string? IfRange);

    /// <summary>
    /// Reads a request head and discards any body.
    ///
    /// <para>Deliberately not a general HTTP parser: this only ever receives requests
    /// mpv makes for one file, so it needs the method, the path, two headers and the
    /// end of the head. A malformed head ends the connection (null), which the caller
    /// reports as nothing to do.</para>
    /// </summary>
    internal static async Task<RelayRequest?> ReadRequestAsync(
        System.IO.Stream stream,
        CancellationToken token)
    {
        var head = new StringBuilder();
        var one = new byte[1];
        var budget = 64 * 1024;

        while (head.Length < budget)
        {
            var read = await stream.ReadAsync(one, token).ConfigureAwait(false);

            if (read <= 0)
                return null;

            head.Append((char)one[0]);

            if (head.Length >= 4
                && head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n')
            {
                break;
            }
        }

        var lines = head.ToString().Split("\r\n");

        if (lines.Length == 0)
            return null;

        var requestLine = lines[0].Split(' ');

        if (requestLine.Length < 2)
            return null;

        string? range = null;
        string? ifRange = null;

        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];

            if (line.Length == 0)
                continue;

            var colon = line.IndexOf(':');

            if (colon <= 0)
                continue;

            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();

            if (name.Equals("Range", StringComparison.OrdinalIgnoreCase))
                range = value;
            else if (name.Equals("If-Range", StringComparison.OrdinalIgnoreCase))
                ifRange = value;
        }

        return new RelayRequest(requestLine[0], requestLine[1], range, ifRange);
    }

    /// <summary>
    /// Stops accepting, closes the socket, and gives the accept loop a moment to
    /// leave. Safe to call twice.
    ///
    /// <para><b>It also removes this session's URL from mpv's recent list.</b> That
    /// list is written by the bundled <c>recentmenu.lua</c>, which records whatever URL
    /// mpv played - and a relay URL is dead the moment this method returns. Measured
    /// consequence without this: about a dozen <c>127.0.0.1:&lt;port&gt;/&lt;token&gt;/file.mp4</c>
    /// entries accumulated in one acceptance run, every one of them unplayable, which
    /// is a "recently played" menu full of rows that do nothing. The entry carries no
    /// credential, so this is not a disclosure fix; it is what keeps the list honest.
    /// The prune is by exact token, so it cannot touch a URL the person saved.</para>
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        try
        {
            _stopping.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
        }

        try
        {
            await _acceptLoop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
        catch (OperationCanceledException)
        {
        }

        _stopping.Dispose();

        PruneRecentEntries();
    }

    /// <summary>
    /// Removes this session's URL from <c>recent.json</c>, if that file is where mpv
    /// keeps its list and it parses.
    ///
    /// <para>Best effort by design: the file is mpv's, not this app's, and refusing to
    /// shut a relay down because a JSON file was locked would be a worse failure than
    /// the clutter it prevents. Every step swallows its own error and the next playback
    /// starts a fresh session regardless.</para>
    /// </summary>
    private void PruneRecentEntries()
    {
        foreach (var candidate in KnownRecentPaths())
            RemoveTokenEntries(candidate, "/" + _token + "/");
    }

    /// <summary>
    /// Where mpv's recent list lives for this install. One place, so the prune and the
    /// test that exercises it cannot disagree about the path.
    /// </summary>
    internal static IEnumerable<string> KnownRecentPaths()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrEmpty(local))
            yield break;

        yield return System.IO.Path.Combine(
            local, "mpv-winui", "mpv-winui", "mpv", "recent.json");
    }

    /// <summary>
    /// Drops every entry whose serialized form contains <paramref name="marker"/>.
    ///
    /// <para>By exact token segment rather than by <c>127.0.0.1</c>: the marker is this
    /// session's 32 random bytes with slashes around it, so it cannot match another
    /// session's entry and cannot match a URL the person saved by hand.</para>
    ///
    /// <para>Internal and static so a test can drive it with a temporary file; the
    /// disposal path calls the same method.</para>
    /// </summary>
    internal static int RemoveTokenEntries(string path, string marker)
    {
        // An empty marker matches every entry, so it is refused rather than obeyed:
        // "remove this token's rows" with no token means "remove everything", and the
        // only caller that could pass one is a bug this must not turn into a wiped
        // recent list.
        if (string.IsNullOrEmpty(marker))
            return 0;

        string text;

        try
        {
            if (!System.IO.File.Exists(path))
                return 0;

            text = System.IO.File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            return 0;
        }

        if (!text.Contains(marker, StringComparison.Ordinal))
            return 0;

        System.Text.Json.Nodes.JsonNode? root;

        try
        {
            root = System.Text.Json.Nodes.JsonNode.Parse(text);
        }
        catch (System.Text.Json.JsonException)
        {
            return 0;
        }

        if (root is not System.Text.Json.Nodes.JsonArray array)
            return 0;

        var removed = 0;

        for (var index = array.Count - 1; index >= 0; index--)
        {
            if (array[index]?.ToJsonString()?.Contains(marker, StringComparison.Ordinal) == true)
            {
                array.RemoveAt(index);
                removed++;
            }
        }

        if (removed == 0)
            return 0;

        try
        {
            System.IO.File.WriteAllText(path, array.ToJsonString());
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            return 0;
        }

        return removed;
    }
}

/// <summary>
/// The headers one protocol needs on a relayed request: the whole of what a relay has
/// to know about a credential, and the seam that lets WebDAV and Jellyfin share one
/// relay without either of them knowing what the other's secret looks like.
///
/// <para><b>Applied to a message, not stored as a default.</b> A handler-level default
/// header would be sent to whatever host a later request names; this is called once per
/// forwarded request, on that request's own message, from a closure the caller owns.</para>
/// </summary>
internal sealed class RemoteRelayHeaders(Action<HttpRequestMessage> apply)
{
    private readonly Action<HttpRequestMessage> _apply = apply
        ?? throw new ArgumentNullException(nameof(apply));

    internal void Apply(HttpRequestMessage request) => _apply(request);
}
