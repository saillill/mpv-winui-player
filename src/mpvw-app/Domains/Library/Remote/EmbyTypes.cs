using System;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>Why an Emby request ended the way it did.</summary>
/// <remarks>
/// <para><b>A separate enum, not <see cref="JellyfinStatus"/>.</b> The two servers answer
/// with the same status codes, but the two clients are separate types with separate
/// transports, and sharing one enum would make the status of one protocol assignable to the
/// other's path - the kind of join that compiles and is wrong. The vocabularies are
/// deliberately parallel so a reader of either file recognises the other.</para>
/// </remarks>
internal enum EmbyStatus
{
    /// <summary>The server answered and the request succeeded.</summary>
    Available,

    /// <summary>
    /// The token was refused (401). Either it was revoked, or the server no longer knows it.
    /// This is the one status with an action attached: sign in again.
    /// </summary>
    TokenRejected,

    /// <summary>The account signed in but may not see this (403).</summary>
    AccessDenied,

    /// <summary>The server answered and the item or library is not there (404/410).</summary>
    Missing,

    /// <summary>DNS, TCP or TLS failed, or the address is not an Emby server.</summary>
    Unreachable,

    /// <summary>Nothing answered within the deadline.</summary>
    TimedOut,

    /// <summary>The server answered, but not with something this client can read.</summary>
    Malformed,

    /// <summary>
    /// The server answered correctly and said it will not send these original bytes: no media
    /// source, an error code, a removed/remote source, or a stream that would have to be
    /// transcoded.
    ///
    /// <para><b>Kept apart from <see cref="Malformed"/> on purpose.</b> The two send a person to
    /// different places: a malformed answer means "this is not an Emby server, or it answered
    /// something new"; this one means "the server is fine and this file would have to be
    /// transcoded", which is a sentence about the FILE. Collapsing them printed "the server
    /// answered with a list this app could not read" for a perfectly readable answer, and it
    /// made "the server cannot send this" indistinguishable from "the client is broken".</para>
    /// </summary>
    Unsupported,

    /// <summary>
    /// The request was refused before it was sent: the value it would have carried is
    /// outside this source's server, or is not the shape the route takes.
    /// </summary>
    Refused,

    /// <summary>The request was cancelled by the caller.</summary>
    Cancelled,
}

/// <summary>One entry of an Emby listing, reduced to what a card and a click need.</summary>
/// <param name="ItemId">The server's item id: 32 hex characters.</param>
/// <param name="Name">The item's display name, as the server spells it.</param>
/// <param name="IsFolder">True when opening it requests another level.</param>
/// <param name="Kind">Which library this item belongs in.</param>
/// <param name="Duration">The server's runtime, when it reported one.</param>
/// <param name="CollectionType">
/// For a library view, what kind of library it is (<c>movies</c>, <c>music</c>,
/// <c>tvshows</c>, …); empty for anything that is not a view.
/// </param>
/// <param name="SeriesName">For an episode, the series it belongs to; empty otherwise.</param>
/// <param name="IndexNumber">For an episode, its number within the season; null otherwise.</param>
internal sealed record EmbyEntry(
    string ItemId,
    string Name,
    bool IsFolder,
    EmbyMediaKind Kind,
    TimeSpan? Duration,
    string CollectionType,
    string SeriesName,
    int? IndexNumber)
{
    /// <summary>True when the server reported a runtime a card can print.</summary>
    internal bool HasDuration => Duration is { Ticks: > 0 };
}

/// <summary>Which half of the unified library an Emby item belongs in.</summary>
internal enum EmbyMediaKind
{
    /// <summary>Not decided: a folder, or a type this client does not classify.</summary>
    Unknown,

    /// <summary>Audio: a track, or an album/artist shelf that leads to one.</summary>
    Audio,

    /// <summary>Video: a film, an episode, a video or a series/season shelf.</summary>
    Video,
}

/// <summary>
/// What one <c>PlaybackInfo</c> answer amounts to for THIS client: which media source may be
/// served as the original bytes, or why none may.
///
/// <para><b>Why the decision is separated from the request.</b> Every rule below is a statement
/// about a server's answer - a missing source list, an error code, a remote or infinite stream, a
/// source that declares no original-bytes capability - and every one of them must be reachable by
/// a test without a socket. The client asks, this type decides.</para>
/// </summary>
/// <param name="IsUsable">True when there is a source this client may stream unmodified.</param>
/// <param name="Status">The status to report when it is not usable.</param>
/// <param name="MediaSourceId">The chosen source's id, or empty when the server did not name one.</param>
/// <param name="Container">The chosen source's container, or empty.</param>
/// <param name="PlaySessionId">The server's play session id, or empty.</param>
internal readonly record struct EmbyPlaybackSource(
    bool IsUsable,
    EmbyStatus Status,
    string MediaSourceId,
    string Container,
    string PlaySessionId)
{
    internal static EmbyPlaybackSource Refused(EmbyStatus status) =>
        new(false, status, string.Empty, string.Empty, string.Empty);
}

/// <summary>One Emby listing: a status, the entries, and the paging facts.</summary>
/// <param name="Status">How the request ended.</param>
/// <param name="Entries">The level's children, in the order the server returned them.</param>
/// <param name="TotalRecordCount">
/// How many children the server says there are in total, or -1 when it declined to say.
/// -1 means "this answer is the whole level as far as I know"; a number means a page of
/// that many, which is what "load more" is built on.
/// </param>
/// <param name="StartIndex">The offset this page began at.</param>
/// <param name="IsViewLevel">True when the entries are library views rather than items.</param>
internal sealed record EmbyListing(
    EmbyStatus Status,
    System.Collections.Generic.IReadOnlyList<EmbyEntry> Entries,
    int TotalRecordCount,
    int StartIndex,
    bool IsViewLevel = false)
{
    internal static EmbyListing Failed(EmbyStatus status) => new(status, [], 0, 0);

    /// <summary>True when this answer is a window onto a longer list.</summary>
    internal bool HasMore => TotalRecordCount >= 0 && StartIndex + Entries.Count < TotalRecordCount;

    /// <summary>
    /// How many items the server returned in this page, regardless of how many survived parsing.
    ///
    /// <para><b>This is the paging cursor, not <see cref="Entries"/>.</b> The parser drops items
    /// the routes cannot take (no id, a wrong-shaped id, a non-object), and the page drops whole
    /// <c>EmbyMediaKind</c>s the source is not configured for. Advancing by the number of cards on
    /// screen therefore re-requests items already read, and a level that is mostly filtered out
    /// re-requests the same page forever. <see cref="ServerPageLength"/> is what the server said it
    /// sent, and it is what a caller adds to its offset. -1 means "not recorded", which can only
    /// happen for a listing this client did not receive from a server.</para>
    /// </summary>
    internal int ServerPageLength { get; init; } = -1;
}

/// <summary>
/// A stream the player may be given, once the server has said what it will serve.
/// </summary>
/// <param name="Uri">
/// The absolute URL of the ORIGINAL bytes, under the source's server: a
/// <c>?static=true</c> request, which the Emby documentation calls Direct Stream.
/// </param>
/// <param name="Container">The container the server will serve, for logging and for a message.</param>
/// <param name="NeedsCredential">
/// True when the request carries the session token. <c>static=true</c> asks for the file
/// itself, and Emby documents the token as the way a client is authenticated, so the app
/// always treats the stream as needing it - a URL that happened to answer anonymously is
/// not something this client is willing to depend on.
/// </param>
/// <param name="IsTranscoded">
/// True when the URL is a transcode rather than the original bytes. This client never
/// builds one, and a server that answers a static request with something else is reported
/// rather than played.
/// </param>
/// <param name="PlaySessionId">The play session the server reported, or empty.</param>
/// <param name="MediaSourceId">The media source the stream refers to, or empty.</param>
internal sealed record EmbyPlayback(
    EmbyStatus Status,
    Uri? Uri,
    string Container,
    bool NeedsCredential,
    bool IsTranscoded,
    string PlaySessionId,
    string MediaSourceId)
{
    internal static EmbyPlayback Failed(EmbyStatus status) =>
        new(status, null, string.Empty, false, false, string.Empty, string.Empty);

    /// <summary>True when there is something to hand the player.</summary>
    internal bool IsUsable => Status == EmbyStatus.Available && Uri is not null;
}
