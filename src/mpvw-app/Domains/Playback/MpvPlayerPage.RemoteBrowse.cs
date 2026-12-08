using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Platform.AppModel;
using mpv_winui.Infrastructure.Common.Utils;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Browsing a WebDAV source's collections: one level in, one level back.
///
/// <para><b>Why browsing rather than a recursive walk.</b> The task allows either. A
/// walk of a media library is an unbounded number of round trips to a host this app
/// does not own, spread over an unpredictable amount of time, and a listing that
/// arrives in pieces has no moment at which it is "the library". A level at a time is
/// one request, one answer, and the person decides where to spend the next one.</para>
///
/// <para><b>How a level is shown.</b> Opening a collection replaces that SOURCE's
/// cards with the collection's children and puts a synthetic "up" card at the front.
/// It does not replace the library: the other sources, and the local files, are
/// untouched, which is what keeps the source filter and the sections behaving the way
/// they already do.</para>
///
/// <para><b>Where the state lives.</b> A stack of the collections the person came
/// through, per source, on the page. It is not persisted: a restart begins at the
/// source's root, because "which folder was I in" is a fact about a window and not
/// about the library. It is dropped with the page, and by
/// <see cref="ResetWebDavBrowse"/> when the source is removed or repointed.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>
    /// Per source, the collections above the one currently shown. Empty means the
    /// source's configured root is showing.
    /// </summary>
    private readonly Dictionary<Guid, Stack<Uri>> _webDavTrail = [];

    /// <summary>Guards one source's browsing from two clicks landing at once.</summary>
    private readonly Dictionary<Guid, int> _webDavBrowseGeneration = [];

    /// <summary>
    /// The collection one source is currently showing, or its root when it is at the
    /// top. Null for a source that is not WebDAV.
    /// </summary>
    private Uri? CurrentWebDavCollection(RemoteMediaSource source)
    {
        var root = source.WebDavRoot;

        if (root is null)
            return null;

        return _webDavTrail.TryGetValue(source.Id, out var trail) && trail.Count > 0
            ? trail.Peek()
            : root.Uri;
    }

    /// <summary>True when the source is showing a collection below its root.</summary>
    private bool IsInsideWebDavCollection(RemoteMediaSource source) =>
        _webDavTrail.TryGetValue(source.Id, out var trail) && trail.Count > 0;

    /// <summary>
    /// Opens one collection card: requests its children, replaces that source's cards
    /// with them, and remembers where to go back to.
    ///
    /// <para><b>The answer is checked before it is used.</b> The collection must belong
    /// to the source that owns the card - same origin, same root or below - or the
    /// request is not made at all. That check is what stops a server's response from
    /// steering the next request somewhere the configuration never named.</para>
    ///
    /// <para><b>A failure keeps the level that was showing.</b> The collection is only
    /// pushed onto the trail after a successful listing: a click on a folder that
    /// cannot be read must not move the person into it and leave an empty grid where
    /// their files were.</para>
    /// </summary>
    private async Task OpenWebDavCollectionAsync(RemoteMediaSource source, LibraryEntry entry)
    {
        if (_tornDown || source.WebDavRoot is not { } root)
            return;

        if (!Uri.TryCreate(entry.Path, UriKind.Absolute, out var target)
            || !root.IsSameOrigin(target)
            || !WebDavUri.IsUnderRoot(root, target.AbsolutePath))
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryDavOutOfRoot,
                string.Empty);

            return;
        }

        var generation = _webDavBrowseGeneration.TryGetValue(source.Id, out var current)
            ? current + 1
            : 1;

        _webDavBrowseGeneration[source.Id] = generation;

        var listing = await WebDavBrowser.ListAsync(
            root, target, CredentialFor(source), RemoteDavTimeout);

        // A second click, a rescan or a teardown while the request was in flight: the
        // answer is about a level nobody is looking at any more.
        if (_tornDown
            || generation != _webDavBrowseGeneration[source.Id]
            || !_remoteSources.Any(candidate => candidate.Id == source.Id))
        {
            return;
        }

        if (listing.Status != WebDavScanStatus.Available)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForBrowse(listing.Status),
                string.Empty);

            return;
        }

        if (!_webDavTrail.TryGetValue(source.Id, out var trail))
        {
            trail = new Stack<Uri>();
            _webDavTrail[source.Id] = trail;
        }

        trail.Push(target);

        _remoteEntries[source.Id] = BuildCollectionEntries(source, root, target, listing);

        ApplyLibraryFilter();
    }

    /// <summary>
    /// Goes up one collection, or does nothing when the source is already at its root.
    ///
    /// <para>Re-requests the parent rather than caching it: a listing is a fact about a
    /// moment, and a cached parent would show the files that were there before the last
    /// upload.</para>
    /// </summary>
    private async Task GoUpWebDavCollectionAsync(RemoteMediaSource source)
    {
        if (_tornDown || source.WebDavRoot is not { } root)
            return;

        if (!_webDavTrail.TryGetValue(source.Id, out var trail) || trail.Count == 0)
            return;

        // Peek before popping: the parent is the entry BELOW the one being left.
        var leaving = trail.Pop();
        var parent = trail.Count > 0 ? trail.Peek() : root.Uri;

        var generation = _webDavBrowseGeneration.TryGetValue(source.Id, out var current)
            ? current + 1
            : 1;

        _webDavBrowseGeneration[source.Id] = generation;

        var listing = await WebDavBrowser.ListAsync(
            root, parent, CredentialFor(source), RemoteDavTimeout);

        if (_tornDown
            || generation != _webDavBrowseGeneration[source.Id]
            || !_remoteSources.Any(candidate => candidate.Id == source.Id))
        {
            return;
        }

        if (listing.Status != WebDavScanStatus.Available)
        {
            // Put the level back: leaving the person on the level they were on is the
            // only honest answer when the one above cannot be read.
            trail.Push(leaving);

            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForBrowse(listing.Status),
                string.Empty);

            return;
        }

        _remoteEntries[source.Id] = BuildCollectionEntries(source, root, parent, listing);

        ApplyLibraryFilter();
    }

    /// <summary>
    /// Forgets where one source was browsing. Called when it is removed, repointed, or
    /// rescanned from the toolbar: a rescan answers about the configured root, and a
    /// trail pointing at a collection under the old root would put the next "up" press
    /// somewhere that no longer exists.
    /// </summary>
    private void ResetWebDavBrowse(Guid id)
    {
        _webDavTrail.Remove(id);
        _webDavBrowseGeneration.Remove(id);
    }

    /// <summary>
    /// The cards for one opened collection: an "up" card first when there is somewhere
    /// to go, then the collection's children.
    /// </summary>
    private IReadOnlyList<LibraryEntry> BuildCollectionEntries(
        RemoteMediaSource source,
        WebDavRoot root,
        Uri collection,
        WebDavListing listing)
    {
        var entries = new List<LibraryEntry>(listing.Entries.Count + 1);

        if (collection.AbsolutePath.TrimEnd('/') != root.CollectionPath.TrimEnd('/'))
        {
            entries.Add(LibraryEntry.FromRemoteUp(source.Name, source.Id));
        }

        foreach (var child in listing.Entries)
        {
            var path = child.IsCollection
                ? child.Url.AbsoluteUri.EndsWith('/') ? child.Url.AbsoluteUri : child.Url.AbsoluteUri + "/"
                : child.Url.AbsoluteUri;

            if (child.IsCollection)
            {
                if (LibraryEntry.FromRemoteFolder(path, source.Name, source.Id) is { } folder)
                    entries.Add(folder);

                continue;
            }

            var wantAudio = (source.Kinds & RemoteAudioKinds) != RemoteMediaKinds.None;
            var wantVideo = (source.Kinds & RemoteVideoKinds) != RemoteMediaKinds.None;

            if ((wantAudio && MediaKinds.IsAudio(path)) || (wantVideo && MediaKinds.IsVideo(path)))
            {
                if (LibraryEntry.FromRemoteFile(path, source.Name, source.Id) is { } file)
                    entries.Add(file);
            }
        }

        return entries;
    }

    /// <summary>The sentence for a browse failure, in the vocabulary the manager uses.</summary>
    private static string StatusTextForBrowse(WebDavScanStatus status)
    {
        var lang = AppContext.AppLang;

        return status switch
        {
            WebDavScanStatus.AccessDenied => lang.RemoteLibraryStatusAccessDenied,
            WebDavScanStatus.TimedOut => lang.RemoteLibraryStatusTimedOut,
            WebDavScanStatus.Missing => lang.RemoteLibraryStatusMissing,
            WebDavScanStatus.Malformed => lang.RemoteLibraryStatusMalformed,
            _ => lang.RemoteLibraryStatusUnavailable,
        };
    }
}
