using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>Why a Plex request ended the way it did.</summary>
/// <remarks>
/// <para><b>A separate enum, not <see cref="EmbyStatus"/> or <see cref="JellyfinStatus"/>.</b>
/// The three servers answer with overlapping status codes, but each client is a separate type
/// with a separate transport, and sharing one enum would make the status of one protocol
/// assignable to another's path - the kind of join that compiles and is wrong. The vocabularies
/// are deliberately parallel so a reader of any file recognises the others.</para>
///
/// <para><b>Plex's own member is <see cref="Unsupported"/>.</b> PMS has one thing to say that the
/// other two do not in this shape: a library section with no part this client can stream (a
/// photo library, a placeholder, a section that only holds optimised versions). That is a
/// statement about the FILE and not about the server, so it gets its own value rather than
/// being folded into <see cref="Malformed"/>.</para>
/// </remarks>
internal enum PlexStatus
{
    /// <summary>The server answered and the request succeeded.</summary>
    Available,

    /// <summary>
    /// The token was refused (401). Either it was revoked in the account's settings, or the
    /// server has never known it.
    ///
    /// <para><b>This is the one status with an action attached:</b> paste a current token. A
    /// Plex token minted from a browser session is invalidated whenever the account's password
    /// changes with "sign out connected devices", which the support article recommends as the
    /// way to rotate one - so "it worked yesterday" is an expected state, not a mystery.</para>
    /// </summary>
    TokenRejected,

    /// <summary>The token is valid and this account may not see this (403).</summary>
    AccessDenied,

    /// <summary>The server answered and the section or item is not there (404/410).</summary>
    Missing,

    /// <summary>
    /// The server is reachable and busy with a maintenance task (503).
    ///
    /// <para><b>Its own value, because its remedy is its own.</b> PMS documents that while it runs
    /// its startup tasks it "answers every request … with 503 Service Unavailable and a
    /// Retry-After header", and that this can happen on ANY request. That is neither "the address
    /// is wrong" nor "the token is wrong" nor "this account may not see it": nothing is wrong and
    /// the answer arrives in a minute. Folding it into <see cref="Unreachable"/> would send a
    /// person to check their network, and into <see cref="Malformed"/> would send them to check
    /// what is listening on the port.</para>
    /// </summary>
    Maintenance,

    /// <summary>DNS, TCP or TLS failed, or the address does not answer as a PMS.</summary>
    Unreachable,

    /// <summary>Nothing answered within the deadline.</summary>
    TimedOut,

    /// <summary>The server answered, but not with something this client can read.</summary>
    Malformed,

    /// <summary>
    /// The server answered correctly and said there is nothing here it will send unmodified: no
    /// <c>Media</c>, no <c>Part</c>, a part whose key is not a library-part path, or a section
    /// whose items carry no playable part at all.
    ///
    /// <para><b>Kept apart from <see cref="Malformed"/> on purpose.</b> The two send a person to
    /// different places: a malformed answer means "this is not a Plex server, or it answered
    /// something new"; this one means "the server is fine and this item has no file it will send
    /// as-is", which is a sentence about the ITEM.</para>
    /// </summary>
    Unsupported,

    /// <summary>
    /// The request was refused before it was sent: the value it would have carried is outside
    /// this source's server, or is not the shape the route takes.
    /// </summary>
    Refused,

    /// <summary>The request was cancelled by the caller.</summary>
    Cancelled,
}

/// <summary>Which half of the unified library a Plex item belongs in.</summary>
internal enum PlexMediaKind
{
    /// <summary>Not decided: a folder, or a type this client does not classify.</summary>
    Unknown,

    /// <summary>Audio: a track, or an artist/album shelf that leads to one.</summary>
    Audio,

    /// <summary>Video: a film, an episode, a video or a show/season shelf.</summary>
    Video,
}

/// <summary>
/// One entry of a Plex listing, reduced to what a card and a click need.
/// </summary>
/// <param name="Id">
/// The server's identifier for this level: a section id on a section listing, a
/// <c>ratingKey</c> on a metadata listing.
/// </param>
/// <param name="Name">The item's display name, as the server spells it.</param>
/// <param name="IsFolder">True when opening it requests another level.</param>
/// <param name="Kind">Which library this item belongs in.</param>
/// <param name="Duration">The server's runtime, when it reported one.</param>
/// <param name="LibraryType">
/// For a section, the <c>type</c> the server reported (<c>movie</c>, <c>show</c>,
/// <c>artist</c>, …); empty for an item.
/// </param>
/// <param name="SeriesName">For an episode, the grandparent's title; empty otherwise.</param>
/// <param name="IndexNumber">For an episode or a track, its number; null otherwise.</param>
internal sealed record PlexEntry(
    string Id,
    string Name,
    bool IsFolder,
    PlexMediaKind Kind,
    TimeSpan? Duration,
    string LibraryType,
    string SeriesName,
    int? IndexNumber)
{
    /// <summary>True when the server reported a runtime a card can print.</summary>
    internal bool HasDuration => Duration is { Ticks: > 0 };
}

/// <summary>
/// What one metadata answer amounts to for THIS client: which part may be streamed as the
/// original bytes, or why none may.
///
/// <para><b>Why the decision is separated from the request.</b> Every rule below is a statement
/// about a server's answer - a missing <c>Media</c> array, a missing <c>Part</c>, a part key
/// that is not a library-part path - and every one of them must be reachable by a test without
/// a socket. The client asks, this type decides.</para>
/// </summary>
/// <param name="IsUsable">True when there is a part this client may stream unmodified.</param>
/// <param name="Status">The status to report when it is not usable.</param>
/// <param name="PartKey">
/// The chosen part's own key, verbatim from the answer (<c>/library/parts/{id}/{file}</c>).
/// </param>
/// <param name="Container">The chosen part's container, or empty.</param>
internal readonly record struct PlexPlaybackSource(
    bool IsUsable,
    PlexStatus Status,
    string PartKey,
    string Container)
{
    internal static PlexPlaybackSource Refused(PlexStatus status) =>
        new(false, status, string.Empty, string.Empty);
}

/// <summary>One Plex listing: a status, the entries, and the paging facts.</summary>
/// <param name="Status">How the request ended.</param>
/// <param name="Entries">The level's children, in the order the server returned them.</param>
/// <param name="TotalSize">
/// <c>MediaContainer.totalSize</c>, which is the number of elements in the whole collection, or
/// -1 when the answer did not carry it. -1 means "this answer is the whole level as far as I
/// know"; a number means a window of that many, which is what "load more" is built on.
/// </param>
/// <param name="Offset">
/// <c>MediaContainer.offset</c>, the start index of the first returned element, or -1 when the
/// answer did not carry it.
///
/// <para><b>Read rather than assumed.</b> The documentation says a paginated answer "will
/// include" the offset, and that an answer may come back with a different number of items than
/// was requested - so the server's own offset is the only honest statement about where the page
/// began. A page that answers an offset the request did not ask for is a rewind or a jump, and
/// the paging cursor is advanced by what the server said rather than by what was requested.
/// </para>
/// </param>
/// <param name="IsSectionLevel">True when the entries are library sections rather than items.</param>
internal sealed record PlexListing(
    PlexStatus Status,
    System.Collections.Generic.IReadOnlyList<PlexEntry> Entries,
    int TotalSize,
    int Offset,
    bool IsSectionLevel = false)
{
    internal static PlexListing Failed(PlexStatus status) => new(status, [], 0, -1);

    /// <summary>
    /// How many elements the server said it put in this page (<c>MediaContainer.size</c>), or
    /// the parsed count when it declined to say.
    ///
    /// <para><b>This is the paging cursor, not <see cref="Entries"/>.</b> The parser drops
    /// elements the routes cannot take (no id, a wrong-shaped id, a non-object), and the page
    /// drops whole <see cref="PlexMediaKind"/>s the source is not configured for. Advancing by
    /// the number of cards on screen therefore re-requests items already read, and a level that
    /// is mostly filtered out re-requests the same page forever. -1 means "not recorded", which
    /// can only happen for a listing this client did not receive from a server.</para>
    /// </summary>
    internal int ServerPageLength { get; init; } = -1;

    /// <summary>
    /// The offset the next page begins at: this page's offset plus what the server said it
    /// sent.
    ///
    /// <para>Derived from the ANSWER, not from the request, for the reason
    /// <see cref="Offset"/> records.</para>
    /// </summary>
    internal int NextOffset
    {
        get
        {
            var start = Offset >= 0 ? Offset : 0;
            var length = ServerPageLength >= 0 ? ServerPageLength : Entries.Count;

            return start + length;
        }
    }

    /// <summary>
    /// True when this answer is a window onto a longer list.
    ///
    /// <para><b>The server's total is necessary and not sufficient.</b> A total that is present
    /// is arithmetic; a total the server overstated would otherwise produce a "load more" that
    /// never ends. <see cref="HasMore"/> is therefore only the arithmetic half - the caller that
    /// merges pages drops the action card when a page brought nothing new.</para>
    /// </summary>
    internal bool HasMore => TotalSize > 0 && NextOffset < TotalSize;
}

/// <summary>
/// A stream the player may be given, once the server has said what it will serve.
/// </summary>
/// <param name="Status">How the resolve ended.</param>
/// <param name="Uri">
/// The absolute URL of the ORIGINAL bytes, under the source's server: a
/// <c>/library/parts/{id}/{file}</c> path resolved against the configured Base URL.
///
/// <para><b>This is the part key and nothing else.</b> PMS also serves transcoded and optimised
/// versions under <c>/video/:/transcode/…</c> and <c>/library/parts/…?…</c> query forms, and
/// this client builds neither: a transcode is not the file the person owns, is not seekable the
/// same way, and would be a feature this app does not have.</para>
/// </param>
/// <param name="Container">The container the server named, for logging and for a message.</param>
/// <param name="NeedsCredential">
/// True when the request carries <c>X-Plex-Token</c>. PMS requires a token for every library
/// read, so the app always treats the stream as needing one - a URL that happened to answer
/// anonymously is not something this client is willing to depend on.
/// </param>
internal sealed record PlexPlayback(
    PlexStatus Status,
    Uri? Uri,
    string Container,
    bool NeedsCredential)
{
    internal static PlexPlayback Failed(PlexStatus status) =>
        new(status, null, string.Empty, false);

    /// <summary>True when there is something to hand the player.</summary>
    internal bool IsUsable => Status == PlexStatus.Available && Uri is not null;
}

/// <summary>
/// What one <c>GET /</c> answer says about the server this source is pointed at.
///
/// <para><b>Why it is named for the SERVER and not just "identity".</b>
/// <see cref="PlexIdentity"/> is the static type that builds and parses a card's path; this is the
/// answer to "which PMS is that". Two different questions, two different names - and the compiler
/// cannot tell them apart when they collide.</para>
/// </summary>
/// <param name="Status">How the identity request ended.</param>
/// <param name="MachineIdentifier">
/// The server's own id, or empty when the answer did not carry one.
///
/// <para><b>Why it is worth a field.</b> Two Plex deployments can answer on one address over
/// time - a container rebuilt behind one hostname is the ordinary case - and the server's own id
/// is what tells them apart. It is not part of the credential and it is not a secret: PMS
/// documents the identifier as a plain attribute of its identity answer, and it appears in every
/// <c>server://</c> URI the product writes.</para>
/// </param>
/// <param name="Version">The server's version string, for the evidence and the manager row.</param>
internal readonly record struct PlexServerIdentity(
    PlexStatus Status,
    string MachineIdentifier,
    string Version)
{
    internal static PlexServerIdentity Failed(PlexStatus status) =>
        new(status, string.Empty, string.Empty);

    internal bool IsUsable => Status == PlexStatus.Available && MachineIdentifier.Length > 0;
}
