using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Tests;

/// <summary>
/// A minimal Plex Media Server for the tests that need a real socket.
///
/// <para><b>Why a server in the test assembly rather than a mock.</b> Everything that can go wrong
/// in this client is an HTTP fact: a route composed without the Base URL sub-path, a 401 arriving
/// instead of a JSON error, a 503 while the server starts, a redirect that must not be followed,
/// the <c>X-Plex-Token</c> header versus the query argument the same product also accepts, the
/// paging headers, and a Range request answered with a 206 and a Content-Range. Faking
/// <see cref="System.Net.Http.HttpMessageHandler"/> would test the fake's idea of the protocol.
/// This server speaks it, on loopback, on a port the operating system picks.</para>
///
/// <para><b>What is measured and what is documented.</b> Unlike <c>TestJellyfinServer</c>, whose
/// bodies were copied from a real 10.11.8 server, every shape here comes from Plex's published API
/// reference (<see href="https://developer.plex.tv/pms/"/>): the <c>MediaContainer</c> wrapper, the
/// <c>Directory</c> array of sections, a <c>Metadata</c> array, <c>Media[].Part[]</c> with a
/// <c>/library/parts/{id}/{file}</c> key, the <c>ratingKey</c> character set, duration in
/// milliseconds, and <c>offset</c>/<c>size</c>/<c>totalSize</c>. The mock is therefore evidence that
/// the CLIENT follows the documentation, and it is NOT evidence that a real PMS answers this way -
/// no PMS instance was reachable, authorised or installed for this round.</para>
///
/// <para><b>What it records.</b> Every request: method, path, query, the token as received in the
/// header, whether a token appeared anywhere in the URL, and the two paging headers. The last two
/// exist because "the token never goes in a query" and "both paging headers are sent" are rules
/// this client is supposed to keep, and a test has to be able to see them broken.</para>
/// </summary>
internal sealed class TestPlexServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _loop;

    internal TestPlexServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start(backlog: 32);

        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>The port the OS gave this server.</summary>
    internal int Port { get; }

    /// <summary><c>http://127.0.0.1:&lt;port&gt;</c>: a SERVER address, not an API address.</summary>
    internal string BaseUrl => $"http://127.0.0.1:{Port}";

    /// <summary>
    /// A Base URL sub-path, so a sub-path deployment is exercised for real. Plex's routes sit
    /// directly under it - there is no product segment to add.
    /// </summary>
    internal string BaseUrlPath { get; set; } = "/";

    /// <summary>The token this server accepts, or null to accept any non-empty one.</summary>
    internal string? RequiredToken { get; set; }

    /// <summary>
    /// When set, every request answers <c>503</c> in the documented maintenance shape, so the
    /// "server is starting up" path can be exercised for real.
    /// </summary>
    internal bool InMaintenance { get; set; }

    /// <summary>When set, every request answers this status with no body.</summary>
    internal int? ForcedStatus { get; set; }

    /// <summary>When set, every request answers a 302 to this URL.</summary>
    internal string? RedirectTo { get; set; }

    /// <summary>When true, the server accepts and then never answers, so a deadline ends the call.</summary>
    internal bool NeverAnswers { get; set; }

    /// <summary>When set, a part route answers this body, honouring Range.</summary>
    internal byte[]? StreamBody { get; set; }

    /// <summary>
    /// Routes, by path WITHOUT the Base URL prefix: "GET /library/sections" to a handler returning
    /// (status, body). A route that is not registered answers 404, which is what a real server does
    /// for a path it does not serve.
    /// </summary>
    internal System.Collections.Generic.Dictionary<string, Func<PlexRequest, (int Status, string Body, string? ContentType)>>
        Routes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Requests seen, in order.</summary>
    internal System.Collections.Generic.List<PlexRequest> Requests { get; } = [];

    /// <summary>The server id this server reports at <c>GET /</c>.</summary>
    internal string MachineIdentifier { get; set; } = "9f2c4a1b7d3e5068a1c2b3d4e5f60718";

    /// <summary>The version string this server reports.</summary>
    internal string Version { get; set; } = "1.41.2.9200-c6bbc1b53";

    /// <summary>A helper: the absolute URL of one route on this server, under its Base URL path.</summary>
    internal string Url(string route)
    {
        var prefix = BaseUrlPath.EndsWith('/') ? BaseUrlPath : BaseUrlPath + "/";

        return BaseUrl + prefix + route.TrimStart('/');
    }

    /// <summary>
    /// Ids of the shapes a real PMS issues.
    ///
    /// <para><b>Two namespaces, and one of them is short.</b> A section key is a small decimal
    /// ("1", "2") and a ratingKey is either a short decimal for a local library or a 24-hex
    /// metadata key. The point of the pair <see cref="MovieSectionId"/> = "1" and
    /// <see cref="FirstMovie"/> = "1" is deliberate: they are the same string, which is exactly the
    /// collision a card path must not be ambiguous about.</para>
    /// </summary>
    internal static class Ids
    {
        internal const string MovieSectionId = "1";
        internal const string ShowSectionId = "2";
        internal const string MusicSectionId = "3";

        internal const string FirstMovie = "1";
        internal const string SecondMovie = "1049";
        internal const string HexMovie = "5d7768244de0ee001fcc7fed";

        internal const string Show = "41";
        internal const string Season = "42";
        internal const string Episode = "43";

        internal const string Artist = "51";
        internal const string Album = "52";
        internal const string Track = "53";
    }

    /// <summary>
    /// The documented <c>GET /library/sections</c> answer: one <c>Directory</c> entry per section,
    /// carrying <c>key</c>, <c>type</c> and <c>title</c> - and, as the documentation's sample does,
    /// a <c>Location</c> with a path on the SERVER's disk. That member is present on purpose: this
    /// client must never read it, and a fixture that omitted it could not show the difference.
    /// </summary>
    internal static string SectionsBody() =>
        """
        {
          "MediaContainer": {
            "size": 3,
            "allowSync": true,
            "title1": "Plex Library",
            "Directory": [
              {
                "key": "1",
                "type": "movie",
                "title": "Movies",
                "agent": "tv.plex.agents.movie",
                "scanner": "Plex Movie",
                "Location": [ { "id": 1, "path": "O:\\Media\\Movies" } ]
              },
              {
                "key": "2",
                "type": "show",
                "title": "TV Shows",
                "agent": "tv.plex.agents.series",
                "Location": [ { "id": 2, "path": "O:\\Media\\Shows" } ]
              },
              {
                "key": "3",
                "type": "artist",
                "title": "Music",
                "Location": [ { "id": 3, "path": "O:\\Media\\Music" } ]
              }
            ]
          }
        }
        """;

    /// <summary>
    /// One page of a film section, in the documented shape, with the paging fields a paginated
    /// answer carries.
    /// </summary>
    internal static string MoviePageBody(int offset, int size, int total, params (string Key, string Title)[] items)
    {
        var builder = new StringBuilder();

        builder.Append("{\"MediaContainer\":{")
            .Append("\"offset\":").Append(offset).Append(',')
            .Append("\"size\":").Append(size).Append(',')
            .Append("\"totalSize\":").Append(total).Append(',')
            .Append("\"librarySectionID\":1,")
            .Append("\"title1\":\"Movies\",")
            .Append("\"Metadata\":[");

        for (var i = 0; i < items.Length; i++)
        {
            if (i > 0)
                builder.Append(',');

            builder.Append('{')
                .Append("\"ratingKey\":\"").Append(items[i].Key).Append("\",")
                .Append("\"key\":\"/library/metadata/").Append(items[i].Key).Append("\",")
                .Append("\"type\":\"movie\",")
                .Append("\"title\":\"").Append(items[i].Title).Append("\",")
                .Append("\"duration\":5129000")
                .Append('}');
        }

        builder.Append("]}}");

        return builder.ToString();
    }

    /// <summary>
    /// One season, in the documented shape: an expandable type with children.
    /// </summary>
    internal static string SeasonPageBody(params (string Key, string Title)[] items) =>
        BuildItems(items, type: "season", index: false);

    /// <summary>
    /// One page of episodes, in the documented shape: <c>grandparentTitle</c> is the series and
    /// <c>index</c> is the number within the season.
    /// </summary>
    internal static string EpisodePageBody(params (string Key, string Title)[] items) =>
        BuildItems(items, type: "episode", index: true);

    /// <summary>One page of tracks, in the documented shape.</summary>
    internal static string TrackPageBody(params (string Key, string Title)[] items) =>
        BuildItems(items, type: "track", index: true);

    private static string BuildItems((string Key, string Title)[] items, string type, bool index)
    {
        var builder = new StringBuilder();

        builder.Append("{\"MediaContainer\":{\"size\":").Append(items.Length)
            .Append(",\"totalSize\":").Append(items.Length)
            .Append(",\"offset\":0,\"Metadata\":[");

        for (var i = 0; i < items.Length; i++)
        {
            if (i > 0)
                builder.Append(',');

            builder.Append('{')
                .Append("\"ratingKey\":\"").Append(items[i].Key).Append("\",")
                .Append("\"key\":\"/library/metadata/").Append(items[i].Key).Append("\",")
                .Append("\"type\":\"").Append(type).Append("\",")
                .Append("\"title\":\"").Append(items[i].Title).Append('"');

            if (index)
                builder.Append(",\"index\":").Append(i + 1);

            builder.Append(",\"grandparentTitle\":\"Probe Series\"");

            builder.Append('}');
        }

        builder.Append("]}}");

        return builder.ToString();
    }

    /// <summary>
    /// The documented metadata answer for one playable item: <c>Media[].Part[]</c> with a library
    /// part key AND the server's own <c>file</c> path.
    ///
    /// <para><b>The <c>file</c> member is present on purpose.</b> It is
    /// <c>O:\Media\Movies\…</c> in the documentation's own sample, and the one thing this client
    /// must never do is hand it to the player. A fixture that omitted it could not show that the
    /// route taken was the part key.</para>
    /// </summary>
    internal static string PlayableItemBody(string ratingKey, string partKey, string container = "mkv") =>
        """
        {
          "MediaContainer": {
            "size": 1,
            "Metadata": [
              {
                "ratingKey": "{{RATING_KEY}}",
                "key": "/library/metadata/{{RATING_KEY}}",
                "type": "movie",
                "title": "Probe Movie",
                "duration": 5129000,
                "Media": [
                  {
                    "id": 827,
                    "duration": 5129000,
                    "container": "{{CONTAINER}}",
                    "videoCodec": "h264",
                    "audioCodec": "aac",
                    "Part": [
                      {
                        "id": "827",
                        "key": "{{PART_KEY}}",
                        "duration": 5129000,
                        "file": "O:\\Media\\Movies\\Probe Movie.mkv",
                        "size": 4208219125,
                        "container": "{{CONTAINER}}"
                      }
                    ]
                  }
                ]
              }
            ]
          }
        }
        """
            .Replace("{{RATING_KEY}}", ratingKey)
            .Replace("{{PART_KEY}}", partKey)
            .Replace("{{CONTAINER}}", container);

    /// <summary>
    /// One metadata answer with the <c>Media</c> and <c>Part</c> members the caller spells, so a
    /// test can state a version shape the helpers above cannot - a split item, two versions of one
    /// film, a picture.
    ///
    /// <para><b>The parts are written verbatim on purpose.</b> Every shape asserted in
    /// <c>PlexClientTests.SelectPlaybackSource</c> is about a server's ANSWER rather than a route,
    /// and a helper that only produced well-formed answers could not express the ones that must be
    /// refused.</para>
    /// </summary>
    internal static string ItemBodyWith(string type, string media) =>
        $$"""
        {
          "MediaContainer": {
            "size": 1,
            "Metadata": [
              {
                "ratingKey": "1049",
                "key": "/library/metadata/1049",
                "type": "{{type}}",
                "title": "Probe Item",
                "duration": 5129000,
                "Media": {{media}}
              }
            ]
          }
        }
        """;

    /// <summary>The identity answer for <c>GET /</c>.</summary>
    internal string IdentityBody() =>
        $$"""
        {
          "MediaContainer": {
            "size": 1,
            "claimed": true,
            "machineIdentifier": "{{MachineIdentifier}}",
            "version": "{{Version}}"
          }
        }
        """;

    /// <summary>The documented maintenance answer: a <c>Response</c> object, not the endpoint's own payload.</summary>
    internal static string MaintenanceBody() =>
        """
        {
          "Response": {
            "code": 503,
            "title": "Maintenance",
            "status": "Plex Media Server is currently running database migrations.",
            "state": "databaseMigration",
            "elapsed": 126
          }
        }
        """;

    private async Task AcceptLoopAsync()
    {
        var token = _stopping.Token;

        while (!token.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                break;
            }

            _ = Task.Run(() => ServeAsync(client, token), CancellationToken.None);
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

                lock (Requests)
                    Requests.Add(request);

                if (NeverAnswers)
                {
                    await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);

                    return;
                }

                var (status, body, contentType) = Answer(request);

                await WriteAsync(stream, request, status, body, contentType, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException or System.IO.IOException)
            {
            }
        }
    }

    private (int Status, string Body, string? ContentType) Answer(PlexRequest request)
    {
        if (ForcedStatus is { } forced)
            return (forced, string.Empty, null);

        if (InMaintenance)
            return (503, MaintenanceBody(), "application/json");

        if (RedirectTo is { } location)
            return (302, location, null);

        // The Base URL prefix is REQUIRED, and a request that arrives without it is answered 404 -
        // exactly as a real deployment behind a reverse proxy would. A client that composed routes
        // from the origin rather than from the configured sub-path therefore fails here instead of
        // passing by luck.
        var prefix = BaseUrlPath.EndsWith('/') ? BaseUrlPath : BaseUrlPath + "/";

        if (!request.Path.StartsWith(prefix, StringComparison.Ordinal))
            return (404, string.Empty, null);

        var route = "/" + request.Path[prefix.Length..];

        // A part route is served from StreamBody and honours Range, because "the original bytes
        // with a 206" is the property playback depends on.
        if (route.StartsWith("/library/parts/", StringComparison.Ordinal) && StreamBody is { } bytes)
            return (200, string.Empty, "application/octet-stream");

        if (!Routes.TryGetValue($"GET {route}", out var handler))
            return (404, string.Empty, null);

        // The token check is the server's, and it runs BEFORE the route: a real PMS refuses an
        // unauthenticated library request whatever it was asking for.
        if (RequiresToken(route))
        {
            if (string.IsNullOrEmpty(request.Token))
                return (401, string.Empty, null);

            if (RequiredToken is { Length: > 0 } required
                && !string.Equals(required, request.Token, StringComparison.Ordinal))
            {
                return (401, string.Empty, null);
            }
        }

        var (status, body, contentType) = handler(request);

        return (status, body, contentType ?? "application/json");
    }

    /// <summary>
    /// True when a route needs a token. The identity route is documented as requiring none, so a
    /// test can prove the difference; every library route needs one.
    /// </summary>
    private static bool RequiresToken(string route) =>
        !route.Equals("/", StringComparison.Ordinal);

    private static async Task<PlexRequest?> ReadRequestAsync(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[8192];
        var filled = 0;
        var headerEnd = -1;

        while (headerEnd < 0)
        {
            if (filled == buffer.Length)
                return null;

            var read = await stream.ReadAsync(buffer.AsMemory(filled), token).ConfigureAwait(false);

            if (read <= 0)
                return null;

            filled += read;

            headerEnd = IndexOfHeaderEnd(buffer, filled);
        }

        var head = Encoding.ASCII.GetString(buffer, 0, headerEnd);
        var lines = head.Split("\r\n");

        if (lines.Length == 0)
            return null;

        var requestLine = lines[0].Split(' ');

        if (requestLine.Length < 3)
            return null;

        var method = requestLine[0];
        var target = requestLine[1];

        var queryStart = target.IndexOf('?');
        var path = queryStart >= 0 ? target[..queryStart] : target;
        var query = queryStart >= 0 ? target[(queryStart + 1)..] : string.Empty;

        string? tokenHeader = null;
        string? containerStart = null;
        string? containerSize = null;
        string? range = null;
        string? accept = null;

        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':');

            if (colon <= 0)
                continue;

            var name = lines[i][..colon].Trim();
            var value = lines[i][(colon + 1)..].Trim();

            if (name.Equals("X-Plex-Token", StringComparison.OrdinalIgnoreCase))
                tokenHeader = value;
            else if (name.Equals("X-Plex-Container-Start", StringComparison.OrdinalIgnoreCase))
                containerStart = value;
            else if (name.Equals("X-Plex-Container-Size", StringComparison.OrdinalIgnoreCase))
                containerSize = value;
            else if (name.Equals("Range", StringComparison.OrdinalIgnoreCase))
                range = value;
            else if (name.Equals("Accept", StringComparison.OrdinalIgnoreCase))
                accept = value;
        }

        return new PlexRequest(
            method, path, query, tokenHeader, containerStart, containerSize, range, accept);
    }

    private static int IndexOfHeaderEnd(byte[] buffer, int length)
    {
        for (var i = 0; i + 3 < length; i++)
        {
            if (buffer[i] == '\r' && buffer[i + 1] == '\n' && buffer[i + 2] == '\r' && buffer[i + 3] == '\n')
                return i;
        }

        return -1;
    }

    private async Task WriteAsync(
        NetworkStream stream,
        PlexRequest request,
        int status,
        string body,
        string? contentType,
        CancellationToken token)
    {
        // A part route with a Range is answered 206 with Content-Range, which is the documented
        // behaviour this app's seek depends on: "client-side seeking will be possible".
        if (StreamBody is { } bytes
            && request.Path.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)
            && request.Range is { Length: > 0 } range
            && TryParseRange(range, bytes.Length, out var from, out var to))
        {
            var slice = bytes[from..(to + 1)];

            var head = new StringBuilder()
                .Append("HTTP/1.1 206 Partial Content\r\n")
                .Append("Content-Type: ").Append(contentType ?? "application/octet-stream").Append("\r\n")
                .Append("Content-Length: ").Append(slice.Length).Append("\r\n")
                .Append("Content-Range: bytes ").Append(from).Append('-').Append(to)
                .Append('/').Append(bytes.Length).Append("\r\n")
                .Append("Accept-Ranges: bytes\r\n")
                .Append("Connection: close\r\n\r\n")
                .ToString();

            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), token).ConfigureAwait(false);
            await stream.WriteAsync(slice, token).ConfigureAwait(false);

            return;
        }

        var payload = Encoding.UTF8.GetBytes(body);

        var header = new StringBuilder()
            .Append("HTTP/1.1 ").Append(status).Append(' ').Append(ReasonOf(status)).Append("\r\n")
            .Append("Content-Length: ").Append(payload.Length).Append("\r\n")
            .Append("Connection: close\r\n");

        if (contentType is { Length: > 0 })
            header.Append("Content-Type: ").Append(contentType).Append("\r\n");

        if (status is 301 or 302 or 303 or 307 or 308 && RedirectTo is { } location)
            header.Append("Location: ").Append(location).Append("\r\n");

        header.Append("\r\n");

        await stream.WriteAsync(Encoding.ASCII.GetBytes(header.ToString()), token).ConfigureAwait(false);
        await stream.WriteAsync(payload, token).ConfigureAwait(false);
    }

    /// <summary>
    /// Parses one <c>bytes=a-b</c> range, or <c>bytes=a-</c>. Anything else is refused, so a test
    /// that sends a malformed range gets the full body rather than a wrong slice.
    /// </summary>
    private static bool TryParseRange(string value, int length, out int from, out int to)
    {
        from = 0;
        to = 0;

        if (!value.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            return false;

        var spec = value["bytes=".Length..];
        var dash = spec.IndexOf('-');

        if (dash <= 0)
            return false;

        if (!int.TryParse(spec[..dash], out from))
            return false;

        var tail = spec[(dash + 1)..];

        to = tail.Length == 0 ? length - 1 : int.TryParse(tail, out var parsed) ? parsed : -1;

        if (to < 0)
            return false;

        if (from < 0 || from >= length)
            return false;

        if (to >= length)
            to = length - 1;

        return to >= from;
    }

    private static string ReasonOf(int status) => status switch
    {
        200 => "OK",
        204 => "No Content",
        206 => "Partial Content",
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

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);

        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
        }

        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _stopping.Dispose();
    }

    /// <summary>One request, as the server received it.</summary>
    internal sealed record PlexRequest(
        string Method,
        string Path,
        string Query,
        string? Token,
        string? ContainerStart,
        string? ContainerSize,
        string? Range,
        string? Accept)
    {
        /// <summary>
        /// True when a token appears anywhere in the URL. This must always be false: PMS also
        /// accepts <c>X-Plex-Token</c> as a query argument, which is the one transport that lands
        /// in every proxy log between the app and the server.
        /// </summary>
        internal bool TokenInUrl =>
            Query.Contains("X-Plex-Token", StringComparison.OrdinalIgnoreCase);
    }
}
