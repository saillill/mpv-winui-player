using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Platform.AppModel;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Browsing an Emby source: the libraries the account may see, then one level in, one level
/// back, and one page at a time.
///
/// <para><b>Why this mirrors the Jellyfin partial instead of sharing it.</b> The two share
/// every rule - a level at a time, the trail of item ids, the action cards, the generation
/// check, the failure keeping the level that was showing - and they share none of their
/// types: a different status enum, a different credential, a different server value. A
/// generic implementation would have to abstract exactly the parts that differ (three of
/// them) and re-state the parts that do not, in a page class that cannot be unit-tested
/// anyway. What CAN be shared is shared: the trail (<see cref="RemoteItemTrail"/>), the card
/// factories' caption rules (<c>LibraryEntry.BuildRemoteItemCard</c>), the relay, the cache,
/// the filter and the two libraries. This file is the thin protocol-specific wiring on top of
/// those.</para>
///
/// <para><b>Where the state lives.</b> Per source, on the page, not persisted: a restart
/// begins at the source's libraries, because "which folder was I in" is a fact about a window
/// and not about the library.</para>
/// </summary>
public sealed partial class MpvPlayerPage
{
    /// <summary>
    /// Per source, which level is showing and how it got there, including how far into that level
    /// the grid has read.
    ///
    /// <para>The paging cursor lives on the trail and not on the card count: the server's page
    /// length is what the next offset is added to, and the page drops items the source is not
    /// configured for. Counting visible cards would re-request what was already read, and a level
    /// that is mostly filtered out would re-request the same page forever.</para>
    /// </summary>
    private readonly Dictionary<Guid, EmbyTrail> _embyTrails = [];

    /// <summary>
    /// One monotonic counter per source, guarding a level from two requests landing at once.
    ///
    /// <para><b>Never removed, only advanced.</b> Clearing the counter on a rescan made the next
    /// request reuse the number an in-flight request already held - the classic ABA: the stale
    /// answer's ticket compared equal to the current one and it was painted over a level it never
    /// asked about. <see cref="ResetEmbyBrowse"/> therefore moves the counter forward instead of
    /// dropping the entry, so a ticket is unique for the life of the page.</para>
    /// </summary>
    private readonly Dictionary<Guid, int> _embyBrowseGeneration = [];

    /// <summary>Page-wide source of unique browse tickets. Never reset.</summary>
    private int _embyBrowseTicket;

    /// <summary>The trail for one source, created on first use.</summary>
    private EmbyTrail EmbyTrailFor(Guid sourceId)
    {
        if (!_embyTrails.TryGetValue(sourceId, out var trail))
        {
            trail = new EmbyTrail();
            _embyTrails[sourceId] = trail;
        }

        return trail;
    }

    /// <summary>
    /// Forgets where one source was browsing. Called on removal, repoint and rescan.
    ///
    /// <para><b>The ticket is advanced, not deleted.</b> Any request still in flight holds the
    /// old number and must lose; a fresh number is handed out here so the next request cannot
    /// accidentally be assigned the one the stale answer is carrying.</para>
    /// </summary>
    private void ResetEmbyBrowse(Guid id)
    {
        _embyTrails.Remove(id);
        _embyBrowseGeneration[id] = NextEmbyGeneration(id);
    }

    /// <summary>True when the source is showing something below its own libraries.</summary>
    private bool IsInsideEmbySource(RemoteMediaSource source) =>
        _embyTrails.TryGetValue(source.Id, out var trail) && trail.CanGoUp;

    /// <summary>
    /// The stored Emby session for one source, or null when it has none.
    ///
    /// <para><b>Read per request, like every other credential.</b> The store is the only place
    /// a session can change, and a copy taken at scan time would answer with a token the server
    /// has already revoked. Nothing here is put on the record, so it cannot reach the JSON file,
    /// the log or the queue.</para>
    ///
    /// <para><b>Three checks, not one.</b> The token must be usable, minted for the server the
    /// record currently names (address AND Base URL path), and issued to the account the record
    /// is bound to. Repointing a source at another address, another path on the same host, or
    /// another account therefore reports "sign in again" instead of acting as the old one - the
    /// task's "an old account's cache and playback authority must not cross into a new account"
    /// requirement, made mechanical.</para>
    ///
    /// <para><b>A null record is answered here, not at the call site.</b> "The source this grant
    /// was opened for has been removed" is a question this method is asked with a null argument,
    /// and a caller that instead wrote <c>EmbySessionFor(current!)</c> would be suppressing a
    /// warning the compiler raised correctly: the argument really can be null, and the store
    /// lookup would throw on a background thread.</para>
    /// </summary>
    private static EmbyCredential? EmbySessionFor(RemoteMediaSource? source)
    {
        if (source is not { IsEmby: true })
            return null;

        if (!source.HasEmbyUser)
            return null;

        try
        {
            if (EmbyCredentials.Read(source.Id) is not { IsUsable: true } stored)
                return null;

            var credential = new EmbyCredential(
                stored.User,
                stored.UserId,
                stored.Token,
                stored.ServerId,
                stored.ServerPath,
                EmbyClient.DeviceIdFor(source.Id));

            if (!credential.AppliesTo(source.EmbyServer))
                return null;

            // The server that issued the token is still the one the record names. A container
            // rebuilt behind one hostname answers on the same address and knows nothing about the
            // old session - the stored server id is what tells the two apart, and "signed in"
            // must not survive that.
            if (!credential.MatchesServer(source.EmbyServerId))
                return null;

            return credential.MatchesAccount(source.EmbyUserId) ? credential : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // A locked credential store is "no session" for this attempt: the source then
            // reports that it needs a sign-in rather than becoming unreachable.
            return null;
        }
    }

    /// <summary>
    /// Builds the cards for one Emby listing.
    ///
    /// <para><b>Which library a card is offered to.</b> Decided by the item type the server
    /// reported, not by an extension of a name - an Emby item's path here is an identity with
    /// no extension at all. A folder or a library view is offered to BOTH libraries, because it
    /// has not said what is inside it until it is opened.</para>
    ///
    /// <para><b>The two action cards.</b> "Up" comes first when there is somewhere to go, and
    /// "Load more" comes last when the server said there are more children than this page.
    /// Both are folder-shaped entries and both are routed by their own flags before any path is
    /// treated as a target.</para>
    /// </summary>
    private IReadOnlyList<LibraryEntry> BuildEmbyEntries(
        RemoteMediaSource source,
        EmbyListing listing)
    {
        var entries = new List<LibraryEntry>(listing.Entries.Count + 2);

        var canGoUp = _embyTrails.TryGetValue(source.Id, out var trail) && trail.CanGoUp;

        if (canGoUp)
            entries.Add(LibraryEntry.FromRemoteUp(source.Name, source.Id));

        var wantAudio = (source.Kinds & RemoteAudioKinds) != RemoteMediaKinds.None;
        var wantVideo = (source.Kinds & RemoteVideoKinds) != RemoteMediaKinds.None;

        foreach (var item in listing.Entries)
        {
            var belongs = item.Kind switch
            {
                EmbyMediaKind.Audio => wantAudio,
                EmbyMediaKind.Video => wantVideo,
                _ => true,
            };

            if (listing.IsViewLevel && item.CollectionType.Length > 0)
            {
                // A view says what kind of library it is, so it can be filed under the matching
                // one - but a view whose type does not map (a photo library, a book library) is
                // still offered, because opening it is how the person finds out.
                belongs = item.CollectionType switch
                {
                    "music" or "audiobooks" => wantAudio,
                    "movies" or "tvshows" or "musicvideos" or "homevideos" => wantVideo,
                    "mixed" => wantAudio || wantVideo,
                    _ => true,
                };
            }

            if (!belongs)
                continue;

            if (LibraryEntry.FromEmbyItem(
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
                // Logged for the same reason the Jellyfin builder logs: the card's caption comes
                // from here and nowhere else, and a caption that names an item id instead of the
                // server's own name had no way to be attributed without seeing the input.
                PlayChain.Note(
                    "emby",
                    $"card id={item.ItemId} name='{item.Name}' folder={item.IsFolder} "
                    + $"kind={item.Kind} collection={item.CollectionType}");

                entries.Add(entry);
            }
        }

        if (listing.HasMore)
            entries.Add(LibraryEntry.FromEmbyMore(source.Name, source.Id));

        return entries;
    }

    /// <summary>
    /// Opens one card: an Emby item's children replace that source's cards.
    ///
    /// <para><b>A failure keeps the level that was showing.</b> The trail only moves after the
    /// answer arrived, so a click on something unreadable cannot leave the person in an empty
    /// grid.</para>
    /// </summary>
    private async Task OpenEmbyItemAsync(RemoteMediaSource source, LibraryEntry entry)
    {
        if (_tornDown || source.EmbyServer is null)
            return;

        if (!EmbyIdentity.TryParse(entry.Path, out var owner, out var itemId) || owner != source.Id)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryEmbyOutOfServer,
                string.Empty);

            return;
        }

        var trail = EmbyTrailFor(source.Id);

        // Descended BEFORE the request so the "up" card is correct in the level that is about
        // to replace this one; rolled back if the request fails.
        if (!trail.TryEnter(itemId))
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                AppContext.AppLang.RemoteLibraryEmbyUnreadable,
                string.Empty);

            return;
        }

        await LoadEmbyLevelAsync(source, trail, generation: NextEmbyGeneration(source.Id));
    }

    /// <summary>Goes up one level, or does nothing when the source is already at its libraries.</summary>
    private async Task GoUpEmbyAsync(RemoteMediaSource source)
    {
        if (_tornDown || source.EmbyServer is null)
            return;

        if (!_embyTrails.TryGetValue(source.Id, out var trail) || !trail.TryLeave())
            return;

        await LoadEmbyLevelAsync(source, trail, generation: NextEmbyGeneration(source.Id));
    }

    /// <summary>
    /// Asks for the next page of the level showing, and APPENDS it.
    ///
    /// <para><b>The offset is the server's, not the grid's.</b> <see cref="EmbyTrail.NextStartIndex"/>
    /// advances by the number of items the server returned - not by the number of cards drawn.
    /// The parser skips entries whose id the routes cannot take, this method drops entries of a
    /// kind the source is not configured for, and both are invisible to a card count. Advancing by
    /// the card count re-requested items already read, and a level that was mostly filtered out
    /// answered with the same page forever - a "load more" that does nothing.
    /// </para>
    ///
    /// <para><b>Three ways out, all of them terminating.</b> A page that returned nothing, a page
    /// whose offset did not advance, and a page whose items were all already shown each mean "there
    /// is no more": the action card is not re-added, so a click cannot loop. The server's own
    /// <c>HasMore</c> is necessary but not sufficient - it is arithmetic on a total the server may
    /// overstate.
    /// </para>
    ///
    /// <para><b>Exactly one action card survives.</b> Every old "load more" is removed before the
    /// merged list is rebuilt, because the previous one would otherwise sit in the middle of the
    /// level after the appended items.</para>
    /// </summary>
    private async Task LoadMoreEmbyAsync(RemoteMediaSource source)
    {
        if (_tornDown || source.EmbyServer is null)
            return;

        if (!_embyTrails.TryGetValue(source.Id, out var trail) || !trail.HasReadPage)
            return;

        var credential = EmbySessionFor(source);

        if (credential is not { } session)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryEmbySignInNeeded,
                string.Empty);

            return;
        }

        var current = _remoteEntries.TryGetValue(source.Id, out var shown) ? shown : [];

        var startIndex = trail.NextStartIndex;

        var generation = NextEmbyGeneration(source.Id);

        var listing = await EmbyBrowser.ListLevelAsync(
            source, session, trail.Current, startIndex, RemoteMediaServerTimeout);

        // A second click, a rescan, a removal or a teardown while the request was in flight: the
        // answer is about a level nobody is looking at any more.
        if (_tornDown
            || generation != _embyBrowseGeneration.GetValueOrDefault(source.Id)
            || !_remoteSources.Any(candidate => candidate.Id == source.Id))
        {
            return;
        }

        if (listing.Status != EmbyStatus.Available)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForEmby(listing.Status),
                string.Empty);

            return;
        }

        ApplyEmbyPage(source, trail, current, listing, startIndex);
    }

    /// <summary>
    /// Merges one page into the level and repaints.
    ///
    /// <para>Separated from the request so the merge rules - no duplicate items, one action card,
    /// no card after the last page - can be exercised without a socket.</para>
    /// </summary>
    private void ApplyEmbyPage(
        RemoteMediaSource source,
        EmbyTrail trail,
        IReadOnlyList<LibraryEntry> current,
        EmbyListing listing,
        int startIndex)
    {
        // The server's own page length, before any parsing or filtering: this is the only number
        // the next offset may be based on.
        trail.RecordPage(startIndex, listing.ServerPageLength);

        var alreadyShown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in current)
        {
            if (!string.IsNullOrEmpty(entry.Path))
                alreadyShown.Add(entry.Path);
        }

        var added = new List<LibraryEntry>();

        foreach (var entry in BuildEmbyEntries(source, listing))
        {
            // The action cards are rebuilt below from the merged state; anything with no path is
            // one of them.
            if (string.IsNullOrEmpty(entry.Path))
                continue;

            if (!alreadyShown.Add(entry.Path))
                continue;

            added.Add(entry);
        }

        // "Up" is position, not content: there is exactly one, and it stays first. Every old
        // "load more" is dropped, because whether one belongs at the end is decided below.
        var merged = new List<LibraryEntry>(current.Count + added.Count + 1);

        merged.AddRange(current.Where(entry => entry.RemoteUp));
        merged.AddRange(current.Where(entry => !entry.RemoteUp && !entry.RemoteMore));
        merged.AddRange(added);

        // A full page with a total the server says is longer, AND something new arrived. The
        // last clause is what stops a server that keeps answering the same items from producing a
        // "load more" that never ends.
        var declined = listing.ServerPageLength <= 0 || added.Count == 0;

        if (listing.HasMore && !declined)
            merged.Add(LibraryEntry.FromEmbyMore(source.Name, source.Id));

        _remoteEntries[source.Id] = merged;

        ApplyLibraryFilter();
    }

    /// <summary>One level request, replacing that source's cards on success.</summary>
    private async Task LoadEmbyLevelAsync(RemoteMediaSource source, EmbyTrail trail, int generation)
    {
        var credential = EmbySessionFor(source);

        if (credential is not { } session)
        {
            // Back where the person was: a failed descend must not leave the trail naming a level
            // whose cards were never shown, or the next "up" press would skip one.
            trail.TryLeave();

            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryEmbySignInNeeded,
                string.Empty);

            return;
        }

        var depthBeforeRequest = trail.Depth;

        var listing = await EmbyBrowser.ListLevelAsync(
            source, session, trail.Current, 0, RemoteMediaServerTimeout);

        // A second click, a rescan or a teardown while the request was in flight: the answer is
        // about a level nobody is looking at any more.
        if (_tornDown
            || generation != _embyBrowseGeneration.GetValueOrDefault(source.Id)
            || !_remoteSources.Any(candidate => candidate.Id == source.Id))
        {
            return;
        }

        if (listing.Status != EmbyStatus.Available)
        {
            // Put the level back: leaving the person where they were is the only honest answer
            // when the next one cannot be read. The trail is compared against the depth it had
            // when the request went out, so this is correct for a descend AND for a "go up"
            // that overtook another click - one step back is the level that was showing.
            if (trail.Depth > depthBeforeRequest)
                trail.TryLeave();

            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForEmby(listing.Status),
                string.Empty);

            return;
        }

        _remoteEntries[source.Id] = BuildEmbyEntries(source, listing);

        // The FIRST page of the level is what "load more" continues from: the cursor is the
        // server's page length, and it has to be recorded here or the first "load more" would ask
        // for offset zero again.
        trail.RecordPage(0, listing.ServerPageLength);

        ApplyLibraryFilter();
    }

    private int NextEmbyGeneration(Guid sourceId)
    {
        _embyBrowseGeneration[sourceId] = ++_embyBrowseTicket;

        return _embyBrowseTicket;
    }

    /// <summary>The sentence for an Emby failure, in the vocabulary the manager uses.</summary>
    private static string StatusTextForEmby(EmbyStatus status)
    {
        var lang = AppContext.AppLang;

        return status switch
        {
            EmbyStatus.TokenRejected => lang.RemoteLibraryEmbySignInNeeded,
            EmbyStatus.AccessDenied => lang.RemoteLibraryStatusAccessDenied,
            EmbyStatus.TimedOut => lang.RemoteLibraryStatusTimedOut,
            EmbyStatus.Missing => lang.RemoteLibraryStatusMissing,
            EmbyStatus.Malformed => lang.RemoteLibraryEmbyUnreadable,
            EmbyStatus.Unsupported => lang.RemoteLibraryEmbyNeedsTranscode,
            EmbyStatus.Cancelled => lang.RemoteLibraryStatusUnavailable,
            _ => lang.RemoteLibraryStatusUnavailable,
        };
    }
}
