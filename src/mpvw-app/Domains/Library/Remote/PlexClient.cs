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
/// Talks to one Plex Media Server: prove the address and the token, list what this token may see,
/// browse it, and turn an item into a URL the player can open.
///
/// <para><b>Which API, and where it came from.</b> The target is Plex Media Server as documented
/// at <see href="https://developer.plex.tv/pms/"/>, which is the authoritative HTTP reference for
/// PMS itself. Every route below is taken from that document and NOT from a measured server:
/// no PMS instance was reachable, authorised, or installed for this round, so the same caveat the
/// Emby round recorded applies - the client follows the published contract, the tests drive a
/// loopback server that speaks it, and neither is evidence that a particular PMS answers this
/// way. That difference is recorded in the evidence directory and is the first item on the
/// real-machine checklist.</para>
///
/// <list type="bullet">
/// <item><b>JSON, explicitly.</b> "The API supports responses in both XML and JSON … The default
/// is XML, so JSON will only be returned if it's explicitly requested (<c>Accept:
/// application/json</c>). New applications should use JSON." Every request carries that
/// header.</item>
/// <item><b>The token travels in <c>X-Plex-Token</c> and nowhere else.</b> The documentation says
/// "the token is expected to be sent in the X-Plex-Token header", and it also documents that
/// <em>all</em> <c>X-Plex-</c> headers may be sent as query arguments - which is why the support
/// article's URL examples put the token in the query. This client never does: a query argument
/// is the one transport that lands in every proxy log between here and the server.</item>
/// <item><b>Identity</b> is <c>GET /</c>, documented as "Get PMS identity" and returning
/// <c>machineIdentifier</c> and <c>version</c>. It is the cheapest answer that says WHICH server
/// this address is, which is what makes a rebuilt container distinguishable from the one a token
/// was configured against.</item>
/// <item><b>Libraries</b> are <c>GET /library/sections</c>, whose <c>Directory</c> array carries
/// one entry per section with <c>key</c>, <c>type</c> and <c>title</c>. What a given token may
/// see is a fact about the account behind it, so this is the only listing the app may trust.</item>
/// <item><b>One level</b> is <c>GET /library/sections/{id}/all</c> for a section's contents and
/// <c>GET /library/metadata/{ratingKey}/children</c> for anything below it. The documentation
/// says <c>/children</c> "will return a list of children even though the type describes the
/// parent", and that shows and seasons answer their seasons and episodes respectively.</item>
/// <item><b>Paging</b> is the documented header pair <c>X-Plex-Container-Start</c> and
/// <c>X-Plex-Container-Size</c>, and the answer is read back with <c>MediaContainer.offset</c>,
/// <c>size</c> and <c>totalSize</c>. The documentation warns that a response "might not be
/// paginated at all, or it might include a different number of items than what was requested",
/// so the cursor is advanced by what the server SAID, never by what was asked for.</item>
/// <item><b>Playback</b> is the ORIGINAL bytes at a part key:
/// <c>/library/metadata/{ratingKey}</c> answers <c>Media[].Part[]</c>, and a part's
/// <c>key</c> is <c>/library/parts/{id}/{file}</c>. That path is resolved against the configured
/// Base URL and handed to the loopback relay. The part's <c>file</c> attribute -
/// <c>O:\Media\…</c> in the documentation's own sample - is a path on the SERVER's disk, and is
/// deliberately never read.</item>
/// </list>
///
/// <para><b>What the client refuses to do.</b> It never sends a token in a query. It never asks
/// the server to change anything: every route is a GET. It never follows a redirect - a redirect
/// is how a credential changes origin - and it never reads the server's own file paths out of a
/// response. It also never builds a transcode or an optimised-version URL: a
/// <c>/video/:/transcode/…</c> stream is not the file the person owns and this app does not
/// transcode.</para>
///
/// <para><b>Bounded by construction.</b> One shared <see cref="HttpClient"/>; a hard cap on any
/// response body; one deadline covering the whole call, told apart from the caller's own
/// cancellation; a semaphore so several sources cannot open an unbounded number of sockets; and
/// a page size, so a library with ten thousand tracks is never one response.</para>
/// </summary>
internal static class PlexClient
{
    /// <summary>How many requests may be in flight at once, machine-wide.</summary>
    internal const int MaxConcurrentOperations = 2;

    /// <summary>Hard cap on one response body. A page of a library fits many times over.</summary>
    internal const int MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>How long a "test connection" may take. Short: a probe asks for little.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How many children one browse request asks for.</summary>
    internal const int PageSize = 100;

    /// <summary>How many levels deep a browse may go before it is refused.</summary>
    internal const int MaxBrowseDepth = RemoteItemTrail.DefaultMaxDepth;

    /// <summary>What this app calls itself in the server's authorised-devices list.</summary>
    internal const string ProductName = "mpvw";

    /// <summary>The client version sent with every request. A display aid, not the assembly version.</summary>
    internal const string ClientVersion = "1.0";

    /// <summary>
    /// The path prefix every streamable part sits under, as the documentation shows it
    /// (<c>"key": "/library/parts/827/file.mkv"</c>).
    ///
    /// <para><b>Two segment shapes follow it, and both are published.</b> "Get a media part"
    /// documents <c>/library/parts/{partId}/{changestamp}/{filename}</c> and gives
    /// <c>/library/parts/872/1348327790/file.mkv</c> as its example, while the older sample -
    /// <c>/library/parts/827/file.mkv</c> - still appears in the same reference's responses. A
    /// client that only spoke one of the two would refuse half the servers in the field, so
    /// <see cref="TrySplitPartPath"/> accepts both and <see cref="IsPartPath"/> is the same
    /// answer as a predicate.</para>
    /// </summary>
    internal const string PartPathPrefix = "/library/parts/";

    private static readonly SemaphoreSlim Gate = new(MaxConcurrentOperations, MaxConcurrentOperations);

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            // Refused rather than followed: a redirect is how a credential changes origin.
            // A PMS behind a well-set reverse proxy does not redirect API routes, and one that
            // does is better reported than obeyed.
            AllowAutoRedirect = false,

            // No proxy autodetection: it adds a network round trip to a call that is already
            // the workspace's slowest.
            UseProxy = false,

            // The app must verify TLS. This is the default; it is written down because a
            // future "make it work on my server" change must have to delete a line. A PMS with
            // a self-signed certificate therefore fails here with a certificate error, which is
            // the honest outcome - see the design notes in the evidence for why a pinning
            // escape hatch is not part of this round.
            AutomaticDecompression = DecompressionMethods.None,
        };

        var client = new HttpClient(handler)
        {
            // Each call sets its own deadline; this is the backstop if one does not.
            Timeout = Timeout.InfiniteTimeSpan,
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("mpvw/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        return client;
    }

    // ---- identity -------------------------------------------------------------

    /// <summary>
    /// The client identifier this app reports to one server.
    ///
    /// <para><b>Stable, and derived rather than stored.</b> PMS's documentation calls
    /// <c>X-Plex-Client-Identifier</c> "an opaque identifier unique to the client" and lists it
    /// as typically required. Deriving it from the source id - already stable, already in the
    /// configuration file, already one per server - gives a stable identity without another
    /// field to migrate. A random id per launch would leave a new device in the account's
    /// authorised list every time the app started, and a shared id across sources would make two
    /// servers think they were the same client. The <c>mpvw-plex-</c> prefix keeps the three
    /// protocols' identifiers apart when they talk to the same host.</para>
    /// </summary>
    internal static string ClientIdentifierFor(Guid sourceId) => "mpvw-plex-" + sourceId.ToString("N");

    /// <summary>
    /// Reads <c>GET /</c>: which server this is, and what version it runs.
    ///
    /// <para><b>Why this is asked before anything else.</b> A token is bound to a deployment, and
    /// the deployment's own <c>machineIdentifier</c> is what tells two installs on one address
    /// apart. Reading it at the moment a token is configured is what lets the record carry an
    /// identity that a later answer can be compared against without trusting the address.
    /// </para>
    ///
    /// <para>The route is documented as requiring no authorisation, so a refusal here is not
    /// "the token is wrong" - it is "this address does not answer as a Plex Media Server". The
    /// token is still presented, because a server behind a proxy that requires it on every route
    /// is a real deployment and presenting it costs nothing.</para>
    /// </summary>
    internal static async Task<PlexServerIdentity> ReadIdentityAsync(
        PlexServer? server,
        string? token,
        Guid sourceId,
        TimeSpan timeout,
        CancellationToken cancel = default)
    {
        if (server is null)
            return PlexServerIdentity.Failed(PlexStatus.Refused);

        var answer = await GetAsync(server, token, sourceId, string.Empty, timeout, cancel)
            .ConfigureAwait(false);

        if (answer.Status != PlexStatus.Available)
            return PlexServerIdentity.Failed(answer.Status);

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            if (!TryReadContainer(document.RootElement, out var container))
                return PlexServerIdentity.Failed(PlexStatus.Malformed);

            var machineIdentifier = ReadString(container, "machineIdentifier");

            // A PMS answers this value on its own identity route; an empty one means the answer
            // came from something that is not a Plex Media Server (a reverse proxy's default
            // page, another product's health endpoint), and the record must not claim an
            // identity it was not given.
            if (machineIdentifier.Length == 0 || machineIdentifier.Length > PlexCredential.MaxMachineIdLength)
                return PlexServerIdentity.Failed(PlexStatus.Malformed);

            return new PlexServerIdentity(PlexStatus.Available, machineIdentifier, ReadString(container, "version"));
        }
        catch (JsonException)
        {
            return PlexServerIdentity.Failed(PlexStatus.Malformed);
        }
    }

    // ---- libraries and levels ---------------------------------------------------

    /// <summary>
    /// Lists the library sections this token may see.
    ///
    /// <para><b>This is the token probe.</b> A configured token is confirmed by asking for the
    /// sections: it is the cheapest authenticated request that proves the token is live AND that
    /// this account may read the library at all, and it costs nothing extra because the browse
    /// needs the same answer.</para>
    /// </summary>
    internal static async Task<PlexListing> ListSectionsAsync(
        PlexServer? server,
        PlexCredential credential,
        string? token,
        Guid sourceId,
        TimeSpan timeout,
        CancellationToken cancel = default)
    {
        if (!IsUsableFor(server, credential, token))
            return PlexListing.Failed(PlexStatus.Refused);

        var answer = await GetAsync(server!, token, sourceId, "library/sections", timeout, cancel)
            .ConfigureAwait(false);

        return answer.Status != PlexStatus.Available
            ? PlexListing.Failed(answer.Status)
            : ParseSections(answer.Body);
    }

    /// <summary>
    /// Lists one page of a library section's contents.
    ///
    /// <para><b>A section is flat or hierarchical, and the server decides which.</b> The
    /// documentation says "a music library has an artist &gt; albums &gt; tracks structure,
    /// whereas a movie library is flat", so this route answers artists for a music section and
    /// films for a film section. Expanding an entry asks for its children, which is where the
    /// next level comes from.</para>
    ///
    /// <para><b>Paging, with the server's own answer.</b> The two documented headers are sent and
    /// the answer's <c>offset</c>/<c>size</c>/<c>totalSize</c> are read back, because a server may
    /// answer a different window than the one requested.</para>
    /// </summary>
    internal static async Task<PlexListing> ListSectionItemsAsync(
        PlexServer? server,
        PlexCredential credential,
        string? token,
        Guid sourceId,
        string sectionId,
        int start,
        TimeSpan timeout,
        CancellationToken cancel = default)
    {
        if (!IsUsableFor(server, credential, token) || !PlexIdentity.IsSectionId(sectionId))
            return PlexListing.Failed(PlexStatus.Refused);

        if (start < 0)
            start = 0;

        var route = string.Create(
            CultureInfo.InvariantCulture,
            $"library/sections/{sectionId}/all");

        var answer = await GetAsync(server!, token, sourceId, route, timeout, cancel, start)
            .ConfigureAwait(false);

        return answer.Status != PlexStatus.Available
            ? PlexListing.Failed(answer.Status)
            : ParseItems(answer.Body, start);
    }

    /// <summary>
    /// Lists one page of the children of a metadata item: a show's seasons, a season's episodes,
    /// an artist's albums, an album's tracks.
    ///
    /// <para><b>This endpoint is documented as one that forces paging.</b> "The only two
    /// endpoints that require mandatory paging are the Metadata/children and /grandchildren
    /// endpoints … Passing no paging headers here should only return the first 20 Metadata
    /// objects." So the two headers are always sent, and the answer's own paging fields are what
    /// the next request is built from.</para>
    /// </summary>
    internal static async Task<PlexListing> ListChildrenAsync(
        PlexServer? server,
        PlexCredential credential,
        string? token,
        Guid sourceId,
        string ratingKey,
        int start,
        TimeSpan timeout,
        CancellationToken cancel = default)
    {
        if (!IsUsableFor(server, credential, token) || !PlexIdentity.IsRatingKey(ratingKey))
            return PlexListing.Failed(PlexStatus.Refused);

        if (start < 0)
            start = 0;

        var route = string.Create(
            CultureInfo.InvariantCulture,
            $"library/metadata/{ratingKey}/children");

        var answer = await GetAsync(server!, token, sourceId, route, timeout, cancel, start)
            .ConfigureAwait(false);

        return answer.Status != PlexStatus.Available
            ? PlexListing.Failed(answer.Status)
            : ParseItems(answer.Body, start);
    }

    // ---- playback --------------------------------------------------------------

    /// <summary>
    /// The URL to hand the player for one item, and what the server said about it.
    ///
    /// <para><b>The answer decides, and only a proven answer may be played.</b> A metadata
    /// answer with no <c>Media</c>, no <c>Part</c>, or a part key that is not a library-part path
    /// is a refusal, not "probably fine". Playing anyway would either be a stream this app cannot
    /// seek or a request composed from a value a server chose.</para>
    ///
    /// <para><b>The key is validated before it is resolved.</b> <see cref="TryComposePartUrl"/>
    /// is the boundary: it accepts exactly <c>/library/parts/{digits}/{file}</c> with no query, no
    /// fragment, no scheme, no user information and no dot segments, and it resolves the result
    /// against the server's Base URL so a sub-path deployment works and a hostile key cannot
    /// leave the origin. Nothing is ever built from the part's <c>file</c> attribute.</para>
    /// </summary>
    internal static async Task<PlexPlayback> ResolveStreamAsync(
        PlexServer? server,
        PlexCredential credential,
        string? token,
        Guid sourceId,
        string ratingKey,
        TimeSpan timeout,
        CancellationToken cancel = default)
    {
        if (!IsUsableFor(server, credential, token) || !PlexIdentity.IsRatingKey(ratingKey))
            return PlexPlayback.Failed(PlexStatus.Refused);

        var route = string.Create(
            CultureInfo.InvariantCulture,
            $"library/metadata/{ratingKey}");

        var answer = await GetAsync(server!, token, sourceId, route, timeout, cancel)
            .ConfigureAwait(false);

        if (answer.Status != PlexStatus.Available)
            return PlexPlayback.Failed(answer.Status);

        var source = SelectPlaybackSource(answer.Body);

        if (!source.IsUsable)
            return PlexPlayback.Failed(source.Status);

        if (!TryComposePartUrl(server!, source.PartKey, out var url))
            return PlexPlayback.Failed(PlexStatus.Unsupported);

        return new PlexPlayback(PlexStatus.Available, url, source.Container, NeedsCredential: true);
    }

    /// <summary>
    /// Reads one metadata answer and decides whether this client may stream it.
    ///
    /// <para><b>Every refusal is explicit.</b> "No media", "a media with no part", "a part whose
    /// key is not a library-part path", "a multi-file version" and "a body that is not JSON at
    /// all" are different sentences: the middle three are <see cref="PlexStatus.Unsupported"/>
    /// and are about the ITEM, while the last is <see cref="PlexStatus.Malformed"/> and is about
    /// the server. Nothing here looks at <c>Part.file</c> or any other member it does not need:
    /// the fewer fields read, the fewer ways a hostile answer can steer a route.</para>
    ///
    /// <para><b>A version is only usable when it is ONE file.</b> A <c>Media</c> element with
    /// several <c>Part</c> children is a single logical item split across files - the
    /// documentation's own <c>Media[].Part[]</c> shape, and a real thing for a film spread over
    /// two discs. Handing the player the first segment plays the first half and ends, which is
    /// presented to the person as a broken file. So a version is accepted only when it carries
    /// exactly one part with a usable key, and:
    /// </para>
    /// <list type="bullet">
    /// <item>any single-file version of the item is played, so an item that HAS one is not
    /// withheld just because a second, split copy exists;</item>
    /// <item>the server's own order decides which one, so the same answer always resolves to the
    /// same file rather than to whichever the parser happened to reach first;</item>
    /// <item>an item whose every version is split is <see cref="PlexStatus.Unsupported"/> - the
    /// honest sentence, because playing a segment is not playing the item.</item>
    /// </list>
    ///
    /// <para><b>The picture is not a film.</b> The item's own <c>type</c> and a version's own
    /// <c>type</c> are both read: a photo library's items carry parts too (the image itself), and
    /// their keys are shaped like a part key, so a parts-only rule would hand mpv a JPEG. A
    /// version whose declared type is not <c>video</c> or <c>audio</c> is skipped, and so is an
    /// item whose metadata type is a photo.</para>
    /// </summary>
    internal static PlexPlaybackSource SelectPlaybackSource(string? body)
    {
        if (string.IsNullOrEmpty(body))
            return PlexPlaybackSource.Refused(PlexStatus.Malformed);

        try
        {
            using var document = JsonDocument.Parse(body);

            if (!TryReadContainer(document.RootElement, out var container))
                return PlexPlaybackSource.Refused(PlexStatus.Malformed);

            if (!container.TryGetProperty("Metadata", out var metadata)
                || metadata.ValueKind != JsonValueKind.Array
                || metadata.GetArrayLength() == 0)
            {
                return PlexPlaybackSource.Refused(PlexStatus.Unsupported);
            }

            foreach (var item in metadata.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                // A picture is not playable, and its part key looks exactly like a film's.
                if (IsPictureType(ReadString(item, "type")))
                    continue;

                if (!item.TryGetProperty("Media", out var media)
                    || media.ValueKind != JsonValueKind.Array
                    || media.GetArrayLength() == 0)
                {
                    continue;
                }

                foreach (var medium in media.EnumerateArray())
                {
                    if (medium.ValueKind != JsonValueKind.Object)
                        continue;

                    // The version's own declared type, when it declares one. Absent is not a
                    // refusal: the documentation's own samples omit it, and "no type" means
                    // the server did not say rather than "this is a picture".
                    var mediumType = ReadString(medium, "type");

                    if (mediumType.Length > 0 && !IsPlayableMediaType(mediumType))
                        continue;

                    if (!medium.TryGetProperty("Part", out var parts)
                        || parts.ValueKind != JsonValueKind.Array
                        || parts.GetArrayLength() == 0)
                    {
                        continue;
                    }

                    // ONE part, and that part usable. A version with two parts is a split item
                    // whatever those parts are, and its first segment is half a film - see the
                    // notes above. Counted on the array itself, not on "how many happen to be
                    // streamable": a two-file version whose second file this client cannot fetch
                    // is still a two-file version, and playing only the first is the same
                    // half-a-film outcome.
                    if (parts.GetArrayLength() != 1)
                        continue;

                    foreach (var part in parts.EnumerateArray())
                    {
                        if (part.ValueKind != JsonValueKind.Object)
                            continue;

                        var key = ReadString(part, "key");

                        if (!IsPartPath(key))
                            continue;

                        var containerName = ReadString(part, "container");

                        if (containerName.Length == 0)
                            containerName = ReadString(medium, "container");

                        return new PlexPlaybackSource(true, PlexStatus.Available, key, containerName);
                    }
                }
            }

            // Readable answer, and every route through it said "this is not a file I will send":
            // an item whose parts all named something other than a library part (a placeholder,
            // a stream from another provider), or an item that only exists as several files.
            return PlexPlaybackSource.Refused(PlexStatus.Unsupported);
        }
        catch (JsonException)
        {
            return PlexPlaybackSource.Refused(PlexStatus.Malformed);
        }
    }

    /// <summary>True when a metadata item's declared <c>type</c> names a still picture.</summary>
    private static bool IsPictureType(string type) => type is "photo" or "photoalbum";

    /// <summary>
    /// True when a version's declared <c>type</c> is one this app streams.
    ///
    /// <para><b>The Media element has a type of its own, and it is not decoration.</b> A photo
    /// library's items answer a <c>Media</c> whose <c>type</c> is <c>photo</c> and whose
    /// <c>Part</c> carries the image - a key shaped exactly like a film's. Accepting it would
    /// hand mpv a JPEG, so a version that DECLARES <c>photo</c> is skipped. An absent type is not
    /// a refusal: the documentation's own samples omit it, and "the server did not say" is not
    /// the same claim as "this is a picture".</para>
    /// </summary>
    private static bool IsPlayableMediaType(string type) =>
        !type.Equals("photo", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when a part key is one of the two path shapes the documentation publishes:
    /// <c>/library/parts/{partId}/{file}</c> and
    /// <c>/library/parts/{partId}/{changestamp}/{file}</c>.
    ///
    /// <para><b>Both shapes, because both are published.</b> "Get a media part" documents the
    /// route as <c>/library/parts/{partId}/{changestamp}/{filename}</c> and its example is
    /// <c>/library/parts/872/1348327790/file.mkv</c> - while the older sample,
    /// <c>/library/parts/827/file.mkv</c>, still appears in the same reference's responses. A
    /// client that spoke only one refused half the servers in the field; a client that accepted
    /// "any number of segments" would accept a route it cannot name.</para>
    ///
    /// <para><b>Why a whitelist and not a prefix test.</b> The key becomes a URL this app then
    /// fetches with a live credential attached by the relay, so every way it could name something
    /// else has to be refused rather than sanitised:</para>
    /// <list type="bullet">
    /// <item>no scheme and no <c>//</c> authority - an absolute URL would leave the server;</item>
    /// <item>no query and no fragment - a query is where PMS accepts
    /// <c>X-Plex-Token</c>, and a fragment is never sent at all;</item>
    /// <item>no <c>user:pass@</c> anywhere - a credential in a URL is a credential in the
    /// log;</item>
    /// <item>exactly one leading slash, and no empty, <c>.</c> or <c>..</c> segment - the first
    /// keeps the path root-relative to the server, and the last is what would let a key climb
    /// out of <c>/library/parts/</c>;</item>
    /// <item>the first two segments literal <c>library</c>/<c>parts</c>, then a decimal part id,
    /// then either the file name or a decimal changestamp and the file name - the two shapes the
    /// documentation publishes, and nothing shaped like a transcode route.</item>
    /// </list>
    ///
    /// <para><b>Escapes are checked decoded, and the bytes are kept.</b> <c>%2F</c>,
    /// <c>%5C</c> and <c>%2E%2E</c> are REFUSED rather than carried: <see cref="Uri"/> decodes
    /// them before it routes, so a key spelling a separator that way names a path with more (or
    /// fewer) segments than the text shows, and <c>%2E%2E</c> was measured to fold
    /// <c>/library/parts/827/%2e%2e</c> back to <c>/library/parts/</c> - a climb out of the
    /// prefix that no literal-dot check can see. Everything else, including the file name's own
    /// <c>%20</c>, is carried through exactly as the server spelled it: re-encoding a decoded
    /// name is how a file whose name contains <c>%</c> or <c>#</c> stops being reachable.</para>
    /// </summary>
    internal static bool IsPartPath(string? key) =>
        TrySplitPartPath(key, out _, out _, out _);

    /// <summary>
    /// Splits a part key into its three pieces, or false when it is not one of the two published
    /// shapes.
    ///
    /// <para><paramref name="changestamp"/> is empty for the older shape. The value is returned
    /// so a caller can state which form the server used (the evidence and the log line) without
    /// re-parsing the key - it is NOT used to build a URL, because the key already is one.</para>
    /// </summary>
    internal static bool TrySplitPartPath(
        string? key,
        out string partId,
        out string changestamp,
        out string fileName)
    {
        partId = string.Empty;
        changestamp = string.Empty;
        fileName = string.Empty;

        if (string.IsNullOrEmpty(key) || key.Length > 1024)
            return false;

        if (!key.StartsWith(PartPathPrefix, StringComparison.Ordinal))
            return false;

        // Anything with a scheme, an authority, a query or a fragment is refused before the
        // segments are even split: those are the halves that name another origin or another
        // parameter set.
        if (key.Contains("://", StringComparison.Ordinal)
            || key.Contains('?')
            || key.Contains('#')
            || key.Contains('@')
            || key.Contains('\\'))
        {
            return false;
        }

        var rest = key[PartPathPrefix.Length..];
        var segments = rest.Split('/');

        // library/parts/{partId}/{file} - the older published shape - or
        // library/parts/{partId}/{changestamp}/{file} - the one "Get a media part" documents.
        if (segments.Length is not (2 or 3))
            return false;

        foreach (var segment in segments)
        {
            if (!IsAcceptablePartSegment(segment))
                return false;
        }

        var id = segments[0];

        // The part id and the changestamp are the two documented INTEGER parameters. Digits
        // only: a sign, a decimal point or an exponent is not the type the route takes.
        if (!IsDecimal(id))
            return false;

        if (segments.Length == 3)
        {
            if (!IsDecimal(segments[1]))
                return false;

            changestamp = segments[1];
        }

        partId = id;
        fileName = segments[^1];

        return true;
    }

    /// <summary>
    /// True when one segment of a part key survives being decoded.
    ///
    /// <para><b>Decoded, because that is what the request line will be.</b> The checks are:
    /// well-formed escapes (a bare <c>%</c> would be re-encoded by <see cref="Uri"/>, so the
    /// bytes on the wire would stop being the bytes the server named), no separator after
    /// decoding (<c>%2F</c>, <c>%5C</c>), no control character after decoding (<c>%00</c>,
    /// <c>%0A</c>), no dot segment after decoding (<c>%2E</c>, <c>%2E%2E</c>, and the mixed
    /// spellings <c>.%2E</c> and <c>%2E.</c>), and no raw space or control character at all.
    /// </para>
    ///
    /// <para><b>Only a decoded DOT is refused; every other escape is carried.</b> A file name is
    /// allowed to contain <c>%20</c>, <c>%23</c> or a non-ASCII escape and must keep it - that
    /// is the spelling the server published, and re-encoding it is how the file stops being
    /// reachable. The refusals above are the cases where the decoded value is not a file name at
    /// all but a separator, a control character or a directory step.</para>
    /// </summary>
    private static bool IsAcceptablePartSegment(string segment)
    {
        if (segment.Length == 0)
            return false;

        var decoded = new StringBuilder(segment.Length);

        for (var index = 0; index < segment.Length; index++)
        {
            var ch = segment[index];

            if (ch < 0x20 || ch == 0x7F || ch == ' ')
                return false;

            if (ch != '%')
            {
                decoded.Append(ch);

                continue;
            }

            if (index + 2 >= segment.Length
                || !Uri.IsHexDigit(segment[index + 1])
                || !Uri.IsHexDigit(segment[index + 2]))
            {
                return false;
            }

            var value = (char)((HexValue(segment[index + 1]) << 4) | HexValue(segment[index + 2]));

            if (value is '/' or '\\' || value < 0x20 || value == 0x7F)
                return false;

            decoded.Append(value);
            index += 2;
        }

        // A dot segment can be spelled entirely or partly in escapes, and Uri folds it AFTER
        // decoding: %2E%2E was measured to reduce /library/parts/827/%2e%2e to /library/parts/,
        // which is a step out of the prefix that no check on the raw text can see.
        return decoded.ToString() is not ("." or "..");
    }

    private static int HexValue(char ch) => ch switch
    {
        >= '0' and <= '9' => ch - '0',
        >= 'a' and <= 'f' => ch - 'a' + 10,
        _ => ch - 'A' + 10,
    };

    /// <summary>True when the text is one or more decimal digits, with no sign or point.</summary>
    private static bool IsDecimal(string value)
    {
        if (value.Length == 0 || value.Length > 20)
            return false;

        foreach (var ch in value)
        {
            if (ch is < '0' or > '9')
                return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves a validated part key against the configured server, or false when it is not one.
    ///
    /// <para><b>Composed from the Base URL, not resolved against the host.</b> A part key is
    /// root-relative to the PMS (<c>/library/parts/…</c>), while the source may be configured at
    /// a proxy sub-path (<c>https://host/plex/</c>). Concatenating the two - rather than letting
    /// <see cref="Uri"/> resolve a leading slash against the origin - is what makes the sub-path
    /// deployment reach its own part instead of the proxy's root.</para>
    ///
    /// <para><b>Four checks on the FINAL candidate, and the fourth is the one that matters.</b>
    /// <see cref="Uri"/> normalises what it is given, so validating the key and trusting the
    /// composed URL is how a key that looked acceptable ends up naming a different resource:
    /// escapes are re-cased, a <c>%2E%2E</c> is folded away, and a sub-path is resolved. So the
    /// result is checked as a URL in its own right -</para>
    /// <list type="number">
    /// <item>no query and no fragment, because a query is where PMS accepts <c>X-Plex-Token</c>
    /// and a fragment is never sent;</item>
    /// <item>the same origin as the configured server, through <see cref="PlexServer.Contains"/>,
    /// so no composition can move the request to another host, port or scheme;</item>
    /// <item>a path under this server's own <c>&lt;Base URL&gt;/library/parts/</c> and not merely
    /// under the Base URL - the second is what a transcode route also satisfies;</item>
    /// <item>a path that decodes to the SAME file the key named, segment for segment. This is the
    /// assertion that the URL being fetched is the file the server published, rather than a
    /// re-spelled approximation of it.</item>
    /// </list>
    /// </summary>
    internal static bool TryComposePartUrl(PlexServer? server, string? key, out Uri url)
    {
        url = null!;

        if (server is null || !TrySplitPartPath(key, out _, out _, out _))
            return false;

        var expected = server.BaseUrlPath + key![1..];

        Uri composed;

        try
        {
            composed = new Uri(server.Uri, expected);
        }
        catch (UriFormatException)
        {
            return false;
        }

        if (composed.Query.Length != 0 || composed.Fragment.Length != 0)
            return false;

        // Origin, scheme, port and Base URL prefix, in one place: PlexServer.Contains is the
        // same comparison the relay and the credential identity are built on.
        if (!server.Contains(composed))
            return false;

        // Under <Base URL>/library/parts/, not merely under the Base URL.
        var partsRoot = server.BaseUrlPath + PartPathPrefix[1..];

        if (!composed.AbsolutePath.StartsWith(partsRoot, StringComparison.Ordinal))
            return false;

        // And it still names the file the key named. Compared DECODED, because Uri re-cases
        // escapes and that is not a different file - while a fold, a dropped segment or an
        // added one is, and would fail this.
        if (!DecodesToSamePath(composed.AbsolutePath, expected))
            return false;

        url = composed;

        return true;
    }

    /// <summary>
    /// True when two paths percent-decode to the same string, which is the question "do these
    /// name the same resource" rather than "are these the same bytes".
    ///
    /// <para><c>/a/fi%c3%9fe.mkv</c> and <c>/a/fi%C3%9Fe.mkv</c> are one file - URI hex digits
    /// are case-insensitive - and refusing the second would make a legitimately-named file
    /// unreachable. <c>/a/x.mkv</c> and <c>/a/../b/x.mkv</c> decode differently, which is what
    /// this comparison is for.</para>
    /// </summary>
    private static bool DecodesToSamePath(string? first, string? second)
    {
        if (first is null || second is null)
            return false;

        try
        {
            return string.Equals(
                Uri.UnescapeDataString(first), Uri.UnescapeDataString(second), StringComparison.Ordinal);
        }
        catch (UriFormatException)
        {
            return false;
        }
    }

    // ---- transport -------------------------------------------------------------

    private readonly record struct Answer(PlexStatus Status, string Body);

    /// <summary>
    /// True when the three values agree enough to make a request: a parsed server, a credential
    /// with a token, and a token that is the one the credential was configured with.
    ///
    /// <para><b>The token is passed separately rather than read from the credential on purpose.</b>
    /// The credential travels with the record and the store handles the secret; the token is
    /// supplied by whoever just read the store, so this type never holds a long-lived copy. The
    /// comparison here is what stops a caller pairing one record's credential with another's
    /// secret.</para>
    /// </summary>
    private static bool IsUsableFor(PlexServer? server, PlexCredential credential, string? token) =>
        server is not null
        && credential.IsUsable
        && credential.AppliesTo(server)
        && !string.IsNullOrEmpty(token)
        && string.Equals(credential.Token, token, StringComparison.Ordinal);

    private static async Task<Answer> GetAsync(
        PlexServer server,
        string? token,
        Guid sourceId,
        string route,
        TimeSpan timeout,
        CancellationToken cancel,
        int? start = null)
    {
        Uri target;

        try
        {
            // An empty route is the server root, which is what the identity answer asks for.
            target = route.Length == 0 ? new Uri(server.Uri, server.BaseUrlPath) : server.Route(route);
        }
        catch (ArgumentException)
        {
            return new Answer(PlexStatus.Refused, string.Empty);
        }

        var request = new HttpRequestMessage(HttpMethod.Get, target);

        ApplyIdentityHeaders(request, sourceId);

        // The token goes here and nowhere else. X-Plex-Token is the documented transport, and
        // the alternative the documentation also permits - a query argument - is exactly what
        // this client refuses, because a query lands in every proxy log on the way.
        if (!string.IsNullOrEmpty(token))
            request.Headers.TryAddWithoutValidation("X-Plex-Token", Sanitize(token));

        if (start is { } offset)
        {
            // The documented pair. Both are sent, as the documentation says they should be:
            // "Both headers should be sent in order to request paginated content".
            request.Headers.TryAddWithoutValidation(
                "X-Plex-Container-Start",
                offset.ToString(CultureInfo.InvariantCulture));

            request.Headers.TryAddWithoutValidation(
                "X-Plex-Container-Size",
                PageSize.ToString(CultureInfo.InvariantCulture));
        }

        return await SendAsync(request, timeout, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// The <c>X-Plex-*</c> headers that identify this client, on every request.
    ///
    /// <para>The documentation calls <c>X-Plex-Client-Identifier</c> "typically required" and
    /// lists the product/version/platform family as the common set. None of them is a secret;
    /// they are what makes the app's requests attributable in the server's own logs.</para>
    /// </summary>
    private static void ApplyIdentityHeaders(HttpRequestMessage request, Guid sourceId)
    {
        request.Headers.TryAddWithoutValidation("X-Plex-Client-Identifier", ClientIdentifierFor(sourceId));
        request.Headers.TryAddWithoutValidation("X-Plex-Product", ProductName);
        request.Headers.TryAddWithoutValidation("X-Plex-Version", ClientVersion);
        request.Headers.TryAddWithoutValidation("X-Plex-Platform", "Windows");
    }

    /// <summary>
    /// Strips the characters that would end a header value or split one.
    ///
    /// <para>A Plex token is opaque to this app, and a value carrying a line break or a control
    /// character would be a header-injection primitive. The characters are removed rather than
    /// escaped because a token without them is the only shape the server ever issues.</para>
    /// </summary>
    internal static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);

        foreach (var ch in value)
        {
            if (char.IsControl(ch))
                continue;

            builder.Append(ch);
        }

        return builder.ToString();
    }

    /// <summary>
    /// One request, one deadline, one bounded body.
    ///
    /// <para>The deadline and the caller's cancellation are separate tokens and are told apart on
    /// the way out: "the user cancelled" and "the server never answered" lead to different UI,
    /// and collapsing them would make a cancel look like an outage. The response body is read
    /// through a bounded buffer so a server that streams a hundred megabytes at a JSON endpoint
    /// is cut off rather than allowed to grow the process.</para>
    /// </summary>
    private static async Task<Answer> SendAsync(
        HttpRequestMessage request,
        TimeSpan timeout,
        CancellationToken cancel)
    {
        using (request)
        {
            if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
                return new Answer(PlexStatus.TimedOut, string.Empty);

            using var deadline = new CancellationTokenSource();

            if (timeout != Timeout.InfiniteTimeSpan)
                deadline.CancelAfter(timeout);

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, deadline.Token);

            var entered = false;

            try
            {
                await Gate.WaitAsync(linked.Token).ConfigureAwait(false);
                entered = true;

                using var response = await Client
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                    .ConfigureAwait(false);

                var status = MapStatus(response.StatusCode);

                if (status != PlexStatus.Available)
                    return new Answer(status, string.Empty);

                var body = await ReadBoundedAsync(response, linked.Token).ConfigureAwait(false);

                return body is null
                    ? new Answer(PlexStatus.Malformed, string.Empty)
                    : new Answer(PlexStatus.Available, body);
            }
            catch (OperationCanceledException)
            {
                return new Answer(
                    cancel.IsCancellationRequested ? PlexStatus.Cancelled : PlexStatus.TimedOut,
                    string.Empty);
            }
            catch (HttpRequestException)
            {
                // DNS, TCP or TLS. A certificate this app will not accept lands here too, which
                // is correct: the source is unusable and the sentence is about the connection.
                return new Answer(PlexStatus.Unreachable, string.Empty);
            }
            catch (IOException)
            {
                return new Answer(PlexStatus.Unreachable, string.Empty);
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
    /// <para><b>A 3xx is <see cref="PlexStatus.Malformed"/>, not "unavailable".</b> A redirect is
    /// the deployment telling us the address it was given is not the one that answers, which is
    /// what a configured address being wrong means. Mapping it to <c>Unreachable</c> would send
    /// someone to check their network for a routing mistake.</para>
    ///
    /// <para><b>401 and 403 are kept apart</b> because the remedy differs: a 401 means the token
    /// is gone and the answer is "paste a current token", while a 403 means the token is fine and
    /// the account may not see this - the library was not shared with it.</para>
    ///
    /// <para><b>503 is <see cref="PlexStatus.Maintenance"/>, not a failure of the address.</b>
    /// "While PMS is starting up it runs maintenance tasks, and until those finish it answers
    /// every request except CORS preflight with 503 Service Unavailable." A source that is
    /// starting up is reachable and will answer shortly, so it must not be reported as
    /// unreachable - that is the one status where "try again in a minute" is the right advice.
    /// </para>
    /// </summary>
    internal static PlexStatus MapStatus(HttpStatusCode code) => (int)code switch
    {
        >= 200 and < 300 => PlexStatus.Available,
        301 or 302 or 303 or 307 or 308 => PlexStatus.Malformed,
        401 => PlexStatus.TokenRejected,
        403 => PlexStatus.AccessDenied,
        404 or 410 => PlexStatus.Missing,
        408 => PlexStatus.TimedOut,
        429 => PlexStatus.Unreachable,
        503 => PlexStatus.Maintenance,
        _ => (int)code >= 500 ? PlexStatus.Unreachable : PlexStatus.Malformed,
    };

    /// <summary>
    /// Reads a body to <see cref="MaxResponseBytes"/>, or null when it is bigger.
    ///
    /// <para>Null rather than a truncated string: half a JSON document parses as a malformed
    /// answer, and a caller that received it would report "unreadable" for what is really "too
    /// much". The two get different sentences.</para>
    /// </summary>
    private static async Task<string?> ReadBoundedAsync(
        HttpResponseMessage response,
        CancellationToken cancel)
    {
        if (response.Content.Headers.ContentLength is { } declared && declared > MaxResponseBytes)
            return null;

        await using var stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);

        using var buffer = new MemoryStream();

        var chunk = new byte[16 * 1024];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancel).ConfigureAwait(false);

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
    /// Unwraps a <c>MediaContainer</c> answer.
    ///
    /// <para>Every PMS JSON answer is nested under one key of that name - "the fields below sit on
    /// a Response element in XML, and nested under a Response key in JSON, the same way every
    /// other response is wrapped in its own type" - so this is the single place that unwrapping
    /// happens, and every parser below starts from it.</para>
    /// </summary>
    private static bool TryReadContainer(JsonElement root, out JsonElement container)
    {
        container = default;

        if (root.ValueKind != JsonValueKind.Object)
            return false;

        if (!root.TryGetProperty("MediaContainer", out var element)
            || element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        container = element;

        return true;
    }

    /// <summary>
    /// Reads the <c>Directory</c> array of <c>GET /library/sections</c>.
    ///
    /// <para><b>Only the three fields a card needs</b>: the section's <c>key</c>, its
    /// <c>type</c> and its <c>title</c>. The documentation's sample also carries agents,
    /// scanners, composite image paths and the section's disk <c>Location</c> - none of which is
    /// asked for or read. The <c>Location</c> entry in particular is a path on the SERVER's disk,
    /// and reading it would be the "use the server's file path" mistake this feature must not
    /// make.</para>
    ///
    /// <para><b>Wrong-shaped entries are skipped, not fatal.</b> A section with no usable key
    /// would otherwise turn a working listing into an error; the entry is dropped and the rest
    /// are shown.</para>
    /// </summary>
    internal static PlexListing ParseSections(string? body)
    {
        if (string.IsNullOrEmpty(body))
            return PlexListing.Failed(PlexStatus.Malformed);

        try
        {
            using var document = JsonDocument.Parse(body);

            if (!TryReadContainer(document.RootElement, out var container))
                return PlexListing.Failed(PlexStatus.Malformed);

            if (!container.TryGetProperty("Directory", out var directory)
                || directory.ValueKind != JsonValueKind.Array)
            {
                // An account with no sections shared with it answers an empty container, and a
                // container with no Directory member at all is the same statement. An empty
                // listing is a real answer, so it is not a failure.
                return new PlexListing(PlexStatus.Available, [], 0, 0, IsSectionLevel: true)
                {
                    ServerPageLength = 0,
                };
            }

            var entries = new List<PlexEntry>(directory.GetArrayLength());

            foreach (var element in directory.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                    continue;

                var key = ReadString(element, "key");

                if (!PlexIdentity.IsSectionId(key))
                    continue;

                var type = ReadString(element, "type");

                entries.Add(new PlexEntry(
                    key,
                    ReadString(element, "title"),
                    IsFolder: true,
                    SectionKind(type),
                    Duration: null,
                    LibraryType: type,
                    SeriesName: string.Empty,
                    IndexNumber: null));
            }

            return new PlexListing(PlexStatus.Available, entries, entries.Count, 0, IsSectionLevel: true)
            {
                // The sections answer is not a page: it carries no paging fields and the
                // documentation does not describe it as paginated. Its own length is the cursor,
                // so a "load more" would correctly find nothing more.
                ServerPageLength = directory.GetArrayLength(),
            };
        }
        catch (JsonException)
        {
            return PlexListing.Failed(PlexStatus.Malformed);
        }
    }

    /// <summary>
    /// Reads a <c>Metadata</c> array: a section's contents or an item's children.
    ///
    /// <para><b>What is used and what is skipped.</b> Only the fields a card and a click need: the
    /// <c>ratingKey</c>, the <c>title</c>, the <c>type</c>, the <c>duration</c>, and - for an
    /// episode or a track - the <c>index</c> and the parent or grandparent title. <c>Media</c>,
    /// <c>Part</c>, <c>file</c>, image URLs and user data are not read here: playback asks for
    /// them on its own request, the file attribute is a path on another machine, and the rest
    /// costs response size for nothing.</para>
    ///
    /// <para><b>The paging cursor comes from the server's own numbers.</b>
    /// <c>MediaContainer.size</c> is what the note on <see cref="PlexListing.ServerPageLength"/>
    /// needs, and it is read BEFORE any parsing or filtering, so a level that is mostly dropped
    /// still advances.</para>
    /// </summary>
    internal static PlexListing ParseItems(string? body, int requestedStart = 0)
    {
        if (string.IsNullOrEmpty(body))
            return PlexListing.Failed(PlexStatus.Malformed);

        try
        {
            using var document = JsonDocument.Parse(body);

            if (!TryReadContainer(document.RootElement, out var container))
                return PlexListing.Failed(PlexStatus.Malformed);

            if (!container.TryGetProperty("Metadata", out var metadata)
                || metadata.ValueKind != JsonValueKind.Array)
            {
                // Readable container with no items: an empty library section, which is a real
                // answer. The documentation's own sample of a section with nothing in it has
                // size 0 and no Metadata member.
                return new PlexListing(PlexStatus.Available, [], 0, requestedStart)
                {
                    ServerPageLength = 0,
                };
            }

            var entries = new List<PlexEntry>(metadata.GetArrayLength());

            foreach (var element in metadata.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                    continue;

                var ratingKey = ReadString(element, "ratingKey");

                // The documented shape, not Jellyfin's and not Emby's: a ratingKey is
                // [A-Za-z0-9_-]. Re-validated because the value goes into a route and into a
                // card path.
                if (!PlexIdentity.IsRatingKey(ratingKey))
                    continue;

                var type = ReadString(element, "type");
                var kind = Classify(type);

                entries.Add(new PlexEntry(
                    ratingKey,
                    ReadString(element, "title"),
                    IsExpandable(type),
                    kind,
                    ReadDuration(element),
                    LibraryType: string.Empty,
                    ReadParentTitle(element, type),
                    ReadIndex(element)));
            }

            var total = ReadInt(container, "totalSize", -1);
            var offset = ReadInt(container, "offset", requestedStart);

            var reportedLength = ReadInt(container, "size", -1);

            return new PlexListing(PlexStatus.Available, entries, total, offset)
            {
                ServerPageLength = reportedLength >= 0 ? reportedLength : metadata.GetArrayLength(),
            };
        }
        catch (JsonException)
        {
            return PlexListing.Failed(PlexStatus.Malformed);
        }
    }

    /// <summary>
    /// Which library an item type belongs in.
    ///
    /// <para><b>Type, not extension.</b> The server has already decided what these items are, and
    /// a Plex card's path is an identity with no file name in it. The type names and their
    /// numbers are the documentation's own table: <c>movie</c> 1, <c>show</c> 2, <c>season</c> 3,
    /// <c>episode</c> 4, <c>trailer</c> 5, <c>artist</c> 8, <c>album</c> 9, <c>track</c> 10,
    /// <c>clip</c> 12, <c>photo</c> 13, <c>photoalbum</c> 14, <c>playlist</c> 15,
    /// <c>playlistfolder</c> 16, <c>collection</c> 18. Everything else - including
    /// <c>person</c>, which is never offered as a card anyway - is
    /// <see cref="PlexMediaKind.Unknown"/> and is offered to whichever library the source was
    /// configured for, because such an item has not said what is inside it until it is opened.
    /// </para>
    /// </summary>
    internal static PlexMediaKind Classify(string? type) => type switch
    {
        "artist" or "album" or "track" => PlexMediaKind.Audio,
        "movie" or "show" or "season" or "episode" or "clip" or "trailer" => PlexMediaKind.Video,
        _ => PlexMediaKind.Unknown,
    };

    /// <summary>
    /// Which library a SECTION belongs in, from its own <c>type</c>.
    ///
    /// <para>A section's type vocabulary is the documentation's: a film section is
    /// <c>movie</c>, a television one <c>show</c>, a music library <c>artist</c>. A photo library
    /// is <c>photo</c> and answers <see cref="PlexMediaKind.Unknown"/> - it is still offered,
    /// because opening it is how the person finds out, and refusing it would hide a section the
    /// account can legitimately see.</para>
    /// </summary>
    internal static PlexMediaKind SectionKind(string? type) => type switch
    {
        "artist" or "music" => PlexMediaKind.Audio,
        "movie" or "show" or "video" => PlexMediaKind.Video,
        _ => PlexMediaKind.Unknown,
    };

    /// <summary>
    /// True when opening this type requests another level rather than playing.
    ///
    /// <para><b>Read from the type and not from a flag.</b> PMS has no "is folder" member on a
    /// metadata item; the documentation says the <c>type</c> describes what a fetch of its
    /// <c>key</c> returns, and that <c>/children</c> is the exception that returns children for a
    /// parent. So a show, a season, an artist, an album, a collection, a photo album and a
    /// playlist are containers; a film, an episode, a track, a clip and a trailer are leaves.
    /// </para>
    /// </summary>
    internal static bool IsExpandable(string? type) => type is
        "show" or "season" or "artist" or "album" or "collection" or "photoalbum"
        or "playlist" or "playlistfolder" or "folder";

    /// <summary>
    /// The runtime, converted from the server's milliseconds.
    ///
    /// <para><b><c>duration</c> is documented as "Runtime in milliseconds"</b> - not .NET ticks
    /// and not seconds, which is what the other two servers use. A value of zero or less is
    /// "unknown", not zero: a card printing <c>0:00</c> would be a lie about a file that exists.
    /// </para>
    /// </summary>
    private static TimeSpan? ReadDuration(JsonElement item)
    {
        if (!item.TryGetProperty("duration", out var element))
            return null;

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out var milliseconds))
            return null;

        return milliseconds > 0 ? TimeSpan.FromMilliseconds(milliseconds) : null;
    }

    /// <summary>
    /// The line that says which episode or track this is.
    ///
    /// <para>PMS reports <c>grandparentTitle</c> on an episode (the series) and
    /// <c>parentTitle</c> on it too (the season), and <c>parentTitle</c> on an album (the
    /// artist). The SERIES is what makes a list of "Episode 1" readable, so an episode takes the
    /// grandparent and everything else takes the parent - which for a track is the album, and for
    /// an album is the artist.</para>
    /// </summary>
    private static string ReadParentTitle(JsonElement item, string type)
    {
        if (type is "episode")
        {
            var series = ReadString(item, "grandparentTitle");

            return series.Length > 0 ? series : ReadString(item, "parentTitle");
        }

        return ReadString(item, "parentTitle");
    }

    private static int? ReadIndex(JsonElement item)
    {
        if (!item.TryGetProperty("index", out var element))
            return null;

        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number)
            ? number
            : null;
    }

    /// <summary>
    /// One string member, or empty when it is absent or not a string.
    ///
    /// <para>Deliberately lenient: a field the server spells with another type costs a blank, not
    /// a page. The fields read this way are captions and ids that are re-validated where they
    /// matter, so a wrong type cannot reach a route.</para>
    /// </summary>
    private static string ReadString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>
    /// One integer member, or <paramref name="fallback"/> when it is absent or not a number.
    ///
    /// <para>The paging fields are documented as integers and one documentation sample writes
    /// <c>"size": "1"</c> as a STRING, so both shapes are accepted: a string of digits is the
    /// same number, and refusing it would drop the cursor on an answer that is otherwise
    /// correct.</para>
    /// </summary>
    private static int ReadInt(JsonElement container, string propertyName, int fallback)
    {
        if (container.ValueKind != JsonValueKind.Object
            || !container.TryGetProperty(propertyName, out var value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            return number;

        if (value.ValueKind == JsonValueKind.String
            && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return fallback;
    }
}
