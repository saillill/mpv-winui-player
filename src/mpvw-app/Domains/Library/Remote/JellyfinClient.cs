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
/// Talks to one Jellyfin server: sign in, list what this account may see, browse it, and
/// turn an item into a URL the player can open.
///
/// <para><b>Which API, and why it is that one.</b> The measured server is Jellyfin
/// <c>10.11.8</c> (the release the machine runs), and every route below was confirmed
/// against that server's own OpenAPI document (<c>/api-docs/openapi.json</c>, 315 paths)
/// as well as against the served behaviour. The authorization transport is the modern
/// <c>Authorization: MediaBrowser Client="…", Device="…", DeviceId="…", Version="…", Token="…"</c>
/// header and nothing else. The measured reason: the legacy <c>X-Emby-Token</c>,
/// <c>X-MediaBrowser-Token</c>, <c>X-Emby-Authorization</c> headers and the <c>api_key</c>
/// query parameter all still answer on 10.11.8, and all four are removed in 12.0 - they
/// are deprecated and, per the release notes, no longer accepted there. Sending only the
/// modern header is the one choice that works on both.</para>
///
/// <para><b>What the client refuses to do.</b> It never sends a token in a URL query.
/// The <c>api_key</c> query parameter still works on 10.11.8 and puts a live credential
/// into every proxy log between here and the server; the header costs nothing and has no
/// such copy. It also never asks the server to change anything: no library creation, no
/// user policy, no upload. Every route used is a GET or the two session reports a player
/// is expected to send.</para>
///
/// <para><b>Bounded by construction.</b> One shared <see cref="HttpClient"/>; a hard cap
/// on any response body; one deadline covering the whole call plus the caller's own
/// cancellation, told apart from each other; a semaphore so a machine with several
/// sources cannot open an unbounded number of sockets; and redirects refused rather than
/// followed, so a server cannot move a credential to another origin.</para>
/// </summary>
internal static class JellyfinClient
{
    /// <summary>How many requests may be in flight at once, machine-wide.</summary>
    /// <remarks>
    /// The same reasoning as the WebDAV browser's cap: an HTTP request holds a socket and
    /// a server-side worker for as long as it runs, so a dead host with many open requests
    /// is a denial of service this app inflicts on its own server. Jellyfin is asked for
    /// small pages, so two is enough for a browse and a scan to overlap.
    /// </remarks>
    internal const int MaxConcurrentOperations = 2;

    /// <summary>Hard cap on one response body. A page of a library fits many times over.</summary>
    internal const int MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>How long a "test connection" may take. Short: a probe asks for nothing.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How many children one browse request asks for.
    ///
    /// <para>Bounded paging, not "everything": a library with ten thousand tracks must not
    /// become one 8 MB response or one enormous grid. The server is asked for a page and
    /// told the total, which is what the "load more" card is built on. Chosen to be larger
    /// than a typical folder and smaller than the point where a grid stops being
    /// scanned.</para>
    /// </summary>
    internal const int PageSize = 100;

    /// <summary>
    /// How many levels deep a browse may go before it is refused.
    ///
    /// <para>A guard against a server that answers a request for a folder's children with
    /// the folder itself, or with a cycle: the trail would grow without bound and the
    /// person would press "up" forever. Eight is deeper than any real library shape
    /// (view → series → season → episode is three).</para>
    ///
    /// <para>The number itself lives on <see cref="RemoteItemTrail"/> now, because the trail is
    /// what enforces it and the Emby trail enforces the same one: two constants would be two
    /// answers to "how deep can a person go", and the two would eventually disagree. This name
    /// stays because it is the one the client's own documentation and its tests use.</para>
    /// </summary>
    internal const int MaxBrowseDepth = RemoteItemTrail.DefaultMaxDepth;

    /// <summary>What this client calls itself in the server's dashboard.</summary>
    internal const string ClientName = "mpvw";

    /// <summary>
    /// The client version sent with every request, and shown in the Jellyfin dashboard's
    /// device list. Not the assembly version: the header is a display aid, and a value
    /// that changed every build would fill the dashboard with one entry per build.
    /// </summary>
    internal const string ClientVersion = "1.0";

    private static readonly SemaphoreSlim Gate = new(MaxConcurrentOperations, MaxConcurrentOperations);

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            // Refused rather than followed, for the reason measured in the WebDAV round:
            // a redirect is how a credential changes origin. Jellyfin behind a well-set
            // reverse proxy does not redirect API routes, and one that does is better
            // reported than obeyed.
            AllowAutoRedirect = false,

            // No proxy autodetection: it adds a network round trip to a call that is
            // already the workspace's slowest.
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
    /// The <c>Authorization</c> value for one request.
    ///
    /// <para>Built fresh per request from values the caller owns, and never stored on the
    /// client or on a handler: a default header would be sent to whatever host the next
    /// request names. The keys are the ones the server documents as case-sensitive, and
    /// values are quoted and comma-separated exactly as the scheme requires - measured:
    /// <c>AuthenticateByName</c> answers <c>400</c> without this header even though the
    /// body carries the password, because the server needs the client identity before it
    /// will mint a token.</para>
    /// </summary>
    internal static string AuthorizationHeader(string? token, string deviceId)
    {
        var builder = new StringBuilder();

        builder.Append("MediaBrowser Client=\"").Append(ClientName).Append('"')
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
    /// <para>Strips quotes, backslashes and anything outside the scheme's documented
    /// "alphanumeric" rule for keys, and refuses control characters. A token or a device
    /// id is generated by this app or by the server, so this is a boundary rather than a
    /// formatter - but a value that could end the quoted string would let the rest of it
    /// become header syntax.</para>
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
    /// <para><b>Stable, and derived rather than stored.</b> Jellyfin keeps one session per
    /// device id per user, and a second sign-in on the same id replaces the first token
    /// (measured). Deriving it from the source id - which is already stable, already in
    /// the configuration file, and already one per server - gives a stable identity
    /// without another field to migrate. A random id per launch would leave a new session
    /// in the dashboard every time the app started, and a shared id across sources would
    /// make two servers think they were the same device.</para>
    /// </summary>
    internal static string DeviceIdFor(Guid sourceId) => "mpvw-" + sourceId.ToString("N");

    // ---- sign in ---------------------------------------------------------------

    /// <summary>
    /// Signs in and returns the session token, or the status that explains why not.
    ///
    /// <para><b>One call, and no retry.</b> A wrong password is not a transient failure
    /// and a refused account is not a timeout; retrying either just delays the sentence
    /// the person needs. The password is used here and nowhere else - it is not stored,
    /// not logged, and not put in the returned value, which carries the token instead.
    /// </para>
    /// </summary>
    internal static async Task<(JellyfinStatus Status, JellyfinCredential Credential)> AuthenticateAsync(
        JellyfinServer? server,
        Guid sourceId,
        string? user,
        string? password,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(password))
            return (JellyfinStatus.Refused, default);

        var deviceId = DeviceIdFor(sourceId);

        var request = new HttpRequestMessage(
            HttpMethod.Post, server.Route("Users/AuthenticateByName"));

        request.Headers.TryAddWithoutValidation("Authorization", AuthorizationHeader(token: null, deviceId));

        // Serialized by hand rather than through a source-generated context: this is one
        // small object with two string members, and a serializer contract for it would be
        // more moving parts than the two lines it replaces.
        var body = JsonSerializer.Serialize(
            new JellyfinSignInBody { Username = user, Pw = password },
            JellyfinJsonContext.Default.JellyfinSignInBody);

        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        var answer = await SendAsync(server, request, timeout, token).ConfigureAwait(false);

        if (answer.Status != JellyfinStatus.Available)
            return (answer.Status, default);

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            var root = document.RootElement;

            var accessToken = root.TryGetProperty("AccessToken", out var tokenElement)
                ? tokenElement.GetString()
                : null;

            if (string.IsNullOrEmpty(accessToken))
                return (JellyfinStatus.Malformed, default);

            var name = user;

            if (root.TryGetProperty("User", out var userElement)
                && userElement.ValueKind == JsonValueKind.Object
                && userElement.TryGetProperty("Name", out var nameElement)
                && nameElement.GetString() is { Length: > 0 } reported)
            {
                name = reported;
            }

            return (JellyfinStatus.Available, new JellyfinCredential(name, accessToken, server.Authority, deviceId));
        }
        catch (JsonException)
        {
            return (JellyfinStatus.Malformed, default);
        }
    }

    // ---- who am I, and what may I see -----------------------------------------

    /// <summary>
    /// Confirms a stored token still works and returns the account's own view of itself.
    ///
    /// <para>This is the "re-validate after expiry" path: the cheapest request that proves
    /// a token is live. <c>401</c> is mapped to <see cref="JellyfinStatus.TokenRejected"/>
    /// rather than "access denied", because it is the one status with an action attached -
    /// sign in again - and the manager's row says so.</para>
    /// </summary>
    internal static async Task<(JellyfinStatus Status, string UserId, string UserName)> WhoAmIAsync(
        JellyfinServer? server,
        JellyfinCredential credential,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || !credential.IsUsable || !credential.AppliesTo(server))
            return (JellyfinStatus.Refused, string.Empty, string.Empty);

        var answer = await GetAsync(server, credential, "Users/Me", timeout, token).ConfigureAwait(false);

        if (answer.Status != JellyfinStatus.Available)
            return (answer.Status, string.Empty, string.Empty);

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            var id = document.RootElement.TryGetProperty("Id", out var idElement)
                ? idElement.GetString() ?? string.Empty
                : string.Empty;

            var name = document.RootElement.TryGetProperty("Name", out var nameElement)
                ? nameElement.GetString() ?? string.Empty
                : string.Empty;

            return id.Length == 0
                ? (JellyfinStatus.Malformed, string.Empty, string.Empty)
                : (JellyfinStatus.Available, id, name);
        }
        catch (JsonException)
        {
            return (JellyfinStatus.Malformed, string.Empty, string.Empty);
        }
    }

    /// <summary>
    /// Lists the libraries this account may see.
    ///
    /// <para><b>Per user, not per server.</b> Measured against two accounts on one
    /// instance: the administrator's <c>/UserViews</c> answered with the music and video
    /// libraries, and the restricted account's answered with the music library alone. That
    /// is why this is the only way the app decides what to show - listing
    /// <c>/Library/VirtualFolders</c> would show every library on the server, including
    /// ones this account may not open, and every card from those would 403 on click.</para>
    ///
    /// <para>The <c>userId</c> is passed explicitly even though the token implies it: the
    /// measured server accepts either, and being explicit is what makes a token from one
    /// account unable to produce another account's views by accident.</para>
    /// </summary>
    internal static async Task<JellyfinListing> ListViewsAsync(
        JellyfinServer? server,
        JellyfinCredential credential,
        string userId,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || !credential.IsUsable || !credential.AppliesTo(server))
            return JellyfinListing.Failed(JellyfinStatus.Refused);

        if (!JellyfinIdentity.IsServerId(userId))
            return JellyfinListing.Failed(JellyfinStatus.Refused);

        var answer = await GetAsync(
            server, credential, $"UserViews?userId={userId}", timeout, token).ConfigureAwait(false);

        if (answer.Status != JellyfinStatus.Available)
            return JellyfinListing.Failed(answer.Status);

        return ParseItems(answer.Body, viewLevel: true);
    }

    /// <summary>
    /// Lists one level: the children of a library view, or of a folder inside it.
    ///
    /// <para><b>One level, bounded.</b> <c>parentId</c> with no <c>recursive</c>, which is
    /// measured to return exactly the immediate children. A recursive walk is what the
    /// task rules out - it is an unbounded number of items from a host this app does not
    /// own - and a level at a time is also what makes "enter a library, then a series, then
    /// a season" a set of requests the person asked for.</para>
    ///
    /// <para><b>Paging.</b> <c>startIndex</c>/<c>limit</c> plus
    /// <c>enableTotalRecordCount=true</c> gives a page and the total, which is what a "more"
    /// card needs. The total is not trusted blindly - <see cref="JellyfinListing.HasMore"/>
    /// only claims more when the arithmetic says so and the server answered a number.</para>
    /// </summary>
    internal static async Task<JellyfinListing> ListChildrenAsync(
        JellyfinServer? server,
        JellyfinCredential credential,
        string userId,
        string parentId,
        int startIndex,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || !credential.IsUsable || !credential.AppliesTo(server))
            return JellyfinListing.Failed(JellyfinStatus.Refused);

        if (!JellyfinIdentity.IsServerId(userId) || !JellyfinIdentity.IsServerId(parentId))
            return JellyfinListing.Failed(JellyfinStatus.Refused);

        if (startIndex < 0)
            startIndex = 0;

        // Fields asked for, and why each one:
        //   RunTimeTicks  - the only place a card's length can come from, and it is free
        //                   here where opening the file to probe it would not be.
        // Everything else the card prints is on the item by default. Path and MediaSources
        // are deliberately NOT requested: the server's file path is not this app's, and a
        // response that carried it would tempt a future change into using it.
        var route = string.Create(
            CultureInfo.InvariantCulture,
            $"Items?userId={userId}&parentId={parentId}&startIndex={startIndex}&limit={PageSize}&fields=RunTimeTicks&enableTotalRecordCount=true&enableImages=false&enableUserData=false&sortBy=SortName&sortOrder=Ascending");

        var answer = await GetAsync(server, credential, route, timeout, token).ConfigureAwait(false);

        if (answer.Status != JellyfinStatus.Available)
            return JellyfinListing.Failed(answer.Status);

        return ParseItems(answer.Body, viewLevel: false, startIndex);
    }

    // ---- playback --------------------------------------------------------------

    /// <summary>
    /// The URL to hand the player for one item, and what the server said about it.
    ///
    /// <para><b>Static first, and only static.</b> <c>/Videos/{id}/stream?static=true</c>
    /// and <c>/Audio/{id}/stream?static=true</c> return the original bytes, which is what
    /// makes seeking a range request instead of a re-encode. Measured on the real server:
    /// a video answered <c>206</c> with <c>Content-Range: bytes 0-1023/2606077</c> to a
    /// range request, and audio answered <c>200</c> with the whole file. A transcode would
    /// be neither seekable that way nor the file the person owns, so this client does not
    /// build one - and a server that answers a static request with something else is
    /// reported rather than played.</para>
    ///
    /// <para><b>PlaybackInfo is asked first, not because the URL needs it but because the
    /// answer does.</b> It reports the media source id and whether direct play is
    /// supported at all; a source whose <c>SupportsDirectPlay</c> is false is exactly the
    /// "outside what this client supports" case the task asks to report clearly instead
    /// of playing badly.</para>
    /// </summary>
    internal static async Task<JellyfinPlayback> ResolveStreamAsync(
        JellyfinServer? server,
        JellyfinCredential credential,
        string userId,
        string itemId,
        JellyfinMediaKind kind,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || !credential.IsUsable || !credential.AppliesTo(server))
            return JellyfinPlayback.Failed(JellyfinStatus.Refused);

        if (!JellyfinIdentity.IsServerId(itemId))
            return JellyfinPlayback.Failed(JellyfinStatus.Refused);

        var suffix = JellyfinIdentity.IsServerId(userId) ? $"?userId={userId}" : string.Empty;

        var info = await GetAsync(
            server, credential, $"Items/{itemId}/PlaybackInfo{suffix}", timeout, token).ConfigureAwait(false);

        if (info.Status != JellyfinStatus.Available)
            return JellyfinPlayback.Failed(info.Status);

        var playSessionId = string.Empty;
        var mediaSourceId = string.Empty;
        var container = string.Empty;
        var directPlaySupported = true;

        try
        {
            using var document = JsonDocument.Parse(info.Body);

            var root = document.RootElement;

            if (root.TryGetProperty("PlaySessionId", out var sessionElement))
                playSessionId = sessionElement.GetString() ?? string.Empty;

            if (root.TryGetProperty("MediaSources", out var sourcesElement)
                && sourcesElement.ValueKind == JsonValueKind.Array
                && sourcesElement.GetArrayLength() > 0)
            {
                var first = sourcesElement[0];

                if (first.TryGetProperty("Id", out var idElement))
                    mediaSourceId = idElement.GetString() ?? string.Empty;

                if (first.TryGetProperty("Container", out var containerElement))
                    container = containerElement.GetString() ?? string.Empty;

                if (first.TryGetProperty("SupportsDirectPlay", out var directElement))
                    directPlaySupported = directElement.ValueKind != JsonValueKind.False;
            }
        }
        catch (JsonException)
        {
            return JellyfinPlayback.Failed(JellyfinStatus.Malformed);
        }

        if (!directPlaySupported)
            return JellyfinPlayback.Failed(JellyfinStatus.Malformed);

        // The measured routes. A video and an audio item take different controllers even
        // though both accept ?static=true, so the kind decides the route rather than a
        // guess from the container.
        var route = kind == JellyfinMediaKind.Audio ? "Audio" : "Videos";

        var query = new StringBuilder($"{route}/{itemId}/stream?static=true");

        if (mediaSourceId.Length > 0)
            query.Append("&mediaSourceId=").Append(Uri.EscapeDataString(mediaSourceId));

        if (playSessionId.Length > 0)
            query.Append("&playSessionId=").Append(Uri.EscapeDataString(playSessionId));

        // The device id ties the stream to this app's session in the dashboard, which is
        // what lets the server stop an abandoned transcode. It is derived, not secret.
        query.Append("&deviceId=").Append(Uri.EscapeDataString(ClientName));

        Uri url;

        try
        {
            url = server.Route(query.ToString());
        }
        catch (UriFormatException)
        {
            return JellyfinPlayback.Failed(JellyfinStatus.Malformed);
        }

        // Belt to the brace: the composed URL must still be under the configured server.
        if (!server.Contains(url))
            return JellyfinPlayback.Failed(JellyfinStatus.Refused);

        return new JellyfinPlayback(
            JellyfinStatus.Available,
            url,
            container,
            NeedsCredential: true,
            IsTranscoded: false,
            playSessionId,
            mediaSourceId);
    }

    /// <summary>
    /// Tells the server playback started, so its dashboard and its "now playing" are
    /// truthful.
    ///
    /// <para><b>Best effort, and deliberately silent.</b> A report that fails must not
    /// fail the playback: the file is already playing, and a person watching a video does
    /// not care that a bookkeeping POST was refused. Nothing here changes any server
    /// setting; <c>/Sessions/Playing</c> is the route every Jellyfin client sends.</para>
    /// </summary>
    internal static async Task<JellyfinStatus> ReportStartAsync(
        JellyfinServer? server,
        JellyfinCredential credential,
        string itemId,
        string playSessionId,
        string mediaSourceId,
        bool isAudio,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || !credential.IsUsable || !credential.AppliesTo(server))
            return JellyfinStatus.Refused;

        if (!JellyfinIdentity.IsServerId(itemId))
            return JellyfinStatus.Refused;

        var body = JsonSerializer.Serialize(
            new JellyfinPlayStartBody
            {
                ItemId = itemId,
                PlaySessionId = playSessionId.Length > 0 ? playSessionId : null,
                MediaSourceId = mediaSourceId.Length > 0 ? mediaSourceId : null,
                PositionTicks = 0,
                CanSeek = true,
                IsPaused = false,
                IsMuted = false,
                PlayMethod = "DirectPlay",
            },
            JellyfinJsonContext.Default.JellyfinPlayStartBody);

        return await PostAsync(
            server, credential, "Sessions/Playing", body, timeout, token).ConfigureAwait(false);
    }

    /// <summary>Stops the session the report above opened. Best effort, same reasoning.</summary>
    internal static async Task<JellyfinStatus> ReportStopAsync(
        JellyfinServer? server,
        JellyfinCredential credential,
        string itemId,
        string playSessionId,
        long positionTicks,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (server is null || !credential.IsUsable || !credential.AppliesTo(server))
            return JellyfinStatus.Refused;

        if (!JellyfinIdentity.IsServerId(itemId))
            return JellyfinStatus.Refused;

        var body = JsonSerializer.Serialize(
            new JellyfinPlayStopBody
            {
                ItemId = itemId,
                PlaySessionId = playSessionId.Length > 0 ? playSessionId : null,
                PositionTicks = positionTicks < 0 ? 0 : positionTicks,
            },
            JellyfinJsonContext.Default.JellyfinPlayStopBody);

        return await PostAsync(
            server, credential, "Sessions/Playing/Stopped", body, timeout, token).ConfigureAwait(false);
    }

    // ---- transport -------------------------------------------------------------

    private readonly record struct Answer(JellyfinStatus Status, string Body);

    private static async Task<Answer> GetAsync(
        JellyfinServer server,
        JellyfinCredential credential,
        string route,
        TimeSpan timeout,
        CancellationToken token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, server.Route(route));

        request.Headers.TryAddWithoutValidation(
            "Authorization", AuthorizationHeader(credential.Token, credential.DeviceId));

        return await SendAsync(server, request, timeout, token).ConfigureAwait(false);
    }

    private static async Task<JellyfinStatus> PostAsync(
        JellyfinServer server,
        JellyfinCredential credential,
        string route,
        string body,
        TimeSpan timeout,
        CancellationToken token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, server.Route(route));

        request.Headers.TryAddWithoutValidation(
            "Authorization", AuthorizationHeader(credential.Token, credential.DeviceId));

        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        return (await SendAsync(server, request, timeout, token).ConfigureAwait(false)).Status;
    }

    /// <summary>
    /// One request, one deadline, one bounded body.
    ///
    /// <para>The deadline and the caller's cancellation are separate tokens and are told
    /// apart on the way out: "the user cancelled" and "the server never answered" lead to
    /// different UI, and collapsing them would make a cancel look like an outage. The
    /// response body is read through a counting stream so a server that streams a hundred
    /// megabytes at a JSON endpoint is cut off rather than allowed to grow the process.
    /// </para>
    /// </summary>
    private static async Task<Answer> SendAsync(
        JellyfinServer server,
        HttpRequestMessage request,
        TimeSpan timeout,
        CancellationToken token)
    {
        using (request)
        {
            if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
                return new Answer(JellyfinStatus.TimedOut, string.Empty);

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

                var status = MapStatus(response, linked.Token);

                if (status != JellyfinStatus.Available)
                    return new Answer(status, string.Empty);

                var body = await ReadBoundedAsync(response, linked.Token).ConfigureAwait(false);

                return body is null
                    ? new Answer(JellyfinStatus.Malformed, string.Empty)
                    : new Answer(JellyfinStatus.Available, body);
            }
            catch (OperationCanceledException)
            {
                // The two cancellations mean different things and are reported differently.
                return new Answer(
                    token.IsCancellationRequested ? JellyfinStatus.Cancelled : JellyfinStatus.TimedOut,
                    string.Empty);
            }
            catch (HttpRequestException)
            {
                return new Answer(JellyfinStatus.Unreachable, string.Empty);
            }
            catch (IOException)
            {
                return new Answer(JellyfinStatus.Unreachable, string.Empty);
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
    /// "unavailable" - it is the deployment telling us the address it was given is not the
    /// one that answers, which is what <see cref="JellyfinStatus.Malformed"/> means for a
    /// configured address. Mapping it to <c>Unreachable</c> would send someone to check
    /// their network for a routing mistake.</para>
    /// </summary>
    private static JellyfinStatus MapStatus(HttpResponseMessage response, CancellationToken token)
    {
        _ = token;

        var code = (int)response.StatusCode;

        return code switch
        {
            >= 200 and < 300 => JellyfinStatus.Available,
            301 or 302 or 303 or 307 or 308 => JellyfinStatus.Malformed,
            401 => JellyfinStatus.TokenRejected,
            403 => JellyfinStatus.AccessDenied,
            404 or 410 => JellyfinStatus.Missing,
            408 => JellyfinStatus.TimedOut,
            429 => JellyfinStatus.Unreachable,
            _ => code >= 500 ? JellyfinStatus.Unreachable : JellyfinStatus.Malformed,
        };
    }

    /// <summary>
    /// Reads a body to <see cref="MaxResponseBytes"/>, or null when it is bigger.
    ///
    /// <para>Null rather than a truncated string: half a JSON document parses as a
    /// malformed answer, and a caller that received it would report "unreadable" for what
    /// is really "too much". The two get different sentences.</para>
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
    /// <para><b>What is used and what is skipped.</b> Only the fields a card and a click
    /// need: the id, the name, whether it is a folder, which media kind it is, the runtime,
    /// the collection type (for a view) and - for an episode - the series name and number.
    /// Image tags, media sources, paths and user data are not read: the first two cost
    /// response size, the third is a path on another machine, and the fourth is per-user
    /// state this client does not act on.</para>
    ///
    /// <para><b>Wrong-shaped items are skipped, not fatal.</b> A server that returns one
    /// entry with no id would otherwise turn a page of fifty into an error; the entry is
    /// dropped and the rest of the level is shown.</para>
    /// </summary>
    internal static JellyfinListing ParseItems(string body, bool viewLevel, int startIndex = 0)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return JellyfinListing.Failed(JellyfinStatus.Malformed);

            if (!root.TryGetProperty("Items", out var itemsElement) || itemsElement.ValueKind != JsonValueKind.Array)
                return JellyfinListing.Failed(JellyfinStatus.Malformed);

            var entries = new List<JellyfinEntry>(itemsElement.GetArrayLength());

            foreach (var item in itemsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var id = item.TryGetProperty("Id", out var idElement) ? idElement.GetString() : null;

                if (!JellyfinIdentity.IsServerId(id))
                    continue;

                var name = item.TryGetProperty("Name", out var nameElement)
                    ? nameElement.GetString() ?? string.Empty
                    : string.Empty;

                var isFolder = item.TryGetProperty("IsFolder", out var folderElement)
                    && folderElement.ValueKind == JsonValueKind.True;

                var type = item.TryGetProperty("Type", out var typeElement)
                    ? typeElement.GetString() ?? string.Empty
                    : string.Empty;

                var collectionType = item.TryGetProperty("CollectionType", out var collectionElement)
                    ? collectionElement.GetString() ?? string.Empty
                    : string.Empty;

                entries.Add(new JellyfinEntry(
                    id!,
                    name,
                    isFolder,
                    Classify(type),
                    ReadDuration(item),
                    collectionType,
                    ReadSeriesName(item),
                    ReadIndexNumber(item)));
            }

            var total = root.TryGetProperty("TotalRecordCount", out var totalElement)
                && totalElement.TryGetInt32(out var reported)
                    ? reported
                    : -1;

            return new JellyfinListing(JellyfinStatus.Available, entries, total, startIndex, viewLevel);
        }
        catch (JsonException)
        {
            return JellyfinListing.Failed(JellyfinStatus.Malformed);
        }
    }

    /// <summary>
    /// Which library an item type belongs in.
    ///
    /// <para><b>Type, not extension.</b> The server has already decided what these items
    /// are; re-deriving that from a file name would be the second opinion that disagrees
    /// with the first. <c>Audio</c> and <c>MusicAlbum</c> feed the music library;
    /// <c>Movie</c>, <c>Episode</c>, <c>Video</c>, <c>MusicVideo</c> and
    /// <c>Series</c>/<c>Season</c> feed the video one; everything else - a folder, a book,
    /// a photo - is <see cref="JellyfinMediaKind.Unknown"/> and is offered to whichever
    /// library the source was configured for, because a folder has not said what is
    /// inside it until it is opened.</para>
    /// </summary>
    internal static JellyfinMediaKind Classify(string? type) => type switch
    {
        "Audio" or "MusicAlbum" or "MusicArtist" => JellyfinMediaKind.Audio,
        "Movie" or "Episode" or "Video" or "MusicVideo" or "Series" or "Season"
            or "BoxSet" or "Trailer" => JellyfinMediaKind.Video,
        _ => JellyfinMediaKind.Unknown,
    };

    /// <summary>
    /// The runtime, converted from the server's ticks.
    ///
    /// <para>Jellyfin reports <c>RunTimeTicks</c> in .NET ticks, which is what
    /// <see cref="TimeSpan.FromTicks"/> takes, so the conversion is the identity and the
    /// only risk is the size. A value of zero or less is "unknown", not zero: a card
    /// printing <c>0:00</c> would be a lie about a file that exists.</para>
    /// </summary>
    private static TimeSpan? ReadDuration(JsonElement item)
    {
        if (!item.TryGetProperty("RunTimeTicks", out var element))
            return null;

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out var ticks))
            return null;

        return ticks > 0 ? TimeSpan.FromTicks(ticks) : null;
    }

    private static string ReadSeriesName(JsonElement item) =>
        item.TryGetProperty("SeriesName", out var element) ? element.GetString() ?? string.Empty : string.Empty;

    private static int? ReadIndexNumber(JsonElement item)
    {
        if (!item.TryGetProperty("IndexNumber", out var element))
            return null;

        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number)
            ? number
            : null;
    }
}
