using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>Why a Jellyfin request ended the way it did.</summary>
/// <remarks>
/// <para><b>Not HTTP statuses with new names.</b> The manager's row, the browse banner
/// and the playback info bar all need to say something a person can act on, and the
/// distinction that matters is not 401-versus-403 but "your sign-in is no longer valid"
/// versus "this account may not see that" versus "the server is not answering". A
/// <c>TokenRejected</c> is the one state that has an action attached to it: sign in
/// again.</para>
/// </remarks>
internal enum JellyfinStatus
{
    /// <summary>The server answered and the request succeeded.</summary>
    Available,

    /// <summary>
    /// The token was refused (401). Either it expired, or another sign-in with the same
    /// device id replaced it - measured: a second sign-in on one device id invalidates
    /// the first token.
    /// </summary>
    TokenRejected,

    /// <summary>The account signed in but may not see this (403).</summary>
    AccessDenied,

    /// <summary>The server answered and the item or library is not there (404/410).</summary>
    Missing,

    /// <summary>DNS, TCP or TLS failed, or the address is not a Jellyfin server.</summary>
    Unreachable,

    /// <summary>Nothing answered within the deadline, or the body took too long.</summary>
    TimedOut,

    /// <summary>The server answered, but not with something this client can read.</summary>
    Malformed,

    /// <summary>The request was refused before it was sent: the address is outside the configured server.</summary>
    Refused,

    /// <summary>The request was cancelled by the caller.</summary>
    Cancelled,
}

/// <summary>One entry of a Jellyfin listing, reduced to what a card and a click need.</summary>
/// <param name="ItemId">The server's item id: 32 hex characters.</param>
/// <param name="Name">The item's display name, as the server spells it.</param>
/// <param name="IsFolder">True when opening it requests another level.</param>
/// <param name="Kind">Which library this item belongs in.</param>
/// <param name="Duration">The server's runtime, when it reported one.</param>
/// <param name="CollectionType">
/// For a library view, what kind of library it is (<c>movies</c>, <c>music</c>,
/// <c>tvshows</c>, …); null for anything that is not a view.
/// </param>
/// <param name="SeriesName">For an episode, the series it belongs to; empty otherwise.</param>
/// <param name="IndexNumber">For an episode, its number within the season; null otherwise.</param>
internal sealed record JellyfinEntry(
    string ItemId,
    string Name,
    bool IsFolder,
    JellyfinMediaKind Kind,
    TimeSpan? Duration,
    string CollectionType,
    string SeriesName,
    int? IndexNumber)
{
    /// <summary>True when the server reported a runtime a card can print.</summary>
    internal bool HasDuration => Duration is { Ticks: > 0 };
}

/// <summary>Which half of the unified library an item belongs in.</summary>
internal enum JellyfinMediaKind
{
    /// <summary>Not decided: a folder, or a type this client does not classify.</summary>
    Unknown,

    /// <summary>Audio: an Audio item, or an album/artist shelf that leads to one.</summary>
    Audio,

    /// <summary>Video: a Movie, Episode, Video or a series/season shelf that leads to one.</summary>
    Video,
}

/// <summary>
/// One Jellyfin listing: a status, the entries when it worked, and the paging facts.
/// </summary>
/// <param name="Status">How the request ended.</param>
/// <param name="Entries">The level's children, in the order the server returned them.</param>
/// <param name="TotalRecordCount">
/// How many children the server says there are in total, or -1 when it declined to say.
/// The distinction matters: -1 means "this answer is the whole level as far as I know",
/// while a number means a page of that many, which is what "load more" is built on.
/// </param>
/// <param name="StartIndex">The offset this page began at.</param>
/// <param name="IsViewLevel">
/// True when the entries are library views rather than items, which is what the
/// top-level browse shows.
/// </param>
internal sealed record JellyfinListing(
    JellyfinStatus Status,
    System.Collections.Generic.IReadOnlyList<JellyfinEntry> Entries,
    int TotalRecordCount,
    int StartIndex,
    bool IsViewLevel = false)
{
    internal static JellyfinListing Failed(JellyfinStatus status) =>
        new(status, [], 0, 0);

    /// <summary>True when this answer is a window onto a longer list.</summary>
    internal bool HasMore =>
        TotalRecordCount >= 0 && StartIndex + Entries.Count < TotalRecordCount;
}

/// <summary>
/// A stream the player may be given, once the server has said what it will serve.
/// </summary>
/// <param name="Uri">The absolute URL under the source's server.</param>
/// <param name="Container">The container the server will serve, for logging and for a message.</param>
/// <param name="NeedsCredential">
/// True when the request needs the session token. Measured: Jellyfin's <c>/Videos</c>
/// and <c>/Audio</c> stream routes answer a file to a caller with no credential at all,
/// so a direct URL works - but the same routes also accept a token, and this app sends
/// one whenever it relays. The flag records what was measured rather than what would be
/// convenient to assume.
/// </param>
/// <param name="IsTranscoded">
/// True when the URL is a transcode rather than the original bytes. This client never
/// builds one: it asks for a static stream so that seeking costs a range request, and a
/// server that answers with a transcode is reported rather than handed over.
/// </param>
/// <param name="PlaySessionId">The play session the server opened for this stream, or empty.</param>
/// <param name="MediaSourceId">The media source the stream refers to, or empty.</param>
internal sealed record JellyfinPlayback(
    JellyfinStatus Status,
    Uri? Uri,
    string Container,
    bool NeedsCredential,
    bool IsTranscoded,
    string PlaySessionId,
    string MediaSourceId)
{
    internal static JellyfinPlayback Failed(JellyfinStatus status) =>
        new(status, null, string.Empty, false, false, string.Empty, string.Empty);

    /// <summary>True when there is something to hand the player.</summary>
    internal bool IsUsable => Status == JellyfinStatus.Available && Uri is not null;
}
