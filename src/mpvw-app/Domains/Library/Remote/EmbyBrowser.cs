using System;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// One level of one Emby source, as the library shows it.
///
/// <para><b>Why browsing is a level at a time.</b> The same reasoning the WebDAV and Jellyfin
/// rounds recorded, and the task's own requirement: a recursive walk of a media library is an
/// unbounded number of items fetched from a host this app does not own, spread over an
/// unpredictable amount of time, and a listing that arrives in pieces has no moment at which it
/// is "the library". A level is one bounded request with a page size, and the person decides
/// where to spend the next one.</para>
///
/// <para><b>Bounded by construction.</b> The page size is a constant, the number of levels is
/// capped, and every request is refused before it is sent unless it names the configured server
/// AND the account the record is bound to. The one thing this type cannot bound is how long the
/// server takes; that is the caller's deadline.</para>
/// </summary>
internal static class EmbyBrowser
{
    /// <summary>
    /// Lists the libraries one account may see, as the top of a browse.
    ///
    /// <para>The user id comes from the source record, not from the token: Emby's routes name
    /// the user in the path (<c>/Users/{UserId}/Views</c>), so a request is always explicit
    /// about whose libraries it asks for. A token that has since been replaced for another
    /// account therefore cannot silently show the other account's libraries - the request names
    /// its user, and <see cref="EmbyClient.ListViewsAsync"/> additionally refuses a credential
    /// whose own user id does not match.</para>
    /// </summary>
    internal static async Task<EmbyListing> ListViewsAsync(
        RemoteMediaSource source,
        EmbyCredential credential,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var server = source.EmbyServer;

        if (server is null || !credential.AppliesTo(server) || !source.HasEmbyUser)
            return EmbyListing.Failed(EmbyStatus.Refused);

        return await EmbyClient.ListViewsAsync(
            server, credential, source.EmbyUserId, timeout, token).ConfigureAwait(false);
    }

    /// <summary>
    /// Lists one level under <paramref name="parentId"/>, or the views when it is empty.
    ///
    /// <para><b>The parent is checked, not trusted.</b> It arrives from a card's path, and a
    /// card's path can also arrive from a queue, a history row or a hand-edited file. A
    /// malformed id is refused before a request is made, which is what keeps a bad string from
    /// composing a route under the server that names something else.</para>
    /// </summary>
    internal static async Task<EmbyListing> ListLevelAsync(
        RemoteMediaSource source,
        EmbyCredential credential,
        string parentId,
        int startIndex,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var server = source.EmbyServer;

        if (server is null || !credential.AppliesTo(server) || !source.HasEmbyUser)
            return EmbyListing.Failed(EmbyStatus.Refused);

        if (string.IsNullOrEmpty(parentId))
            return await ListViewsAsync(source, credential, timeout, token).ConfigureAwait(false);

        // The ITEM shape, which on Emby is a decimal id or a GUID: the trail and the card paths
        // both carry it, and both refuse anything else before a request is made.
        if (!EmbyIdentity.IsItemId(parentId))
            return EmbyListing.Failed(EmbyStatus.Refused);

        return await EmbyClient.ListChildrenAsync(
            server, credential, source.EmbyUserId, parentId, startIndex, timeout, token)
            .ConfigureAwait(false);
    }
}

/// <summary>
/// The Emby browse trail: a level, how the person got there, and how far into it the grid has
/// read.
///
/// <para><b>Why a named type rather than a bare <see cref="RemoteItemTrail"/>.</b> The rules are
/// the trail's and are stated there once - Emby and Jellyfin model browsing identically, down to
/// the depth cap and the cycle guard. What differs is the SHAPE of an id: Emby issues opaque
/// strings, and a real installation answers decimal ids, so <see cref="IsLevelId"/> is overridden
/// here. Hard-coding the shared rule to Jellyfin's 32 hex refused every Emby level and turned a
/// server that answered correctly into a grid of nothing.</para>
///
/// <para><b>The paging cursor lives here too.</b> "Load more" needs the offset of the next page,
/// and that offset is a fact about the LEVEL, not about how many cards happen to be on screen:
/// the parser skips entries the routes cannot take, and the page filters by kind, so the number
/// of visible cards is smaller than what the server has already returned. Advancing by the card
/// count re-requests items already read - the same page forever when a level is mostly filtered
/// out. <see cref="NextStartIndex"/> is the server-issued page arithmetic, and it is reset by
/// every level change for the same reason the item stack is.</para>
/// </summary>
internal sealed class EmbyTrail : RemoteItemTrail
{
    /// <summary>
    /// True when the id is one an Emby route can take: a decimal id or a GUID.
    /// </summary>
    protected override bool IsLevelId(string? itemId) => EmbyIdentity.IsItemId(itemId);

    /// <summary>
    /// The start index of the next page of THIS level, or 0 when nothing has been read yet.
    ///
    /// <para>Zero at the views, because the views are one answer with no paging.</para>
    /// </summary>
    internal int NextStartIndex { get; private set; }

    /// <summary>
    /// True once a page has been read for this level, so "load more" cannot be pressed before
    /// the first page exists.
    /// </summary>
    internal bool HasReadPage { get; private set; }

    /// <summary>
    /// Records how far the server said this level has been read: the offset it was asked for
    /// plus the NUMBER OF ITEMS IT RETURNED, not the number that survived parsing or filtering.
    ///
    /// <para>Takes the raw count on purpose. Both callers pass the server's own page length, so
    /// the offset can never fall behind what was actually consumed.</para>
    /// </summary>
    internal void RecordPage(int startIndex, int returnedCount)
    {
        NextStartIndex = startIndex + Math.Max(0, returnedCount);
        HasReadPage = true;
    }

    /// <summary>
    /// Forgets the paging cursor: a new level, a rescan, or a source that was repointed.
    ///
    /// <para>Separate from <see cref="RemoteItemTrail.Reset"/> so a caller that only re-reads
    /// the level showing can start it from offset zero - which is what "open this again" means -
    /// without also forgetting how deep the browse is.</para>
    /// </summary>
    internal void ResetPages()
    {
        NextStartIndex = 0;
        HasReadPage = false;
    }

    /// <summary>Descends into one item and starts its paging from the beginning.</summary>
    internal new bool TryEnter(string? itemId)
    {
        if (!base.TryEnter(itemId))
            return false;

        ResetPages();

        return true;
    }

    /// <summary>Goes up one level and starts the level above from the beginning.</summary>
    internal new bool TryLeave()
    {
        if (!base.TryLeave())
            return false;

        ResetPages();

        return true;
    }

    /// <summary>Forgets the whole trail, including the paging cursor.</summary>
    internal new void Reset()
    {
        base.Reset();

        ResetPages();
    }
}
