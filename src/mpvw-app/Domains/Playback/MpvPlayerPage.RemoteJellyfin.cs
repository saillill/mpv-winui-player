using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Platform.AppModel;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Browsing a Jellyfin source: the libraries the account may see, then one level in, one
/// level back, and one page at a time.
///
/// <para><b>Why a level at a time, again.</b> The same reasoning the WebDAV round recorded
/// and the task's own requirement: a recursive walk of a media library is an unbounded
/// number of items from a host this app does not own. A level is one bounded request; the
/// person decides where to spend the next one.</para>
///
/// <para><b>How it differs from the WebDAV trail.</b> The trail holds item IDs because that
/// is what identifies a Jellyfin level; the cards carry
/// <c>jellyfin:&lt;sourceId&gt;/&lt;itemId&gt;</c> paths so every existing path-shaped
/// decision keeps working. Opening a Jellyfin level replaces that SOURCE's cards and leaves
/// the other sources and the local library untouched, which is what keeps the source filter
/// and the two libraries behaving as they already do.</para>
///
/// <para><b>Where the state lives.</b> Per source, on the page, not persisted: a restart
/// begins at the source's libraries, because "which folder was I in" is a fact about a window
/// and not about the library.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>Per source, which level is showing and how it got there.</summary>
    private readonly Dictionary<Guid, JellyfinTrail> _jellyfinTrails = [];

    /// <summary>Guards one source's browsing from two clicks landing at once.</summary>
    private readonly Dictionary<Guid, int> _jellyfinBrowseGeneration = [];

    /// <summary>The trail for one source, created on first use.</summary>
    private JellyfinTrail TrailFor(Guid sourceId)
    {
        if (!_jellyfinTrails.TryGetValue(sourceId, out var trail))
        {
            trail = new JellyfinTrail();
            _jellyfinTrails[sourceId] = trail;
        }

        return trail;
    }

    /// <summary>Forgets where one source was browsing. Called on removal, repoint and rescan.</summary>
    private void ResetJellyfinBrowse(Guid id)
    {
        _jellyfinTrails.Remove(id);
        _jellyfinBrowseGeneration.Remove(id);
    }

    /// <summary>True when the source is showing something below its own libraries.</summary>
    private bool IsInsideJellyfinSource(RemoteMediaSource source) =>
        _jellyfinTrails.TryGetValue(source.Id, out var trail) && trail.CanGoUp;

    /// <summary>
    /// Builds the cards for one Jellyfin listing.
    ///
    /// <para><b>Which library a card is offered to.</b> Decided by the item type, not by the
    /// extension of a name: the server has already said what these items are. A folder or a
    /// library view is offered to BOTH libraries, because it has not said what is inside it
    /// until it is opened - the same exception the WebDAV round had to make, and for the same
    /// measured reason (collections have no media extension, so a kind test dropped every
    /// one of them and produced a source that scanned fine and drew nothing).</para>
    ///
    /// <para><b>The two action cards.</b> "Up" comes first when there is somewhere to go, and
    /// "Load more" comes last when the server said there are more children than this page.
    /// Both are <see cref="LibraryEntry.IsFolderEntry"/> so they are drawn like a folder, and
    /// both are routed by their own flags before any path is treated as a target.</para>
    /// </summary>
    private IReadOnlyList<LibraryEntry> BuildJellyfinEntries(
        RemoteMediaSource source,
        JellyfinListing listing)
    {
        var entries = new List<LibraryEntry>(listing.Entries.Count + 2);

        // "Up" is offered exactly when the trail has somewhere to go: at the source's own
        // libraries there is nothing above, and a card that did nothing would be a control
        // that lies.
        var canGoUp = _jellyfinTrails.TryGetValue(source.Id, out var trail) && trail.CanGoUp;

        if (canGoUp)
            entries.Add(LibraryEntry.FromRemoteUp(source.Name, source.Id));

        var wantAudio = (source.Kinds & RemoteAudioKinds) != RemoteMediaKinds.None;
        var wantVideo = (source.Kinds & RemoteVideoKinds) != RemoteMediaKinds.None;

        foreach (var item in listing.Entries)
        {
            // A library view says what kind of library it is, so it can be filed under the
            // matching one - but a view whose type does not map (a photo library, a book
            // library) is still offered, because opening it is how the person finds out and
            // because a source may be configured for both libraries.
            var isView = listing.IsViewLevel;

            var belongs =
                item.Kind switch
                {
                    JellyfinMediaKind.Audio => wantAudio,
                    JellyfinMediaKind.Video => wantVideo,
                    _ => true,
                };

            if (isView && item.CollectionType.Length > 0)
            {
                belongs = item.CollectionType switch
                {
                    "music" => wantAudio,
                    "movies" or "tvshows" or "musicvideos" or "homevideos" => wantVideo,
                    "mixed" => wantAudio || wantVideo,
                    _ => true,
                };
            }

            if (!belongs)
                continue;

            if (LibraryEntry.FromJellyfinItem(
                source.Id,
                source.Name,
                item.ItemId,
                item.Name,
                item.IsFolder,
                item.Kind,
                item.Duration,
                item.CollectionType,
                item.SeriesName,
                item.IndexNumber) is { } entry)
            {
                // Logged because the card's caption comes from here and nowhere else, and the
                // measured failure - a library view titled with its item id instead of the
                // server's own name - could not be attributed to the parser, the builder or
                // the template without seeing what the builder was handed.
                PlayChain.Note(
                    "jellyfin",
                    $"card id={item.ItemId} name='{item.Name}' folder={item.IsFolder} "
                    + $"kind={item.Kind} collection={item.CollectionType}");

                entries.Add(entry);
            }
        }

        if (listing.HasMore)
            entries.Add(LibraryEntry.FromJellyfinMore(source.Name, source.Id));

        return entries;
    }

    /// <summary>
    /// Opens one card: a Jellyfin item's children replace that source's cards.
    ///
    /// <para><b>A failure keeps the level that was showing.</b> The trail only moves after
    /// the answer arrived, so a click on something unreadable cannot leave the person in an
    /// empty grid.</para>
    /// </summary>
    private async Task OpenJellyfinItemAsync(RemoteMediaSource source, LibraryEntry entry)
    {
        if (_tornDown || source.JellyfinServer is null)
            return;

        if (!JellyfinIdentity.TryParse(entry.Path, out var owner, out var itemId) || owner != source.Id)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryJellyfinOutOfServer,
                string.Empty);

            return;
        }

        var trail = TrailFor(source.Id);

        // Descended BEFORE the request so the "up" card is correct in the level that is about
        // to replace this one; rolled back if the request fails, which is what keeps a click
        // on an unreadable folder from moving the person into it.
        if (!trail.TryEnter(itemId))
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                AppContext.AppLang.RemoteLibraryJellyfinUnreadable,
                string.Empty);

            return;
        }

        await LoadJellyfinLevelAsync(source, trail, generation: NextJellyfinGeneration(source.Id));
    }

    /// <summary>Goes up one level, or does nothing when the source is already at its libraries.</summary>
    private async Task GoUpJellyfinAsync(RemoteMediaSource source)
    {
        if (_tornDown || source.JellyfinServer is null)
            return;

        if (!_jellyfinTrails.TryGetValue(source.Id, out var trail) || !trail.TryLeave())
            return;

        await LoadJellyfinLevelAsync(source, trail, generation: NextJellyfinGeneration(source.Id));
    }

    /// <summary>
    /// Asks for the next page of the level showing, and APPENDS it.
    ///
    /// <para><b>Append, not replace.</b> "Load more" means the level is longer than one page;
    /// replacing the grid with the next page would make the first page's cards vanish, and a
    /// person who scrolled to the bottom would be sent back to the top. The "more" card is
    /// removed and re-added according to what the new page says about the total.</para>
    /// </summary>
    private async Task LoadMoreJellyfinAsync(RemoteMediaSource source)
    {
        if (_tornDown || source.JellyfinServer is null)
            return;

        if (!_jellyfinTrails.TryGetValue(source.Id, out var trail))
            return;

        var credential = JellyfinSessionFor(source);

        if (credential is not { } session)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryJellyfinSignInNeeded,
                string.Empty);

            return;
        }

        var current = _remoteEntries.TryGetValue(source.Id, out var shown) ? shown : [];

        // The offset is how many ITEMS are already on screen, not counting the two action
        // cards - they name no items and the server does not know about them.
        var startIndex = current.Count(entry => !entry.RemoteUp && !entry.RemoteMore);

        var generation = NextJellyfinGeneration(source.Id);

        var listing = await JellyfinBrowser.ListLevelAsync(
            source, session, trail.Current, startIndex, RemoteMediaServerTimeout);

        if (_tornDown || generation != _jellyfinBrowseGeneration.GetValueOrDefault(source.Id))
            return;

        if (listing.Status != JellyfinStatus.Available)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForJellyfin(listing.Status),
                string.Empty);

            return;
        }

        var added = BuildJellyfinEntries(source, listing)
            .Where(entry => !entry.RemoteMore)
            .ToList();

        var merged = new List<LibraryEntry>(current.Count + added.Count);

        // Keep the action cards where they belong: "up" first, the items after it, and
        // "more" only if the server still says there is more.
        merged.AddRange(current.Where(entry => entry.RemoteUp || entry.RemoteMore));
        merged.AddRange(current.Where(entry => !entry.RemoteUp && !entry.RemoteMore));
        merged.AddRange(added);

        if (listing.HasMore)
            merged.Add(LibraryEntry.FromJellyfinMore(source.Name, source.Id));

        _remoteEntries[source.Id] = merged;

        ApplyLibraryFilter();
    }

    /// <summary>One level request, replacing that source's cards on success.</summary>
    private async Task LoadJellyfinLevelAsync(RemoteMediaSource source, JellyfinTrail trail, int generation)
    {
        var credential = JellyfinSessionFor(source);

        if (credential is not { } session)
        {
            trail.TryLeave();

            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryJellyfinSignInNeeded,
                string.Empty);

            return;
        }

        var listing = await JellyfinBrowser.ListLevelAsync(
            source, session, trail.Current, 0, RemoteMediaServerTimeout);

        // A second click, a rescan or a teardown while the request was in flight: the answer
        // is about a level nobody is looking at any more.
        if (_tornDown
            || generation != _jellyfinBrowseGeneration.GetValueOrDefault(source.Id)
            || !_remoteSources.Any(candidate => candidate.Id == source.Id))
        {
            return;
        }

        if (listing.Status != JellyfinStatus.Available)
        {
            // Put the level back: leaving the person where they were is the only honest
            // answer when the next one cannot be read.
            trail.TryLeave();

            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForJellyfin(listing.Status),
                string.Empty);

            return;
        }

        _remoteEntries[source.Id] = BuildJellyfinEntries(source, listing);

        ApplyLibraryFilter();
    }

    private int NextJellyfinGeneration(Guid sourceId)
    {
        var next = _jellyfinBrowseGeneration.GetValueOrDefault(sourceId) + 1;

        _jellyfinBrowseGeneration[sourceId] = next;

        return next;
    }

    /// <summary>The sentence for a Jellyfin failure, in the vocabulary the manager uses.</summary>
    private static string StatusTextForJellyfin(JellyfinStatus status)
    {
        var lang = AppContext.AppLang;

        return status switch
        {
            JellyfinStatus.TokenRejected => lang.RemoteLibraryJellyfinSignInNeeded,
            JellyfinStatus.AccessDenied => lang.RemoteLibraryStatusAccessDenied,
            JellyfinStatus.TimedOut => lang.RemoteLibraryStatusTimedOut,
            JellyfinStatus.Missing => lang.RemoteLibraryStatusMissing,
            JellyfinStatus.Malformed => lang.RemoteLibraryJellyfinUnreadable,
            JellyfinStatus.Cancelled => lang.RemoteLibraryStatusUnavailable,
            _ => lang.RemoteLibraryStatusUnavailable,
        };
    }
}
