using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Tests;

/// <summary>
/// A minimal Jellyfin server for the tests that need a real socket.
///
/// <para><b>Why a server in the test assembly rather than a mock.</b> Everything that can
/// go wrong in this client is an HTTP fact: a 401 arriving instead of a JSON error, a
/// redirect that must not be followed, an <c>Authorization</c> header that must carry all
/// five named values, a Range request answered with a 206 and a Content-Range. Faking
/// <see cref="System.Net.Http.HttpMessageHandler"/> would test the fake's idea of the
/// protocol. This server speaks it, on loopback, on a port the operating system picks.
/// </para>
///
/// <para><b>What it answers, and from where.</b> Routes are answered from
/// <see cref="Routes"/>, a dictionary of method + path to a delegate, so each test sets up
/// exactly the shapes it needs. The defaults are the ones the real 10.11.8 server was
/// measured to produce, and the JSON bodies in the tests were copied from its own
/// responses rather than invented.</para>
///
/// <para><b>What it records.</b> Every request: method, path, query, the
/// <c>Authorization</c> header as received, the <c>Range</c> header, and whether a token
/// appeared anywhere in the URL. The last one exists because "the token never goes in a
/// query" is a rule this client is supposed to keep, and a test has to be able to see it
/// broken.</para>
/// </summary>
internal sealed class TestJellyfinServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _loop;

    internal TestJellyfinServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start(backlog: 32);

        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>The port the OS gave this server.</summary>
    internal int Port { get; }

    /// <summary><c>http://127.0.0.1:&lt;port&gt;/</c>.</summary>
    internal string BaseUrl => $"http://127.0.0.1:{Port}";

    /// <summary>A Base URL sub-path, so a sub-path deployment is exercised for real.</summary>
    internal string BaseUrlPath { get; set; } = "/";

    /// <summary>
    /// The token this server accepts, or null to accept any non-empty one.
    ///
    /// <para>An accepted token must arrive in the <c>Authorization</c> header - never in
    /// the query - which is what <see cref="Requests"/> records.</para>
    /// </summary>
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
    internal Dictionary<string, Func<JellyfinRequest, (int Status, string Body)>> Routes { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The users this server will authenticate, by name to password.</summary>
    internal Dictionary<string, string> Users { get; } = new(StringComparer.Ordinal);

    /// <summary>The token minted per user name, so a test can assert which one came back.</summary>
    internal Dictionary<string, string> Tokens { get; } = new(StringComparer.Ordinal);

    /// <summary>The user id per user name.</summary>
    internal Dictionary<string, string> UserIds { get; } = new(StringComparer.Ordinal);

    /// <summary>The user id reported by <c>/Users/Me</c> and <c>/UserViews</c> when not mapped.</summary>
    internal string DefaultUserId { get; set; } = "a4db184679a44f8ca4da69311fbddbcd";

    /// <summary>Requests seen, in order.</summary>
    internal List<JellyfinRequest> Requests { get; } = [];

    /// <summary>A helper: the absolute URL of one route on this server, under its Base URL path.</summary>
    internal string Url(string route)
    {
        var prefix = BaseUrlPath.EndsWith('/') ? BaseUrlPath : BaseUrlPath + "/";

        return BaseUrl + prefix + route.TrimStart('/');
    }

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
                    // Hold the connection open without answering, so the client's deadline
                    // is what ends the call.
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
                // A closed socket mid-response is the client giving up, which is a case the
                // tests exercise on purpose.
            }
        }
    }

    private async Task DispatchAsync(NetworkStream stream, JellyfinRequest request)
    {
        // The Base URL sub-path is part of the route the client composed, so it is stripped
        // here the same way a reverse proxy would.
        var prefix = BaseUrlPath.EndsWith('/') ? BaseUrlPath : BaseUrlPath + "/";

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
        if (route.Equals("Users/AuthenticateByName", StringComparison.OrdinalIgnoreCase)
            && request.Method == "POST")
        {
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

    private async Task AnswerAuthenticationAsync(NetworkStream stream, JellyfinRequest request)
    {
        // Measured on the real server: a sign-in with no Authorization header at all is
        // refused 400 before the body is considered, because the server needs the client
        // identity to mint a session.
        if (request.Authorization is null
            || !request.Authorization.StartsWith("MediaBrowser", StringComparison.OrdinalIgnoreCase))
        {
            await WriteAsync(stream, 400, "Bad Request", "Error processing request.").ConfigureAwait(false);

            return;
        }

        // And the three identity values are required: a missing DeviceId is the shape the
        // first version of this client produced by accident.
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
            ["ServerId"] = "8ef2bf463c47458eac032f94142cfab8",
            ["User"] = new Dictionary<string, object?>
            {
                ["Name"] = user,
                ["Id"] = userId,
                ["HasPassword"] = true,
            },
        });

        await WriteAsync(stream, 200, "OK", answer).ConfigureAwait(false);
    }

    private bool IsAuthorised(JellyfinRequest request)
    {
        var presented = request.AuthorizationValue("Token");

        if (string.IsNullOrEmpty(presented))
            return false;

        return RequiredToken is null || presented == RequiredToken;
    }

    private static async Task WriteStreamAsync(NetworkStream stream, JellyfinRequest request, byte[] body)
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
        302 => "Found",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        410 => "Gone",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        _ => "Status",
    };

    /// <summary>
    /// Reads one request: the head, and the body when a Content-Length declares one.
    ///
    /// <para>The body is read here rather than lazily because it follows the head on the
    /// same socket, and a second reader would have to know where the head ended. Only the
    /// sign-in route needs one, and the tests send small JSON.</para>
    /// </summary>
    private static async Task<JellyfinRequest?> ReadRequestAsync(NetworkStream stream)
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

            if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                authorization = value;
            else if (name.Equals("Range", StringComparison.OrdinalIgnoreCase))
                range = value;
            else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(value, out var declared))
                contentLength = declared;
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

        return new JellyfinRequest(method, path, query, authorization, range, target, body);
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
internal sealed record JellyfinRequest(
    string Method,
    string Path,
    string Query,
    string? Authorization,
    string? Range,
    string RawTarget,
    string Body)
{
    /// <summary>True when the URL itself carried something that looks like a token.</summary>
    internal bool TokenInUrl =>
        RawTarget.Contains("api_key", StringComparison.OrdinalIgnoreCase)
        || RawTarget.Contains("Token=", StringComparison.OrdinalIgnoreCase);

    /// <summary>The value of one named parameter of the MediaBrowser scheme, or null.</summary>
    internal string? AuthorizationValue(string key)
    {
        if (Authorization is null)
            return null;

        foreach (var part in Authorization.Split(','))
        {
            var trimmed = part.Trim();

            // The first part carries the scheme word ("MediaBrowser Client="…"").
            var space = trimmed.IndexOf(' ');

            if (space > 0 && trimmed.StartsWith("MediaBrowser", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed[(space + 1)..].Trim();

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
