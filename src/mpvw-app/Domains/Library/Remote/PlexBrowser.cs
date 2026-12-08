using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// One level of one Plex source, as the library shows it.
///
/// <para><b>Why browsing is a level at a time.</b> The same reasoning the WebDAV, Jellyfin and
/// Emby rounds recorded, and the task's own requirement: a recursive walk of a media library is
/// an unbounded number of items fetched from a host this app does not own, spread over an
/// unpredictable amount of time, and a listing that arrives in pieces has no moment at which it
/// is "the library". A level is one bounded request with a page size, and the person decides
/// where to spend the next one.</para>
///
/// <para><b>Bounded by construction.</b> The page size is a constant, the number of levels is
/// capped, and every request is refused before it is sent unless it names the configured server
/// AND carries the token that was configured for it. The one thing this type cannot bound is how
/// long the server takes; that is the caller's deadline.</para>
/// </summary>
internal static class PlexBrowser
{
    /// <summary>
    /// Lists the library sections this token may see, as the top of a browse.
    ///
    /// <para>PMS has no per-user view route of the Emby/Jellyfin kind: what a token may see is
    /// what the account that minted it has been given, and <c>/library/sections</c> is the
    /// server's own answer to "what may this caller read". A restricted account therefore sees
    /// the sections shared with it and nothing else, which is the requirement - the app asks the
    /// server rather than filtering a full list.</para>
    /// </summary>
    internal static async Task<PlexListing> ListSectionsAsync(
        RemoteMediaSource source,
        PlexCredential credential,
        string? token,
        TimeSpan timeout,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var server = source.PlexServer;

        if (server is null || !credential.AppliesTo(server))
            return PlexListing.Failed(PlexStatus.Refused);

        return await PlexClient.ListSectionsAsync(
            server, credential, token, source.Id, timeout, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Lists one page of a level: a section's contents when <paramref name="level"/> is a section,
    /// otherwise the children of an item.
    ///
    /// <para><b>The level decides the route, and the level is checked.</b> It arrives from a
    /// card's path, and a card's path can also arrive from a queue, a history row or a
    /// hand-edited file. A malformed identity is refused before a request is made, which is what
    /// keeps a bad string from composing a route that names something else.</para>
    /// </summary>
    internal static async Task<PlexListing> ListLevelAsync(
        RemoteMediaSource source,
        PlexCredential credential,
        string? token,
        PlexLevel level,
        int start,
        TimeSpan timeout,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var server = source.PlexServer;

        if (server is null || !credential.AppliesTo(server))
            return PlexListing.Failed(PlexStatus.Refused);

        if (level.IsSection)
        {
            return await PlexClient.ListSectionItemsAsync(
                server, credential, token, source.Id, level.Id, start, timeout, cancel)
                .ConfigureAwait(false);
        }

        return await PlexClient.ListChildrenAsync(
            server, credential, token, source.Id, level.Id, start, timeout, cancel)
            .ConfigureAwait(false);
    }
}

/// <summary>
/// One level of a Plex browse: a section, or a metadata item, and which of the two it is.
///
/// <para><b>Why a value rather than a bare string.</b> The two id spaces overlap in their
/// spelling (see <see cref="PlexIdentity"/>), so "is this a section or an item" cannot be
/// recovered from the id itself - it has to travel with it. A pair of fields would let a caller
/// build a section level with an item id; this type cannot.</para>
/// </summary>
internal readonly record struct PlexLevel(string Id, bool IsSection)
{
    /// <summary>The top of a source's browse: no level, which the caller answers with sections.</summary>
    internal static PlexLevel Root => new(string.Empty, IsSection: false);

    /// <summary>A library section.</summary>
    internal static PlexLevel ForSection(string? sectionId) =>
        new(sectionId ?? string.Empty, IsSection: true);

    /// <summary>A metadata item.</summary>
    internal static PlexLevel ForItem(string? ratingKey) =>
        new(ratingKey ?? string.Empty, IsSection: false);

    /// <summary>True when this level names something a route can be built from.</summary>
    internal bool IsUsable => IsSection
        ? PlexIdentity.IsSectionId(Id)
        : PlexIdentity.IsRatingKey(Id);

    /// <summary>
    /// The card path for this level, or empty when it is not usable.
    ///
    /// <para>Both halves go through the identity formatter, which is what carries the level
    /// letter into the card path - see <see cref="PlexIdentity"/> for why that letter is not
    /// decoration.</para>
    /// </summary>
    internal string ToPath(Guid sourceId)
    {
        if (!IsUsable)
            return string.Empty;

        return IsSection
            ? PlexIdentity.FormatSection(sourceId, Id)
            : PlexIdentity.FormatItem(sourceId, Id);
    }

    /// <summary>Splits a card path back into a level, or false when it is not one.</summary>
    internal static bool TryFromPath(string? path, out Guid sourceId, out PlexLevel level)
    {
        level = Root;

        if (!PlexIdentity.TryParse(path, out sourceId, out var id, out var isSection))
            return false;

        level = new PlexLevel(id, isSection);

        return true;
    }
}

/// <summary>
/// The Plex browse trail: a stack of levels, how the person got there, and how far into the
/// current level the grid has read.
///
/// <para><b>Why it does not reuse <see cref="RemoteItemTrail"/>.</b> That type is the two
/// servers' shape: a stack of <em>item</em> ids with the views as its implicit root, and a single
/// <c>IsLevelId</c> predicate that says what an id looks like. Plex's trail has TWO id shapes
/// (section and item) that overlap in spelling, and its root is a synthetic "the sections" state
/// rather than "no id" - so the shared type's central invariant would have to be weakened to
/// carry it. What IS shared is the shape of the paging arithmetic
/// (<see cref="PlexLevelTrail.RecordPage"/> takes the server's own page length, exactly as
/// <c>EmbyTrail.RecordPage</c> does) and the depth cap.</para>
///
/// <para><b>The paging cursor lives here too.</b> "Load more" needs the offset of the next page,
/// and that offset is a fact about the LEVEL, not about how many cards happen to be on screen:
/// the parser skips elements the routes cannot take, and the page filters by kind, so the number
/// of visible cards is smaller than what the server has already returned. Advancing by the card
/// count re-requests items already read - the same page forever when a level is mostly filtered
/// out.</para>
///
/// <para><b>Not persisted.</b> "Which section was I in" is a fact about a window, not about the
/// library. A restart begins at the source's sections, which is also what the rescan button
/// assumes.</para>
/// </summary>
internal sealed class PlexLevelTrail
{
    /// <summary>
    /// How many levels below the sections a browse may descend.
    ///
    /// <para>The same cap and the same reason as
    /// <see cref="RemoteItemTrail.DefaultMaxDepth"/>: a guard against a server whose answer sends
    /// the browse into a cycle. Four is deeper than any real Plex shape (section → artist →
    /// album → track is three, section → show → season → episode is three) and one lower than the
    /// other protocols' eight only because there is no library-view level to spend here.</para>
    /// </summary>
    internal const int DefaultMaxDepth = 6;

    private readonly List<PlexLevel> _stack = [];

    /// <summary>How deep the browse is. Zero is the source's sections.</summary>
    internal int Depth => _stack.Count;

    /// <summary>The level being shown, or <see cref="PlexLevel.Root"/> at the sections.</summary>
    internal PlexLevel Current => _stack.Count > 0 ? _stack[^1] : PlexLevel.Root;

    /// <summary>True when there is somewhere to go back to.</summary>
    internal bool CanGoUp => _stack.Count > 0;

    /// <summary>The start index of the next page of THIS level, or 0 when nothing has been read.</summary>
    internal int NextStart { get; private set; }

    /// <summary>True once a page has been read for this level.</summary>
    internal bool HasReadPage { get; private set; }

    /// <summary>
    /// True when <paramref name="level"/> may be entered: it must name something a route can be
    /// built from, the trail must not be deeper than the cap, and re-entering the level already
    /// showing is not a descent.
    ///
    /// <para>The last rule is what stops a server that answers a container's children with the
    /// container itself from pushing the same id twice and making "up" a no-op. Compared
    /// ordinally: a ratingKey is case-SENSITIVE in the documented character set, unlike the hex
    /// ids the other two protocols issue, so a case-insensitive compare could make two different
    /// items look like one.</para>
    /// </summary>
    internal bool TryEnter(PlexLevel level)
    {
        if (!level.IsUsable)
            return false;

        if (_stack.Count >= DefaultMaxDepth)
            return false;

        if (_stack.Count > 0 && _stack[^1] == level)
            return false;

        _stack.Add(level);
        ResetPages();

        return true;
    }

    /// <summary>Goes up one level. False when already at the sections.</summary>
    internal bool TryLeave()
    {
        if (_stack.Count == 0)
            return false;

        _stack.RemoveAt(_stack.Count - 1);
        ResetPages();

        return true;
    }

    /// <summary>
    /// Records how far the server said this level has been read.
    ///
    /// <para>Takes the server's own offset and page length rather than recomputing them: the
    /// documentation warns that an answer may cover a different window than the one requested,
    /// so the cursor follows the answer.</para>
    /// </summary>
    internal void RecordPage(int offset, int pageLength)
    {
        NextStart = Math.Max(0, offset) + Math.Max(0, pageLength);
        HasReadPage = true;
    }

    /// <summary>Forgets the paging cursor: a level change, a rescan, or a repointed source.</summary>
    internal void ResetPages()
    {
        NextStart = 0;
        HasReadPage = false;
    }

    /// <summary>Forgets the whole trail, including the paging cursor.</summary>
    internal void Reset()
    {
        _stack.Clear();
        ResetPages();
    }

    /// <summary>The levels currently on the trail, for a log line or a test.</summary>
    internal IReadOnlyList<PlexLevel> Levels => _stack.ToArray();
}
