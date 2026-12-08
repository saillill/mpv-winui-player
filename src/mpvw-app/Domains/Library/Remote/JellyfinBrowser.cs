using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// One level of one Jellyfin source, as the library shows it.
///
/// <para><b>Why browsing is a level at a time.</b> The same reasoning the WebDAV round
/// recorded, and the task's own requirement: a recursive walk of a media library is an
/// unbounded number of items fetched from a host this app does not own, spread over an
/// unpredictable amount of time, and a listing that arrives in pieces has no moment at
/// which it is "the library". A level is one bounded request with a page size, and the
/// person decides where to spend the next one. It is also what makes a Jellyfin source
/// usable on a 3 MB/s link, which a recursive walk is not.</para>
///
/// <para><b>What a level can be.</b> Three shapes, and the client tells them apart by
/// what the server answered rather than by remembering what it asked for:</para>
/// <list type="bullet">
/// <item>the source's library views (<c>/UserViews</c>) - one card per library this
/// account may see;</item>
/// <item>a folder's children (a view, a season, a series, a plain folder) - one page of
/// them;</item>
/// <item>a collection whose items are not browsable folders (an album's tracks, a
/// season's episodes) - still just children, because Jellyfin models them the same
/// way.</item>
/// </list>
///
/// <para><b>Bounded by construction.</b> The page size is a constant, the number of
/// levels is capped, and every request is refused before it is sent unless it names the
/// configured server and a well-formed item id. The one thing this type cannot bound is
/// how long the server takes; that is the caller's deadline.</para>
/// </summary>
internal static class JellyfinBrowser
{
    /// <summary>
    /// Lists the libraries one account may see, as the top of a browse.
    ///
    /// <para>The user id comes from the source record, not from the token: a token does
    /// not say which user it belongs to until it is spent on a request, and the record
    /// already carries the id that <c>/Users/Me</c> answered at sign-in. A token that has
    /// since been replaced for another account therefore cannot silently show the other
    /// account's libraries - the request names its user.</para>
    /// </summary>
    internal static async Task<JellyfinListing> ListViewsAsync(
        RemoteMediaSource source,
        JellyfinCredential credential,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var server = source.JellyfinServer;

        if (server is null || !credential.AppliesTo(server) || !source.HasJellyfinUser)
            return JellyfinListing.Failed(JellyfinStatus.Refused);

        return await JellyfinClient.ListViewsAsync(
            server, credential, source.JellyfinUserId, timeout, token).ConfigureAwait(false);
    }

    /// <summary>
    /// Lists one level under <paramref name="parentId"/>, or the views when it is empty.
    ///
    /// <para><b>The parent is checked, not trusted.</b> It arrives from a card's path, and
    /// a card's path can also arrive from a queue, a history row or a hand-edited file.
    /// A malformed id is refused before a request is made, which is what keeps a bad
    /// string from composing a route under the server that names something else.</para>
    /// </summary>
    internal static async Task<JellyfinListing> ListLevelAsync(
        RemoteMediaSource source,
        JellyfinCredential credential,
        string parentId,
        int startIndex,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var server = source.JellyfinServer;

        if (server is null || !credential.AppliesTo(server) || !source.HasJellyfinUser)
            return JellyfinListing.Failed(JellyfinStatus.Refused);

        if (string.IsNullOrEmpty(parentId))
            return await ListViewsAsync(source, credential, timeout, token).ConfigureAwait(false);

        if (!JellyfinIdentity.IsServerId(parentId))
            return JellyfinListing.Failed(JellyfinStatus.Refused);

        return await JellyfinClient.ListChildrenAsync(
            server, credential, source.JellyfinUserId, parentId, startIndex, timeout, token)
            .ConfigureAwait(false);
    }
}

/// <summary>
/// The per-source browse trail: which item a source is showing, and how it got there.
///
/// <para><b>Why a stack of item ids and not of URLs.</b> A Jellyfin level is identified by
/// an item id, and the "up" card has to name the level above it. Storing URLs would mean
/// re-deriving the ids from the strings, which is exactly the "treat a URL as a path"
/// mistake this feature exists to avoid. The stack holds the ids the server issued.</para>
///
/// <para><b>Not persisted.</b> "Which folder was I in" is a fact about a window, not about
/// the library. A restart begins at the source's library views, which is also what the
/// WebDAV trail does and what the rescan button assumes.</para>
///
/// <para><b>The rules live in <see cref="RemoteItemTrail"/>.</b> Jellyfin and Emby model
/// browsing the same way and identify a level by an id in the same shape, so the depth cap, the
/// cycle guard, the "already showing" refusal and the spelling rule are stated once there. This
/// type exists so the page's two dictionaries are distinguishable at a glance, and so a
/// protocol-specific rule later has an obvious home that is not the shared implementation.</para>
/// </summary>
internal sealed class JellyfinTrail : RemoteItemTrail;
