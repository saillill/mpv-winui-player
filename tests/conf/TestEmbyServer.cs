using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Tests;

/// <summary>
/// A minimal Emby server for the tests that need a real socket.
///
/// <para><b>Why a server in the test assembly rather than a mock.</b> Everything that can go
/// wrong in this client is an HTTP fact: the <c>/emby/</c> prefix a route must carry, a 401
/// arriving instead of a JSON error, a redirect that must not be followed, the two documented
/// token transports, a Range request answered with a 206 and a Content-Range. Faking
/// <see cref="System.Net.Http.HttpMessageHandler"/> would test the fake's idea of the protocol.
/// This server speaks it, on loopback, on a port the operating system picks.</para>
///
/// <para><b>What is measured and what is documented.</b> Unlike <c>TestJellyfinServer</c>, whose
/// default bodies were copied from a real 10.11.8 server, every shape here comes from Emby's
/// published REST documentation: the <c>AuthenticationResult</c> with <c>AccessToken</c>,
/// <c>ServerId</c> and <c>User</c>; the user-view list; a <c>QueryResult</c> of
/// <c>BaseItemDto</c>; a <c>PlaybackInfo</c> with <c>MediaSources</c>. The mock is therefore
/// evidence that the CLIENT follows the documentation, and it is not evidence that a real Emby
/// server answers this way. That distinction is the whole point of the round-2 checklist.</para>
///
/// <para><b>The <c>/emby/</c> prefix is enforced, not assumed.</b> A request that reaches the
/// server without it is answered 404, exactly as a real deployment would - so a client that
/// composed Jellyfin-shaped routes would fail every test here rather than pass by luck.</para>
///
/// <para><b>What it records.</b> Every request: method, path, query, both token headers as
/// received, the <c>Range</c> header, and whether a token appeared anywhere in the URL. The last
/// one exists because "the token never goes in a query" is a rule this client is supposed to
/// keep, and a test has to be able to see it broken.</para>
/// </summary>
internal sealed class TestEmbyServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _loop;

    internal TestEmbyServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start(backlog: 32);

        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>The port the OS gave this server.</summary>
    internal int Port { get; }

    /// <summary><c>http://127.0.0.1:&lt;port&gt;</c>: an Emby SERVER address, not an API address.</summary>
    internal string BaseUrl => $"http://127.0.0.1:{Port}";

    /// <summary>
    /// The address a person would type for this deployment: the origin plus whatever Base URL
    /// path it is configured under. Use this when a test needs a credential whose identity
    /// includes the sub-path.
    /// </summary>
    internal string ServerAddress =>
        BaseUrl + (BaseUrlPath.EndsWith('/') ? BaseUrlPath : BaseUrlPath + "/");

    /// <summary>
    /// A Base URL sub-path, so a sub-path deployment is exercised for real. The API root is this
    /// plus <c>/emby/</c>.
    /// </summary>
    internal string BaseUrlPath { get; set; } = "/";

    /// <summary>The token this server accepts, or null to accept any non-empty one.</summary>
    internal string? RequiredToken { get; set; }

    /// <summary>When set, every request answers this status with no body.</summary>
    internal int? ForcedStatus { get; set; }

    /// <summary>When set, every request answers a 302 to this URL.</summary>
    internal string? RedirectTo { get; set; }

    /// <summary>When true, the server accepts and then never answers, so a deadline ends the call.</summary>
    internal bool NeverAnswers { get; set; }

    /// <summary>When set, a stream route answers this body, honouring Range.</summary>
    internal byte[]? StreamBody { get; set; }

    /// <summary>Routes: "METHOD /route" to a handler returning (status, body).</summary>
    internal Dictionary<string, Func<EmbyRequest, (int Status, string Body)>> Routes { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The users this server will authenticate, by name to password.</summary>
    internal Dictionary<string, string> Users { get; } = new(StringComparer.Ordinal);

    /// <summary>The token minted per user name.</summary>
    internal Dictionary<string, string> Tokens { get; } = new(StringComparer.Ordinal);

    /// <summary>The user id per user name.</summary>
    internal Dictionary<string, string> UserIds { get; } = new(StringComparer.Ordinal);

    /// <summary>The user id reported when a name is not mapped.</summary>
    internal string DefaultUserId { get; set; } = "8d5f1e0c7a3b4d2e9f6a1b8c4d7e0f32";

    /// <summary>
    /// The id per user name, so a test can exercise the two-accounts-on-one-server shape.
    /// </summary>
    internal string UserIdFor(string name) => UserIds.TryGetValue(name, out var id) ? id : DefaultUserId;

    /// <summary>The server id this server reports at sign-in.</summary>
    internal string ServerId { get; set; } = "3e19fa0c5b7d4c62a8d1e7f4025b9c8a";

    /// <summary>Requests seen, in order.</summary>
    internal List<EmbyRequest> Requests { get; } = [];

    /// <summary>
    /// A helper: the absolute URL of one API route on this server, under its Base URL path and
    /// the <c>/emby/</c> segment.
    /// </summary>
    internal string Url(string route)
    {
        var prefix = BaseUrlPath.EndsWith('/') ? BaseUrlPath : BaseUrlPath + "/";

        return BaseUrl + prefix + "emby/" + route.TrimStart('/');
    }

    /// <summary>
    /// Ids of the shape a real Emby installation issues.
    ///
    /// <para><b>Decimal, not GUID.</b> Emby's database keys are integers and a real server answers
    /// <c>"Id":"12345"</c>; only older or bridged deployments answer the 32-hex GUID form. The
    /// first round's mock used GUIDs everywhere, which is why reusing Jellyfin's "32 hex" rule
    /// looked correct: the tests agreed with the client and neither agreed with a real server. A
    /// fixture that speaks the real shape is what makes that class of defect visible.</para>
    /// </summary>
    internal static class Ids
    {
        internal const string MoviesView = "7";
        internal const string MusicView = "9";
        internal const string Series = "41";
        internal const string Movie = "12345";
        internal const string AudioTrack = "90001";

        /// <summary>A large decimal id, above 2^53: it must not be rounded through a double.</summary>
        internal const string LargeMovie = "9007199254740993";

        /// <summary>A GUID-shaped id, which some deployments still answer.</summary>
        internal const string GuidShaped = "77ee1ccb4a2aa06e99521827a55d38c3";
    }

    /// <summary>
    /// The <c>PlaybackInfo</c> body one <paramref name="itemId"/> answers with.
    ///
    /// <para><b>Both capability flags are written.</b> <c>SupportsDirectStream</c> is the one this
    /// client requires - it asks for <c>static=true</c>, which is the original bytes over HTTP -
    /// and <c>SupportsDirectPlay</c> is written FALSE on purpose, because a real container or
    /// remote path answers exactly that way and must still be playable.</para>
    /// </summary>
    internal static string PlaybackInfoBody(string itemId, string container = "mkv") => $$"""
        {"PlaySessionId":"ps-{{itemId}}","MediaSources":[
          {"Id":"ms-{{itemId}}","Container":"{{container}}","Protocol":"File",
           "SupportsDirectPlay":false,"SupportsDirectStream":true,"IsRemote":false}
        ]}
        """;

    private async Task AcceptLoopAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(_stopping.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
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

            _ = Task.Run(() => ServeAsync(client));
        }

        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                await using var stream = client.GetStream();

                var request = await ReadRequestAsync(stream).ConfigureAwait(false);

                if (request is null)
                    return;

                lock (Requests)
                    Requests.Add(request);

                if (NeverAnswers)
                {
                    // Hold the connection open without answering, so the client's deadline is
                    // what ends the call.
                    await Task.Delay(TimeSpan.FromSeconds(45), _stopping.Token).ConfigureAwait(false);

                    return;
                }

                if (RedirectTo is { Length: > 0 } location)
                {
                    await WriteAsync(stream, 302, "Found", string.Empty, ("Location", location))
                        .ConfigureAwait(false);

                    return;
                }

                if (ForcedStatus is { } forced)
                {
                    await WriteAsync(stream, forced, Reason(forced), string.Empty).ConfigureAwait(false);

                    return;
                }

                await DispatchAsync(stream, request).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                // A closed socket mid-response is the client giving up, which is a case the tests
                // exercise on purpose.
            }
        }
    }

    private async Task DispatchAsync(NetworkStream stream, EmbyRequest request)
    {
        // The Base URL sub-path AND the /emby/ prefix are part of the path the client composed,
        // so they are stripped here the same way a real deployment resolves them.
        var prefix = BaseUrlPath.EndsWith('/') ? BaseUrlPath : BaseUrlPath + "/";
        prefix += "emby/";

        if (!request.Path.StartsWith(prefix, StringComparison.Ordinal))
        {
            await WriteAsync(stream, 404, "Not Found", string.Empty).ConfigureAwait(false);

            return;
        }

        var route = request.Path[prefix.Length..];

        // ---- stream routes ----------------------------------------------------
        if (StreamBody is { } body
            && (route.StartsWith("Videos/", StringComparison.OrdinalIgnoreCase)
                || route.StartsWith("Audio/", StringComparison.OrdinalIgnoreCase))
            && route.Contains("/stream", StringComparison.OrdinalIgnoreCase))
        {
            await WriteStreamAsync(stream, request, body).ConfigureAwait(false);

            return;
        }

        // ---- authentication --------------------------------------------------
        //
        // A registered handler wins over the built-in one, so a test can answer the sign-in with a
        // malformed body - which is exactly the shape a defective server would send, and one the
        // client has to report rather than half-accept.
        if (route.Equals("Users/AuthenticateByName", StringComparison.OrdinalIgnoreCase)
            && request.Method == "POST")
        {
            if (Routes.TryGetValue($"{request.Method} /{route}", out var signInHandler))
            {
                var (signInStatus, signInBody) = signInHandler(request);

                await WriteAsync(stream, signInStatus, Reason(signInStatus), signInBody)
                    .ConfigureAwait(false);

                return;
            }

            await AnswerAuthenticationAsync(stream, request).ConfigureAwait(false);

            return;
        }

        // ---- everything else needs a token -----------------------------------
        if (!IsAuthorised(request))
        {
            await WriteAsync(stream, 401, "Unauthorized", string.Empty).ConfigureAwait(false);

            return;
        }

        if (Routes.TryGetValue($"{request.Method} /{route}", out var handler))
        {
            var (status, responseBody) = handler(request);

            await WriteAsync(stream, status, Reason(status), responseBody).ConfigureAwait(false);

            return;
        }

        await WriteAsync(stream, 404, "Not Found", string.Empty).ConfigureAwait(false);
    }

    private async Task AnswerAuthenticationAsync(NetworkStream stream, EmbyRequest request)
    {
        // Emby's reference documents the sign-in's authorization header as required and names
        // both spellings, so a sign-in with neither is refused before the body is considered.
        if (request.Authorization is null && request.EmbyToken is null)
        {
            await WriteAsync(stream, 400, "Bad Request", "Error processing request.").ConfigureAwait(false);

            return;
        }

        if (request.Authorization is { } authorization
            && !authorization.StartsWith("Emby", StringComparison.OrdinalIgnoreCase))
        {
            await WriteAsync(stream, 400, "Bad Request", "Error processing request.").ConfigureAwait(false);

            return;
        }

        // The three identity values are required: a missing DeviceId is the shape the first
        // version of a client produces by accident.
        if (string.IsNullOrEmpty(request.AuthorizationValue("DeviceId"))
            || string.IsNullOrEmpty(request.AuthorizationValue("Client"))
            || string.IsNullOrEmpty(request.AuthorizationValue("Version")))
        {
            await WriteAsync(stream, 400, "Bad Request", "Error processing request.").ConfigureAwait(false);

            return;
        }

        string user;
        string password;

        try
        {
            using var document = JsonDocument.Parse(request.Body);

            user = document.RootElement.TryGetProperty("Username", out var u)
                ? u.GetString() ?? string.Empty
                : string.Empty;

            password = document.RootElement.TryGetProperty("Pw", out var p)
                ? p.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (JsonException)
        {
            await WriteAsync(stream, 400, "Bad Request", "Error processing request.").ConfigureAwait(false);

            return;
        }

        if (!Users.TryGetValue(user, out var expected) || expected != password)
        {
            await WriteAsync(stream, 401, "Unauthorized", "Error processing request.").ConfigureAwait(false);

            return;
        }

        var token = Tokens.TryGetValue(user, out var stored) ? stored : "token-" + user;
        var userId = UserIds.TryGetValue(user, out var id) ? id : DefaultUserId;

        var answer = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["AccessToken"] = token,
            ["ServerId"] = ServerId,
            ["User"] = new Dictionary<string, object?>
            {
                ["Name"] = user,
                ["Id"] = userId,
                ["HasPassword"] = true,
            },
        });

        await WriteAsync(stream, 200, "OK", answer).ConfigureAwait(false);
    }

    /// <summary>
    /// True when the request carries this server's token in either documented header.
    ///
    /// <para>Both are accepted because the documentation names both: the <c>Authorization</c>
    /// scheme carries <c>Token="…"</c>, and the login page tells a client to send
    /// <c>X-Emby-Token</c>. A client that sent only one of them would be correct for a server
    /// that honours that one and wrong for the other.</para>
    /// </summary>
    private bool IsAuthorised(EmbyRequest request)
    {
        var presented = request.EmbyToken;

        if (string.IsNullOrEmpty(presented))
            presented = request.AuthorizationValue("Token");

        if (string.IsNullOrEmpty(presented))
            presented = request.AuthorizationValue("ApiKey");

        if (string.IsNullOrEmpty(presented))
            return false;

        return RequiredToken is null || presented == RequiredToken;
    }

    private static async Task WriteStreamAsync(NetworkStream stream, EmbyRequest request, byte[] body)
    {
        var start = 0;
        var end = body.Length - 1;
        var partial = false;

        if (request.Range is { Length: > 0 } range
            && range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            var spec = range["bytes=".Length..];
            var dash = spec.IndexOf('-');

            if (dash >= 0)
            {
                var from = spec[..dash];
                var to = spec[(dash + 1)..];

                if (from.Length == 0 && to.Length > 0)
                {
                    start = Math.Max(0, body.Length - int.Parse(to));
                    partial = true;
                }
                else if (from.Length > 0)
                {
                    start = int.Parse(from);

                    if (to.Length > 0)
                        end = Math.Min(body.Length - 1, int.Parse(to));

                    partial = true;
                }
            }
        }

        if (start > end || start >= body.Length)
        {
            await WriteAsync(stream, 416, "Range Not Satisfiable", string.Empty).ConfigureAwait(false);

            return;
        }

        var length = end - start + 1;

        var head = new StringBuilder();

        head.Append(partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n")
            .Append("Content-Type: video/mp4\r\n")
            .Append("Content-Length: ").Append(length).Append("\r\n")
            .Append("Accept-Ranges: bytes\r\n");

        if (partial)
        {
            head.Append("Content-Range: bytes ").Append(start).Append('-').Append(end)
                .Append('/').Append(body.Length).Append("\r\n");
        }

        head.Append("Connection: close\r\n\r\n");

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString())).ConfigureAwait(false);
        await stream.WriteAsync(body.AsMemory(start, length)).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }

    private static async Task WriteAsync(
        NetworkStream stream,
        int status,
        string reason,
        string body,
        params (string Name, string Value)[] headers)
    {
        var payload = Encoding.UTF8.GetBytes(body);

        var head = new StringBuilder();

        head.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n")
            .Append("Content-Type: application/json; charset=utf-8\r\n")
            .Append("Content-Length: ").Append(payload.Length).Append("\r\n");

        foreach (var (name, value) in headers)
            head.Append(name).Append(": ").Append(value).Append("\r\n");

        head.Append("Connection: close\r\n\r\n");

        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString())).ConfigureAwait(false);
        await stream.WriteAsync(payload).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        201 => "Created",
        204 => "No Content",
        206 => "Partial Content",
        302 => "Found",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        410 => "Gone",
        416 => "Range Not Satisfiable",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        _ => "Status",
    };

    /// <summary>
    /// Reads one request: the head, and the body when a Content-Length declares one.
    /// </summary>
    private static async Task<EmbyRequest?> ReadRequestAsync(NetworkStream stream)
    {
        var head = new StringBuilder();
        var one = new byte[1];

        while (head.Length < 64 * 1024)
        {
            var read = await stream.ReadAsync(one).ConfigureAwait(false);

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

        var requestLine = lines.Length > 0 ? lines[0].Split(' ') : [];

        var method = requestLine.Length > 0 ? requestLine[0] : string.Empty;
        var target = requestLine.Length > 1 ? requestLine[1] : "/";

        var question = target.IndexOf('?');
        var path = question < 0 ? target : target[..question];
        var query = question < 0 ? string.Empty : target[(question + 1)..];

        string? authorization = null;
        string? embyToken = null;
        string? range = null;
        var contentLength = 0;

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

            if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
                || name.Equals("X-Emby-Authorization", StringComparison.OrdinalIgnoreCase))
            {
                authorization = value;
            }
            else if (name.Equals("X-Emby-Token", StringComparison.OrdinalIgnoreCase))
            {
                embyToken = value;
            }
            else if (name.Equals("Range", StringComparison.OrdinalIgnoreCase))
            {
                range = value;
            }
            else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(value, out var declared))
            {
                contentLength = declared;
            }
        }

        var body = string.Empty;

        if (contentLength is > 0 and <= 1024 * 1024)
        {
            var buffer = new byte[contentLength];
            var filled = 0;

            while (filled < contentLength)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(filled)).ConfigureAwait(false);

                if (read <= 0)
                    break;

                filled += read;
            }

            body = Encoding.UTF8.GetString(buffer, 0, filled);
        }

        return new EmbyRequest(method, path, query, authorization, embyToken, range, target, body);
    }

    public async ValueTask DisposeAsync()
    {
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
            await _loop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }

        _stopping.Dispose();
    }
}

/// <summary>One request as the test server saw it.</summary>
internal sealed record EmbyRequest(
    string Method,
    string Path,
    string Query,
    string? Authorization,
    string? EmbyToken,
    string? Range,
    string RawTarget,
    string Body)
{
    /// <summary>True when the URL itself carried something that looks like a token.</summary>
    internal bool TokenInUrl =>
        RawTarget.Contains("api_key", StringComparison.OrdinalIgnoreCase)
        || RawTarget.Contains("Token=", StringComparison.OrdinalIgnoreCase)
        || RawTarget.Contains("X-Emby-Token", StringComparison.OrdinalIgnoreCase);

    /// <summary>The value of one named parameter of the Emby scheme, or null.</summary>
    internal string? AuthorizationValue(string key)
    {
        if (Authorization is null)
            return null;

        // The scheme word may be followed by the first parameter on the same token, and the
        // parameters are comma-separated with optional spaces.
        var body = Authorization.Trim();

        if (body.StartsWith("Emby", StringComparison.OrdinalIgnoreCase))
            body = body["Emby".Length..];

        foreach (var part in body.Split(','))
        {
            var trimmed = part.Trim();

            var equals = trimmed.IndexOf('=');

            if (equals <= 0)
                continue;

            if (!trimmed[..equals].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                continue;

            return trimmed[(equals + 1)..].Trim().Trim('"');
        }

        return null;
    }

    /// <summary>The raw value of one query parameter, or null.</summary>
    internal string? QueryValue(string key)
    {
        foreach (var pair in Query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');

            if (equals <= 0)
                continue;

            if (pair[..equals].Equals(key, StringComparison.OrdinalIgnoreCase))
                return Uri.UnescapeDataString(pair[(equals + 1)..]);
        }

        return null;
    }
}
