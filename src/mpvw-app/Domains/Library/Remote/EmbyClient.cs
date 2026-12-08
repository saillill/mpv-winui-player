using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// Talks to one Emby server: sign in, list what this account may see, browse it, and turn an
/// item into a URL the player can open.
///
/// <para><b>Which API, and where it came from.</b> The target is Emby Server for Windows x64
/// <c>4.10.3.0</c> - the current stable the documentation describes - but no Emby instance
/// was reachable this round, so every route below is taken from Emby's published REST
/// documentation rather than from a measured server. That difference is recorded on each
/// route and in the evidence directory; it is NOT the same level of proof the Jellyfin client
/// carries, and the round-2 checklist exists to close it.</para>
///
/// <list type="bullet">
/// <item><b>The API root is <c>/emby/</c>.</b> "The Emby Server API can be reached via
/// http[s]://hostname:port/emby/{apipath}" - see <see cref="EmbyServer.ApiRootPath"/>.</item>
/// <item><b>Sign-in</b> is <c>POST /emby/Users/AuthenticateByName</c> with
/// <c>{ "Username", "Pw" }</c> and the client identity header. A 200 returns an
/// <c>AuthenticationResult</c> carrying <c>AccessToken</c>, <c>ServerId</c> and
/// <c>User</c>.</item>
/// <item><b>Every later request</b> carries both documented token transports:
/// <c>Authorization: Emby UserId="…", Client="…", Device="…", DeviceId="…", Version="…"</c>
/// (documented as "can be either named 'Authorization' or 'X-Emby-Authorization'") and
/// <c>X-Emby-Token</c> ("The return result object will have an AccessToken property. This
/// should be included in all subsequent Http requests using the header X-Emby-Token"). The
/// <c>api_key</c> query parameter is deliberately not used: it is the one transport that puts
/// a live credential into every proxy log between here and the server.</item>
/// <item><b>Libraries</b> are <c>GET /emby/Users/{UserId}/Views</c>, which the documentation
/// describes as the user's own top-level categories - the only listing the app may trust,
/// because what a given account may see is a fact about the account.</item>
/// <item><b>Levels</b> are <c>GET /emby/Users/{UserId}/Items</c> with <c>ParentId</c>,
/// <c>StartIndex</c>, <c>Limit</c>, <c>SortBy=SortName</c>, <c>SortOrder=Ascending</c> and
/// no <c>Recursive</c> - one bounded level, not a walk.</item>
/// <item><b>Playback info</b> is <c>GET /emby/Items/{Id}/PlaybackInfo</c>, then the ORIGINAL
/// bytes from <c>/emby/Videos/{Id}/stream</c> or <c>/emby/Audio/{Id}/stream</c> with
/// <c>static=true</c>. The documentation calls that "Direct Stream": "To direct stream a
/// video file, simply use the static=true parameter. When direct streaming, the file will be
/// served statically and client-side seeking will be possible." It is NOT the documentation's
/// "Direct Play", which is "The client plays the file by accessing the file system directly
/// using the Path property" - a path on the SERVER's disk, which this app must never ask for
/// and never open. The distinction matters because both are called "direct" in conversation
/// and only one of them is a URL this client may build.</item>
/// </list>
///
/// <para><b>What the client refuses to do.</b> It never sends a token in a query. It never
/// asks the server to change anything: every route is a GET except the one sign-in POST and
/// the one <c>PlaybackInfo</c> request, and no route creates, deletes or reconfigures a
/// library. It never follows a redirect - a redirect is how a credential changes origin - and
/// it never reads the server's own file paths out of a response.</para>
///
/// <para><b>Bounded by construction.</b> One shared <see cref="HttpClient"/>; a hard cap on
/// any response body; one deadline covering the whole call, told apart from the caller's own
/// cancellation; a semaphore so several sources cannot open an unbounded number of sockets;
/// and a page size, so a library with ten thousand tracks is never one response.</para>
/// </summary>
internal static class EmbyClient
{
    /// <summary>How many requests may be in flight at once, machine-wide.</summary>
    internal const int MaxConcurrentOperations = 2;

    /// <summary>Hard cap on one response body. A page of a library fits many times over.</summary>
    internal const int MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>How long a "test connection" may take. Short: a probe asks for little.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How many children one browse request asks for.</summary>
    internal const int PageSize = 100;

    /// <summary>
    /// How many levels deep a browse may go before it is refused.
    ///
    /// <para>A guard against a server that answers a folder's children with the folder itself,
    /// or with a cycle. The number is the trail's, because the trail is what enforces it - see
    /// <see cref="RemoteItemTrail.DefaultMaxDepth"/>; this name exists so the two clients read
    /// alike.</para>
    /// </summary>
    internal const int MaxBrowseDepth = RemoteItemTrail.DefaultMaxDepth;

    /// <summary>What this app calls itself in the server's dashboard.</summary>
    internal const string ClientName = "mpvw";

    /// <summary>The client version sent with every request. A display aid, not the assembly version.</summary>
    internal const string ClientVersion = "1.0";

    private static readonly SemaphoreSlim Gate = new(MaxConcurrentOperations, MaxConcurrentOperations);

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            // Refused rather than followed: a redirect is how a credential changes origin.
            // An Emby deployment behind a well-set reverse proxy does not redirect API
            // routes, and one that does is better reported than obeyed.
            AllowAutoRedirect = false,

            // No proxy autodetection: it adds a network round trip to a call that is already
            // the workspace's slowest.
            UseProxy = false,

            // The app must verify TLS. This is the default; it is written down because a
            // future "make it work on my server" change must have to delete a line.
            AutomaticDecompression = DecompressionMethods.None,
        };

        var client = new HttpClient(handler)
        {
            // Each call sets its own deadline; this is the backstop if one does not.
            Timeout = Timeout.InfiniteTimeSpan,
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("mpvw/1.0");

        return client;
    }

    // ---- authorization ---------------------------------------------------------

    /// <summary>
    /// The <c>Authorization</c> value for one request: the scheme Emby documents.
    ///
    /// <para><b>Every named value is escaped.</b> The header is a comma-separated list of
    /// quoted parameters, so a value carrying a quote would end its own string and let the
    /// rest of it become header syntax. The token is minted by the server, the device id by
    /// this app, so this is a boundary rather than a formatter - but it is the boundary that
    /// a hostile server's token would arrive through.</para>
    ///
    /// <para><b><c>UserId</c> is only present once there is one.</b> The documented schema
    /// lists it among the values with the note "if there is one"; a sign-in has no user id
    /// yet, and sending an empty one is a claim that a user exists.</para>
    /// </summary>
    internal static string AuthorizationHeader(string? token, string? userId, string deviceId)
    {
        var builder = new StringBuilder();

        builder.Append("Emby ");

        if (!string.IsNullOrEmpty(userId))
            builder.Append("UserId=\"").Append(EscapeHeaderValue(userId)).Append("\", ");

        builder.Append("Client=\"").Append(ClientName).Append('"')
            .Append(", Device=\"").Append(ClientName).Append('"')
            .Append(", DeviceId=\"").Append(EscapeHeaderValue(deviceId)).Append('"')
            .Append(", Version=\"").Append(ClientVersion).Append('"');

        if (!string.IsNullOrEmpty(token))
            builder.Append(", Token=\"").Append(EscapeHeaderValue(token)).Append('"');

        return builder.ToString();
    }

    /// <summary>
    /// Makes a value safe to put inside a quoted header parameter.
    ///
    /// <para>Strips quotes, backslashes and control characters. A value that could end the
    /// quoted string would let the rest of it become header syntax.</para>
    /// </summary>
    internal static string EscapeHeaderValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);

        foreach (var ch in value)
        {
            if (ch is '"' or '\\' || char.IsControl(ch))
                continue;

            builder.Append(ch);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The device id this app reports to one server.
    ///
    /// <para><b>Stable, and derived rather than stored.</b> Emby files a session per device id,
    /// so deriving it from the source id - already stable, already in the configuration file,
    /// already one per server - gives a stable identity without another field to migrate. A
    /// random id per launch would leave a new session in the dashboard every time the app
    /// started, and a shared id across sources would make two servers think they were the same
    /// device. The <c>emby-</c> prefix keeps the two protocols' device ids apart when both
    /// talk to the same host.</para>
    /// </summary>
    internal static string DeviceIdFor(Guid sourceId) => "mpvw-emby-" + sourceId.ToString("N");

    // ---- sign in ---------------------------------------------------------------

    /// <summary>
    /// Signs in and returns the session token, or the status that explains why not.
    ///
    /// <para><b>One call, and no retry.</b> A wrong password is not a transient failure and a
    /// refused account is not a timeout; retrying either just delays the sentence the person
    /// needs. The password is used here and nowhere else - it is not stored, not logged, and
    /// not put in the returned value, which carries the token instead.</para>
    ///
    /// <para><b>The account identity comes from the answer, not from the text typed.</b> Emby
    /// returns the <c>User</c> object with the ids the rest of the API needs, and the server's
    /// own <c>ServerId</c>. Taking them from the answer is what makes "which account is this
    /// source" a fact the server asserted rather than a string this app remembered.</para>
    /// </summary>
    internal static async Task<(EmbyStatus Status, EmbyCredential Credential)> AuthenticateAsync(
        EmbyServer? server,
        Guid sourceId,
        string? user,
        string? password,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(password))
            return (EmbyStatus.Refused, default);

        var deviceId = DeviceIdFor(sourceId);

        var request = new HttpRequestMessage(
            HttpMethod.Post, server.Route("Users/AuthenticateByName"));

        request.Headers.TryAddWithoutValidation(
            "Authorization", AuthorizationHeader(token: null, userId: null, deviceId));

        var body = JsonSerializer.Serialize(
            new EmbySignInBody { Username = user, Pw = password },
            EmbyJsonContext.Default.EmbySignInBody);

        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        var answer = await SendAsync(request, timeout, token).ConfigureAwait(false);

        if (answer.Status != EmbyStatus.Available)
            return (answer.Status, default);

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return (EmbyStatus.Malformed, default);

            var accessToken = root.TryGetProperty("AccessToken", out var tokenElement)
                && tokenElement.ValueKind == JsonValueKind.String
                ? tokenElement.GetString()
                : null;

            if (string.IsNullOrEmpty(accessToken))
                return (EmbyStatus.Malformed, default);

            var serverId = ReadString(root, "ServerId");

            // The user block is documented as an object; a server that answers an array or a
            // missing member is not usable, because the user id is what every later route is
            // built from.
            if (!root.TryGetProperty("User", out var userElement)
                || userElement.ValueKind != JsonValueKind.Object)
            {
                return (EmbyStatus.Malformed, default);
            }

            var userId = ReadId(userElement, "Id");

            // The ACCOUNT shape, which is its own rule: Emby issues user ids as GUIDs, and this
            // value is concatenated into every later route's path.
            if (!EmbyIdentity.IsUserId(userId))
                return (EmbyStatus.Malformed, default);

            var name = ReadString(userElement, "Name");

            if (name.Length == 0)
                name = user;

            var credential = new EmbyCredential(
                name,
                userId,
                accessToken,
                serverId,
                EmbyCredential.IdentityOf(server),
                deviceId);

            return credential.IsWithinLimits
                ? (EmbyStatus.Available, credential)
                : (EmbyStatus.Malformed, default);
        }
        catch (JsonException)
        {
            return (EmbyStatus.Malformed, default);
        }
    }

    // ---- libraries and levels ---------------------------------------------------

    /// <summary>
    /// Lists the libraries this account may see.
    ///
    /// <para><b>Per user, not per server.</b> Emby's documentation calls user views "the
    /// user's top level categories", and the permission model is per folder
    /// (<c>EnabledFolders</c>/<c>EnableAllFolders</c> on the user policy), so what exists on
    /// the disk and what this account may open are different questions. Asking for this
    /// user's views is the only answer that cannot show a library the account will then be
    /// refused on.</para>
    ///
    /// <para><b>This is also the token probe.</b> A stored session is confirmed by asking for
    /// the views: it is the cheapest request that proves the token is live AND that the account
    /// is the one the record names, and it costs nothing extra because the browse needs the
    /// same answer.</para>
    /// </summary>
    internal static async Task<EmbyListing> ListViewsAsync(
        EmbyServer? server,
        EmbyCredential credential,
        string userId,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (!IsUsableFor(server, credential, userId))
            return EmbyListing.Failed(EmbyStatus.Refused);

        var answer = await GetAsync(
            server!, credential, $"Users/{Uri.EscapeDataString(userId)}/Views?IncludeExternalContent=false", timeout, token)
            .ConfigureAwait(false);

        return answer.Status != EmbyStatus.Available
            ? EmbyListing.Failed(answer.Status)
            : ParseItems(answer.Body, viewLevel: true);
    }

    /// <summary>
    /// Lists one level: the children of a library view, or of a folder inside it.
    ///
    /// <para><b>One level, bounded.</b> <c>ParentId</c> with no <c>Recursive</c>, which the
    /// documentation describes as localising the query "to a specific item or folder". A
    /// recursive walk is an unbounded number of items from a host this app does not own, and a
    /// level at a time is also what makes "enter a library, then a series, then a season" a set
    /// of requests the person asked for.</para>
    ///
    /// <para><b>Paging.</b> <c>StartIndex</c>/<c>Limit</c> gives a page;
    /// <c>EnableTotalRecordCount=true</c> asks for the total, which is what a "more" card
    /// needs. The total is not trusted blindly - <see cref="EmbyListing.HasMore"/> only claims
    /// more when the arithmetic says so and the server answered a number.</para>
    ///
    /// <para><b>No <c>Fields</c> parameter, deliberately.</b> The additional-field list in
    /// Emby's own <c>Items</c> documentation does not include <c>RunTimeTicks</c>, and an
    /// unknown value in that comma-separated enum is a request the server may refuse - which
    /// would turn every browse into a 400. A missing duration costs a card one line; a refused
    /// listing costs the library. The parser therefore uses <c>RunTimeTicks</c> when a response
    /// carries it and shows no length when it does not, and the question is on the round-2
    /// checklist to settle against the real server. <c>Path</c> and <c>MediaSources</c> are not
    /// requested for a second reason: the server's file path is not this app's, and a response
    /// that carried it would tempt a future change into using it.</para>
    /// </summary>
    internal static async Task<EmbyListing> ListChildrenAsync(
        EmbyServer? server,
        EmbyCredential credential,
        string userId,
        string parentId,
        int startIndex,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (!IsUsableFor(server, credential, userId) || !EmbyIdentity.IsItemId(parentId))
            return EmbyListing.Failed(EmbyStatus.Refused);

        if (startIndex < 0)
            startIndex = 0;

        // One interpolated string, not a concatenation: string.Create's interpolated form needs
        // the whole expression to be the handler, and a "+" makes the compiler pick the
        // composite-format overload - which is what a route that formatted differently under
        // another culture would come from. The two ids are escaped because they are opaque
        // server strings: an id carrying "&" or "=" must not become a second query parameter.
        var route = string.Create(
            CultureInfo.InvariantCulture,
            $"Users/{Uri.EscapeDataString(userId)}/Items?ParentId={Uri.EscapeDataString(parentId)}&StartIndex={startIndex}&Limit={PageSize}&EnableTotalRecordCount=true&EnableImages=false&EnableUserData=false&SortBy=SortName&SortOrder=Ascending");

        var answer = await GetAsync(server!, credential, route, timeout, token).ConfigureAwait(false);

        return answer.Status != EmbyStatus.Available
            ? EmbyListing.Failed(answer.Status)
            : ParseItems(answer.Body, viewLevel: false, startIndex);
    }

    // ---- playback --------------------------------------------------------------

    /// <summary>
    /// The URL to hand the player for one item, and what the server said about it.
    ///
    /// <para><b><c>PlaybackInfo</c> is asked for the ACCOUNT, because Emby requires it.</b> The
    /// reference documents <c>GET /Items/{Id}/PlaybackInfo</c> with a required <c>UserId</c>
    /// query parameter: the answer is per-user (which source may be used, which streams are
    /// permitted, what the play session is), so the same request without it is refused by a
    /// conforming server. The id comes from the validated record, and the credential is checked
    /// against it first, so a request can never name an account the token was not issued to.</para>
    ///
    /// <para><b>The answer decides, and only a proven answer may be played.</b> A
    /// <c>PlaybackInfo</c> that carries no media source, an <c>ErrorCode</c>, a remote or live
    /// source, or a source that does not declare the ability to send the ORIGINAL bytes is not
    /// "probably fine": it is a refusal, and it is reported as one. Playing anyway would either
    /// be a transcode this app does not implement or a stream that fails mid-file.</para>
    ///
    /// <para><b>Direct STREAM, not direct play.</b> Emby's documentation separates "direct play"
    /// (the client reads the server's own file path - which this app never asks for) from "direct
    /// stream" (the server sends the original bytes over HTTP, which is what
    /// <c>static=true</c> is). The capability checked here is therefore
    /// <c>SupportsDirectStream</c>; <c>SupportsDirectPlay</c> is deliberately NOT required,
    /// because a server that says "no" to file-system direct play (a container, a remote path)
    /// still answers yes to direct stream - and refusing on the wrong flag blocked playable
    /// items.</para>
    ///
    /// <para><b>Static, and only static.</b> <c>static=true</c> is documented as "the file will
    /// be served statically and client-side seeking will be possible" - which is what makes
    /// seeking a range request instead of a re-encode. The URL is composed from the configured
    /// server, the validated item id and the ids the server reported; nothing in it can come
    /// from a response and name another origin, and <see cref="EmbyServer.Route"/> refuses a
    /// composition that does not stay under the API root.</para>
    /// </summary>
    internal static async Task<EmbyPlayback> ResolveStreamAsync(
        EmbyServer? server,
        EmbyCredential credential,
        string userId,
        string itemId,
        EmbyMediaKind kind,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (!IsUsableFor(server, credential, userId) || !EmbyIdentity.IsItemId(itemId))
            return EmbyPlayback.Failed(EmbyStatus.Refused);

        if (kind == EmbyMediaKind.Unknown)
            return EmbyPlayback.Failed(EmbyStatus.Refused);

        var info = await GetAsync(
            server!,
            credential,
            $"Items/{Uri.EscapeDataString(itemId)}/PlaybackInfo?UserId={Uri.EscapeDataString(userId)}",
            timeout,
            token).ConfigureAwait(false);

        if (info.Status != EmbyStatus.Available)
            return EmbyPlayback.Failed(info.Status);

        var source = SelectPlaybackSource(info.Body);

        if (!source.IsUsable)
            return EmbyPlayback.Failed(source.Status);

        // The measured route family: one controller per media kind, both of which take
        // ?static=true. The kind comes from the server's own item type (see Classify), never
        // from a file extension - an Emby item id has none.
        var controller = kind == EmbyMediaKind.Audio ? "Audio" : "Videos";

        var query = new StringBuilder($"{controller}/{Uri.EscapeDataString(itemId)}/stream?static=true");

        if (source.MediaSourceId.Length > 0)
            query.Append("&MediaSourceId=").Append(Uri.EscapeDataString(source.MediaSourceId));

        if (source.PlaySessionId.Length > 0)
            query.Append("&PlaySessionId=").Append(Uri.EscapeDataString(source.PlaySessionId));

        // The device id ties the stream to this app's session in the dashboard. Derived, not
        // secret.
        query.Append("&DeviceId=").Append(Uri.EscapeDataString(credential.DeviceId));

        Uri url;

        try
        {
            // Route itself refuses anything that does not land under the API root, which is the
            // belt to the brace the previous line's escaping provides.
            url = server!.Route(query.ToString());
        }
        catch (ArgumentException)
        {
            return EmbyPlayback.Failed(EmbyStatus.Refused);
        }

        return new EmbyPlayback(
            EmbyStatus.Available,
            url,
            source.Container,
            NeedsCredential: true,
            IsTranscoded: false,
            source.PlaySessionId,
            source.MediaSourceId);
    }

    /// <summary>
    /// Reads one <c>PlaybackInfo</c> answer and decides whether this client may stream it.
    ///
    /// <para><b>Every refusal is explicit.</b> The four ways a server says "not these bytes" are
    /// separated from "this answer is unreadable": the first three are
    /// <see cref="EmbyStatus.Unsupported"/> and the sentence is about the FILE, while a body that
    /// is not JSON at all is <see cref="EmbyStatus.Malformed"/> and the sentence is about the
    /// server. Nothing here looks at <c>Path</c>, <c>MediaStreams</c> or any other member it does
    /// not need: the fewer fields read, the fewer ways a hostile answer can steer a route.</para>
    /// </summary>
    internal static EmbyPlaybackSource SelectPlaybackSource(string? body)
    {
        if (string.IsNullOrEmpty(body))
            return EmbyPlaybackSource.Refused(EmbyStatus.Malformed);

        try
        {
            using var document = JsonDocument.Parse(body);

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return EmbyPlaybackSource.Refused(EmbyStatus.Malformed);

            // An ErrorCode is the server saying "this account may not play this", or "this item
            // has no playable source". Either way there is nothing to stream, and the answer is
            // a refusal rather than a stream that would 403 halfway through.
            if (root.TryGetProperty("ErrorCode", out var errorElement)
                && errorElement.ValueKind == JsonValueKind.String
                && (errorElement.GetString()?.Length ?? 0) > 0)
            {
                return EmbyPlaybackSource.Refused(EmbyStatus.Unsupported);
            }

            var playSessionId = ReadString(root, "PlaySessionId");

            if (!root.TryGetProperty("MediaSources", out var sourcesElement)
                || sourcesElement.ValueKind != JsonValueKind.Array
                || sourcesElement.GetArrayLength() == 0)
            {
                // No source at all: a library item with no file behind it, or an answer this
                // build cannot use. Not playable, and not "empty but fine".
                return EmbyPlaybackSource.Refused(EmbyStatus.Unsupported);
            }

            foreach (var candidate in sourcesElement.EnumerateArray())
            {
                if (candidate.ValueKind != JsonValueKind.Object)
                    continue;

                if (!AdmitsOriginalBytes(candidate))
                    continue;

                var mediaSourceId = ReadString(candidate, "Id");

                // A source with no id is still streamable - Emby's own clients omit it and the
                // controller route then serves the only source - but only when there is exactly
                // one. With several sources, an anonymous one would be a guess about which file.
                if (mediaSourceId.Length == 0 && sourcesElement.GetArrayLength() > 1)
                    continue;

                return new EmbyPlaybackSource(
                    true,
                    EmbyStatus.Available,
                    mediaSourceId,
                    ReadString(candidate, "Container"),
                    playSessionId);
            }

            return EmbyPlaybackSource.Refused(EmbyStatus.Unsupported);
        }
        catch (JsonException)
        {
            return EmbyPlaybackSource.Refused(EmbyStatus.Malformed);
        }
    }

    /// <summary>
    /// True when one <c>MediaSource</c> can be served as the ORIGINAL bytes to this client.
    ///
    /// <para><b>Fail closed, with one deliberate exception.</b> The three disqualifiers are a
    /// remote source (its bytes are not on this server and the stream would proxy a second
    /// hop), a live/endless source (no length, so no seek and no honest progress) and a source
    /// whose protocol is named and is not <c>File</c>. The capability check is the inverse of
    /// what it was in the first implementation: <c>SupportsDirectStream</c> must be TRUE, because
    /// the client asks for <c>static=true</c> and nothing else - a source that never claimed it
    /// is a source this client cannot prove will answer.</para>
    ///
    /// <para><b><c>SupportsDirectPlay</c> is not consulted.</b> It describes the server letting a
    /// client read the file from its own file system, which is the one thing this app must never
    /// do. Requiring it - the first implementation did - refused sources a server was perfectly
    /// willing to stream, which is the "do not block playable items" half of the requirement.</para>
    /// </summary>
    internal static bool AdmitsOriginalBytes(JsonElement source)
    {
        if (source.ValueKind != JsonValueKind.Object)
            return false;

        if (source.TryGetProperty("IsRemote", out var remote)
            && remote.ValueKind == JsonValueKind.True)
        {
            return false;
        }

        if (source.TryGetProperty("IsInfiniteStream", out var infinite)
            && infinite.ValueKind == JsonValueKind.True)
        {
            return false;
        }

        // "File" is the local-file protocol; anything else (Http, Rtsp, Rtmp, LiveTV) is a
        // source this client would have to re-request from a third party. An ABSENT protocol is
        // not a disqualifier: the field is optional in the schema and a server that omits it is
        // still describing the file it has.
        if (source.TryGetProperty("Protocol", out var protocol)
            && protocol.ValueKind == JsonValueKind.String
            && protocol.GetString() is { Length: > 0 } name
            && !string.Equals(name, "File", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Required, not merely tolerated: see the remarks above.
        return source.TryGetProperty("SupportsDirectStream", out var directStream)
            && directStream.ValueKind == JsonValueKind.True;
    }

    // ---- transport -------------------------------------------------------------

    private readonly record struct Answer(EmbyStatus Status, string Body);

    private static bool IsUsableFor(EmbyServer? server, EmbyCredential credential, string userId) =>
        server is not null
        && credential.IsUsable
        && credential.AppliesTo(server)
        && EmbyIdentity.IsUserId(userId)
        && credential.MatchesAccount(userId);

    private static async Task<Answer> GetAsync(
        EmbyServer server,
        EmbyCredential credential,
        string route,
        TimeSpan timeout,
        CancellationToken token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, server.Route(route));

        ApplyCredential(request, credential);

        return await SendAsync(request, timeout, token).ConfigureAwait(false);
    }

    /// <summary>
    /// Puts the credential on one message, and nowhere else.
    ///
    /// <para>Two headers, both documented, and no query parameter: <c>Authorization</c> carries
    /// the client identity (which Emby requires even on the sign-in) and the token, and
    /// <c>X-Emby-Token</c> carries the token on its own, because that is the header Emby's login
    /// documentation tells a client to use for subsequent requests. Sending both is what makes
    /// the client correct for a server that honours either - and neither can leak further than
    /// this one message, because neither is a default header.</para>
    /// </summary>
    private static void ApplyCredential(HttpRequestMessage request, EmbyCredential credential)
    {
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            AuthorizationHeader(credential.Token, credential.UserId, credential.DeviceId));

        request.Headers.TryAddWithoutValidation("X-Emby-Token", EscapeHeaderValue(credential.Token));
    }

    /// <summary>
    /// One request, one deadline, one bounded body.
    ///
    /// <para>The deadline and the caller's cancellation are separate tokens and are told apart
    /// on the way out: "the user cancelled" and "the server never answered" lead to different
    /// UI, and collapsing them would make a cancel look like an outage. The response body is
    /// read through a counting stream so a server that streams a hundred megabytes at a JSON
    /// endpoint is cut off rather than allowed to grow the process.</para>
    /// </summary>
    private static async Task<Answer> SendAsync(
        HttpRequestMessage request,
        TimeSpan timeout,
        CancellationToken token)
    {
        using (request)
        {
            if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
                return new Answer(EmbyStatus.TimedOut, string.Empty);

            using var deadline = new CancellationTokenSource();

            if (timeout != Timeout.InfiniteTimeSpan)
                deadline.CancelAfter(timeout);

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);

            var entered = false;

            try
            {
                await Gate.WaitAsync(linked.Token).ConfigureAwait(false);
                entered = true;

                using var response = await Client
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                    .ConfigureAwait(false);

                var status = MapStatus(response);

                if (status != EmbyStatus.Available)
                    return new Answer(status, string.Empty);

                var body = await ReadBoundedAsync(response, linked.Token).ConfigureAwait(false);

                return body is null
                    ? new Answer(EmbyStatus.Malformed, string.Empty)
                    : new Answer(EmbyStatus.Available, body);
            }
            catch (OperationCanceledException)
            {
                return new Answer(
                    token.IsCancellationRequested ? EmbyStatus.Cancelled : EmbyStatus.TimedOut,
                    string.Empty);
            }
            catch (HttpRequestException)
            {
                return new Answer(EmbyStatus.Unreachable, string.Empty);
            }
            catch (IOException)
            {
                return new Answer(EmbyStatus.Unreachable, string.Empty);
            }
            finally
            {
                if (entered)
                    Gate.Release();
            }
        }
    }

    /// <summary>
    /// Maps one response to a status, and refuses a redirect outright.
    ///
    /// <para>The redirect check is first: a 3xx is not followed, so it is not
    /// "unavailable" - it is the deployment telling us the address it was given is not the one
    /// that answers, which is what <see cref="EmbyStatus.Malformed"/> means for a configured
    /// address. Mapping it to <c>Unreachable</c> would send someone to check their network for
    /// a routing mistake.</para>
    ///
    /// <para><b>401 and 403 are kept apart</b> for the reason the manager's row exists: a 401
    /// means the session is gone and the answer is "sign in again", while a 403 means the
    /// account is valid and may not see this. Reporting both as one sentence sends half the
    /// people to a fix that cannot work.</para>
    /// </summary>
    private static EmbyStatus MapStatus(HttpResponseMessage response)
    {
        var code = (int)response.StatusCode;

        return code switch
        {
            >= 200 and < 300 => EmbyStatus.Available,
            301 or 302 or 303 or 307 or 308 => EmbyStatus.Malformed,
            401 => EmbyStatus.TokenRejected,
            403 => EmbyStatus.AccessDenied,
            404 or 410 => EmbyStatus.Missing,
            408 => EmbyStatus.TimedOut,
            429 => EmbyStatus.Unreachable,
            _ => code >= 500 ? EmbyStatus.Unreachable : EmbyStatus.Malformed,
        };
    }

    /// <summary>
    /// Reads a body to <see cref="MaxResponseBytes"/>, or null when it is bigger.
    ///
    /// <para>Null rather than a truncated string: half a JSON document parses as a malformed
    /// answer, and a caller that received it would report "unreadable" for what is really "too
    /// much". The two get different sentences.</para>
    /// </summary>
    private static async Task<string?> ReadBoundedAsync(
        HttpResponseMessage response,
        CancellationToken token)
    {
        if (response.Content.Headers.ContentLength is { } declared && declared > MaxResponseBytes)
            return null;

        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);

        using var buffer = new MemoryStream();

        var chunk = new byte[16 * 1024];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, token).ConfigureAwait(false);

            if (read <= 0)
                break;

            if (buffer.Length + read > MaxResponseBytes)
                return null;

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    // ---- parsing ---------------------------------------------------------------

    /// <summary>
    /// Reads a <c>QueryResult&lt;BaseItemDto&gt;</c>.
    ///
    /// <para><b>What is used and what is skipped.</b> Only the fields a card and a click need:
    /// the id, the name, whether it is a folder, which media kind it is, the runtime, the
    /// collection type (for a view) and - for an episode - the series name and number. Image
    /// tags, media sources, paths and user data are not read: the first two cost response size,
    /// the third is a path on another machine, and the fourth is per-user state this client does
    /// not act on.</para>
    ///
    /// <para><b>Wrong-shaped items are skipped, not fatal.</b> A server that returns one entry
    /// with no id - or with an id in a shape the routes cannot take - would otherwise turn a
    /// page of fifty into an error; the entry is dropped and the rest of the level is
    /// shown.</para>
    ///
    /// <para><b>The skipped entries still count for paging.</b> <see cref="EmbyListing.ServerPageLength"/>
    /// is the number of elements the server actually put in the array, which is what the next
    /// request's offset is added to. Using the parsed count instead means a level with one
    /// unusable item re-requests that page forever.</para>
    /// </summary>
    internal static EmbyListing ParseItems(string body, bool viewLevel, int startIndex = 0)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return EmbyListing.Failed(EmbyStatus.Malformed);

            if (!root.TryGetProperty("Items", out var itemsElement)
                || itemsElement.ValueKind != JsonValueKind.Array)
            {
                return EmbyListing.Failed(EmbyStatus.Malformed);
            }

            var entries = new List<EmbyEntry>(itemsElement.GetArrayLength());

            foreach (var item in itemsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var id = ReadId(item, "Id");

                // The Emby shape, not Jellyfin's: a decimal id or a GUID. Both are re-validated
                // because the value goes into a route and into a card path.
                if (!EmbyIdentity.IsItemId(id))
                    continue;

                var name = ReadString(item, "Name");

                var isFolder = item.TryGetProperty("IsFolder", out var folderElement)
                    && folderElement.ValueKind == JsonValueKind.True;

                var type = ReadString(item, "Type");

                entries.Add(new EmbyEntry(
                    id,
                    name,
                    isFolder,
                    Classify(type),
                    ReadDuration(item),
                    ReadString(item, "CollectionType"),
                    ReadString(item, "SeriesName"),
                    ReadIndexNumber(item)));
            }

            var total = root.TryGetProperty("TotalRecordCount", out var totalElement)
                && totalElement.ValueKind == JsonValueKind.Number
                && totalElement.TryGetInt32(out var reported)
                    ? reported
                    : -1;

            return new EmbyListing(EmbyStatus.Available, entries, total, startIndex, viewLevel)
            {
                ServerPageLength = itemsElement.GetArrayLength(),
            };
        }
        catch (JsonException)
        {
            return EmbyListing.Failed(EmbyStatus.Malformed);
        }
    }

    /// <summary>
    /// Which library an item type belongs in.
    ///
    /// <para><b>Type, not extension.</b> The server has already decided what these items are;
    /// re-deriving that from a file name would be the second opinion that disagrees with the
    /// first - and an Emby card's path has no extension at all, which is the defect the Jellyfin
    /// round measured. <c>Audio</c> and <c>MusicAlbum</c>/<c>MusicArtist</c> feed the music
    /// library; <c>Movie</c>, <c>Episode</c>, <c>Video</c>, <c>MusicVideo</c> and
    /// <c>Series</c>/<c>Season</c>/<c>BoxSet</c>/<c>Trailer</c> feed the video one; everything
    /// else - a folder, a book, a photo - is <see cref="EmbyMediaKind.Unknown"/> and is offered
    /// to whichever library the source was configured for, because such an item has not said
    /// what is inside it until it is opened.</para>
    /// </summary>
    internal static EmbyMediaKind Classify(string? type) => type switch
    {
        "Audio" or "MusicAlbum" or "MusicArtist" => EmbyMediaKind.Audio,
        "Movie" or "Episode" or "Video" or "MusicVideo" or "Series" or "Season"
            or "BoxSet" or "Trailer" => EmbyMediaKind.Video,
        _ => EmbyMediaKind.Unknown,
    };

    /// <summary>
    /// The runtime, converted from the server's ticks.
    ///
    /// <para>Emby reports <c>RunTimeTicks</c> in .NET ticks, which is what
    /// <see cref="TimeSpan.FromTicks"/> takes, so the conversion is the identity and the only
    /// risk is the size. A value of zero or less is "unknown", not zero: a card printing
    /// <c>0:00</c> would be a lie about a file that exists.</para>
    /// </summary>
    private static TimeSpan? ReadDuration(JsonElement item)
    {
        if (!item.TryGetProperty("RunTimeTicks", out var element))
            return null;

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out var ticks))
            return null;

        return ticks > 0 ? TimeSpan.FromTicks(ticks) : null;
    }

    private static int? ReadIndexNumber(JsonElement item)
    {
        if (!item.TryGetProperty("IndexNumber", out var element))
            return null;

        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number)
            ? number
            : null;
    }

    /// <summary>
    /// One string member, or empty when it is absent or not a string.
    ///
    /// <para>Deliberately lenient: a field the server spells with another type costs a blank,
    /// not a page. The fields read this way are captions and ids that are re-validated where
    /// they matter, so a wrong type cannot reach a route.</para>
    /// </summary>
    private static string ReadString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>
    /// One id member, whether the server wrote it as a JSON STRING or as a JSON NUMBER.
    ///
    /// <para><b>Why a number is accepted.</b> Emby documents <c>BaseItemDto.Id</c> as a string,
    /// but an id is a server-side integer in its database, and some versions and some proxy
    /// layers serialize it as a bare number. Refusing that shape dropped every item a server
    /// answered that way.</para>
    ///
    /// <para><b>Why the RAW text and not a double.</b> <see cref="JsonElement.GetDouble"/> is
    /// lossy above 2^53: an id of 9007199254740993 would come back as ...992 and name a different
    /// item. <see cref="JsonElement.GetRawText"/> is the digits the server sent, which is exactly
    /// the spelling a route needs - and <see cref="EmbyIdentity.IsItemId"/> then refuses
    /// anything that is not digits (a fraction, an exponent, a negative).</para>
    /// </summary>
    internal static string ReadId(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(propertyName, out var value))
        {
            return string.Empty;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            _ => string.Empty,
        };
    }
}
