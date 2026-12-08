using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Platform.AppModel;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Browsing a Plex source: the libraries the token may see, then one level in, one level back,
/// and one page at a time.
///
/// <para><b>Why this mirrors the Emby and Jellyfin partials instead of sharing them.</b> The three
/// share every rule - a level at a time, a trail of server ids, the action cards, the generation
/// check, the failure keeping the level that was showing - and they share none of their types: a
/// different status enum, a different credential, a different server value, and (Plex's own) a
/// trail whose levels are two id shapes rather than one. What CAN be shared is shared: the card
/// builder's caption rules (<c>LibraryEntry.BuildRemoteItemCard</c>), the relay, the cache, the
/// filter and the two libraries. This file is the thin protocol-specific wiring on top of
/// those.</para>
///
/// <para><b>Where the state lives.</b> Per source, on the page, not persisted: a restart begins at
/// the source's sections, because "which section was I in" is a fact about a window and not about
/// the library.</para>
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
    private readonly Dictionary<Guid, PlexLevelTrail> _plexTrails = [];

    /// <summary>
    /// One monotonic counter per source, guarding a level from two requests landing at once.
    ///
    /// <para><b>Never removed, only advanced.</b> Clearing the counter on a rescan made the next
    /// request reuse the number an in-flight request already held - the classic ABA: the stale
    /// answer's ticket compared equal to the current one and it was painted over a level it never
    /// asked about. <see cref="ResetPlexBrowse"/> therefore moves the counter forward instead of
    /// dropping the entry, so a ticket is unique for the life of the page.</para>
    /// </summary>
    private readonly Dictionary<Guid, int> _plexBrowseGeneration = [];

    /// <summary>Page-wide source of unique browse tickets. Never reset.</summary>
    private int _plexBrowseTicket;

    /// <summary>The trail for one source, created on first use.</summary>
    private PlexLevelTrail PlexTrailFor(Guid sourceId)
    {
        if (!_plexTrails.TryGetValue(sourceId, out var trail))
        {
            trail = new PlexLevelTrail();
            _plexTrails[sourceId] = trail;
        }

        return trail;
    }

    /// <summary>
    /// Forgets where one source was browsing. Called on removal, repoint and rescan.
    ///
    /// <para><b>The ticket is advanced, not deleted.</b> Any request still in flight holds the old
    /// number and must lose; a fresh number is handed out here so the next request cannot
    /// accidentally be assigned the one the stale answer is carrying.</para>
    /// </summary>
    private void ResetPlexBrowse(Guid id)
    {
        _plexTrails.Remove(id);
        _plexBrowseGeneration[id] = NextPlexGeneration(id);
    }

    /// <summary>True when the source is showing something below its own sections.</summary>
    private bool IsInsidePlexSource(RemoteMediaSource source) =>
        _plexTrails.TryGetValue(source.Id, out var trail) && trail.CanGoUp;

    /// <summary>
    /// The stored Plex token for one source, or null when it has none that applies.
    ///
    /// <para><b>Read per request, like every other credential.</b> The store is the only place a
    /// token can change, and a copy taken at scan time would answer with a token the account has
    /// already revoked. Nothing here is put on the record, so it cannot reach the JSON file, the
    /// log or the queue.</para>
    ///
    /// <para><b>Four checks, not one.</b> The token must be usable, configured for the server the
    /// record currently names (address AND Base URL path), issued for the server identity the
    /// record carries, and be the SAME token configuration the record names. Repointing a source
    /// at another address, another path on the same host, a rebuilt installation behind one
    /// hostname, or a token replaced by another account's on the SAME server therefore reports
    /// "verify the token" instead of acting as the old one.</para>
    ///
    /// <para><b>Why the revision is the check that catches two accounts.</b> Two accounts on one
    /// PMS answer one <c>machineIdentifier</c>, so every other comparison here says "the same
    /// server" after the person saves the second account's token. The revision is minted per
    /// token configuration (see <see cref="PlexCredential.NewRevision"/>), so it changes when the
    /// secret does - including when the credential write FAILED and the record on disk names a
    /// revision the store does not hold. That last case is exactly what refuses to keep browsing
    /// with the previous account's token: the written record and the stored credential disagree,
    /// and the honest answer is "verify it" rather than "this still works".</para>
    ///
    /// <para><b>A null record is answered here, not at the call site.</b> "The source this grant
    /// was opened for has been removed" is a question this method is asked with a null argument,
    /// and the store lookup would throw on a background thread.</para>
    /// </summary>
    private static PlexCredential? PlexSessionFor(RemoteMediaSource? source)
    {
        if (source is not { IsPlex: true })
            return null;

        try
        {
            if (PlexCredentials.Read(source.Id) is not { IsUsable: true } stored)
                return null;

            var credential = new PlexCredential(
                stored.Token, stored.ServerPath, stored.MachineIdentifier, stored.Revision);

            if (!credential.AppliesTo(source.PlexServer))
                return null;

            // The server that answered when the token was configured is still the one the record
            // names, AND it is the same token configuration. The second half is what tells two
            // accounts on one server apart - see the notes above.
            return credential.MatchesRecord(source.PlexMachineIdentifier, source.PlexCredentialRevision)
                ? credential
                : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // A locked credential store is "no token" for this attempt: the source then reports
            // that it needs one rather than becoming unreachable.
            return null;
        }
    }

    /// <summary>
    /// True when one Plex source is in the state "saved, but its token has not been verified
    /// against this build".
    ///
    /// <para><b>Its own sentence, because its own remedy.</b> A source whose token configuration
    /// was saved while the credential write failed, or written by a build that recorded no
    /// revision, is not "offline" and not "the token was refused": nothing is wrong with the
    /// network or the secret, and re-checking the token fixes it. Reporting it as any of the
    /// other two would send the person to look at something that is working.</para>
    /// </summary>
    private static bool PlexNeedsReverification(RemoteMediaSource source) =>
        source.IsPlex && !source.HasPlexCredentialBinding;

    /// <summary>
    /// The sentence a source deserves when <see cref="PlexSessionFor"/> answered null.
    ///
    /// <para><b>Two states, two actions.</b> "There is no token for this server" needs a token
    /// pasted; "the token configuration was saved but never stored" needs the one check that
    /// re-verifies it - and the record's own binding is what tells them apart without a request.
    /// </para>
    /// </summary>
    private static string PlexSessionRefusal(RemoteMediaSource source) =>
        PlexNeedsReverification(source)
            ? AppContext.AppLang.RemoteLibraryPlexReverifyNeeded
            : AppContext.AppLang.RemoteLibraryPlexTokenNeeded;

    /// <summary>
    /// Builds the cards for one Plex section listing: the first level of a browse.
    ///
    /// <para><b>Which library a section is offered to.</b> Decided by the section's own
    /// <c>type</c> - a film section is <c>movie</c>, a television one <c>show</c>, a music library
    /// <c>artist</c>. A section whose type does not map (photos, home videos) is still offered,
    /// because opening it is how the person finds out, and refusing it would hide a library the
    /// account can legitimately see.</para>
    /// </summary>
    private IReadOnlyList<LibraryEntry> BuildPlexSectionEntries(
        RemoteMediaSource source,
        PlexListing listing)
    {
        var entries = new List<LibraryEntry>(listing.Entries.Count);

        var wantAudio = (source.Kinds & RemoteAudioKinds) != RemoteMediaKinds.None;
        var wantVideo = (source.Kinds & RemoteVideoKinds) != RemoteMediaKinds.None;

        foreach (var section in listing.Entries)
        {
            var belongs = section.Kind switch
            {
                PlexMediaKind.Audio => wantAudio,
                PlexMediaKind.Video => wantVideo,
                _ => wantAudio || wantVideo,
            };

            if (!belongs)
                continue;

            var path = PlexLevel.ForSection(section.Id).ToPath(source.Id);

            if (path.Length == 0)
                continue;

            // A section is a place, not a file: it opens, and it claims neither library until it
            // is opened - the same exception every other protocol makes for a collection.
            if (LibraryEntry.FromPlexLevel(
                source.Id,
                source.Name,
                path,
                section.Name,
                isFolder: true,
                isAudio: false,
                isVideo: false,
                duration: null,
                seriesName: string.Empty,
                indexNumber: null) is { } entry)
            {
                PlayChain.Note(
                    "plex",
                    $"section key={section.Id} name='{section.Name}' type={section.LibraryType}");

                entries.Add(entry);
            }
        }

        return entries;
    }

    /// <summary>
    /// Builds the cards for one Plex metadata listing: a section's contents, or an item's
    /// children.
    ///
    /// <para><b>Which library a card is offered to.</b> Decided by the item type the server
    /// reported, not by an extension of a name - a Plex card's path is an identity with no
    /// extension at all. An expandable container (a show, a season, an artist, an album) is
    /// offered to BOTH, because it has not said what is inside it until it is opened.</para>
    ///
    /// <para><b>The two action cards.</b> "Up" comes first when there is somewhere to go, and
    /// "Load more" comes last when the server said there are more elements than this page. Both
    /// are folder-shaped entries and both are routed by their own flags before any path is
    /// treated as a target.</para>
    /// </summary>
    private IReadOnlyList<LibraryEntry> BuildPlexItemEntries(
        RemoteMediaSource source,
        PlexListing listing)
    {
        var entries = new List<LibraryEntry>(listing.Entries.Count + 2);

        var canGoUp = _plexTrails.TryGetValue(source.Id, out var trail) && trail.CanGoUp;

        if (canGoUp)
            entries.Add(LibraryEntry.FromRemoteUp(source.Name, source.Id));

        var wantAudio = (source.Kinds & RemoteAudioKinds) != RemoteMediaKinds.None;
        var wantVideo = (source.Kinds & RemoteVideoKinds) != RemoteMediaKinds.None;

        foreach (var item in listing.Entries)
        {
            var belongs = item.Kind switch
            {
                PlexMediaKind.Audio => wantAudio,
                PlexMediaKind.Video => wantVideo,
                _ => true,
            };

            if (!belongs)
                continue;

            var path = PlexLevel.ForItem(item.Id).ToPath(source.Id);

            if (path.Length == 0)
                continue;

            if (LibraryEntry.FromPlexLevel(
                source.Id,
                source.Name,
                path,
                item.Name,
                item.IsFolder,
                isAudio: item.Kind == PlexMediaKind.Audio,
                isVideo: item.Kind == PlexMediaKind.Video,
                item.Duration,
                item.SeriesName,
                item.IndexNumber) is { } entry)
            {
                PlayChain.Note(
                    "plex",
                    $"card id={item.Id} name='{item.Name}' folder={item.IsFolder} kind={item.Kind}");

                entries.Add(entry);
            }
        }

        if (listing.HasMore)
            entries.Add(LibraryEntry.FromPlexMore(source.Name, source.Id));

        return entries;
    }

    /// <summary>
    /// Opens one card: a Plex level's contents replace that source's cards.
    ///
    /// <para><b>A failure keeps the level that was showing.</b> The trail only moves after the
    /// answer arrived, so a click on something unreadable cannot leave the person in an empty
    /// grid.</para>
    /// </summary>
    private async Task OpenPlexItemAsync(RemoteMediaSource source, LibraryEntry entry)
    {
        if (_tornDown || source.PlexServer is null)
            return;

        if (!PlexLevel.TryFromPath(entry.Path, out var owner, out var level) || owner != source.Id)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                AppContext.AppLang.RemoteLibraryPlexOutOfServer,
                string.Empty);

            return;
        }

        var trail = PlexTrailFor(source.Id);

        // Descended BEFORE the request so the "up" card is correct in the level that is about to
        // replace this one; rolled back if the request fails.
        if (!trail.TryEnter(level))
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                AppContext.AppLang.RemoteLibraryPlexUnreadable,
                string.Empty);

            return;
        }

        await LoadPlexLevelAsync(source, trail, generation: NextPlexGeneration(source.Id));
    }

    /// <summary>Goes up one level, or does nothing when the source is already at its sections.</summary>
    private async Task GoUpPlexAsync(RemoteMediaSource source)
    {
        if (_tornDown || source.PlexServer is null)
            return;

        if (!_plexTrails.TryGetValue(source.Id, out var trail) || !trail.TryLeave())
            return;

        await LoadPlexLevelAsync(source, trail, generation: NextPlexGeneration(source.Id));
    }

    /// <summary>
    /// Asks for the next page of the level showing, and APPENDS it.
    ///
    /// <para><b>The offset is the server's, not the grid's.</b> <see cref="PlexLevelTrail.NextStart"/>
    /// advances by the offset and length the server reported - not by the number of cards drawn.
    /// The parser skips elements whose id the routes cannot take, this method drops elements of a
    /// kind the source is not configured for, and both are invisible to a card count. Advancing by
    /// the card count re-requested items already read, and a level that was mostly filtered out
    /// answered with the same page forever - a "load more" that does nothing.</para>
    ///
    /// <para><b>Three ways out, all of them terminating.</b> A page that returned nothing, a page
    /// whose offset did not advance, and a page whose elements were all already shown each mean
    /// "there is no more": the action card is not re-added, so a click cannot loop.</para>
    ///
    /// <para><b>Exactly one action card survives.</b> Every old "load more" is removed before the
    /// merged list is rebuilt, because the previous one would otherwise sit in the middle of the
    /// level after the appended items.</para>
    /// </summary>
    private async Task LoadMorePlexAsync(RemoteMediaSource source)
    {
        if (_tornDown || source.PlexServer is null)
            return;

        if (!_plexTrails.TryGetValue(source.Id, out var trail) || !trail.HasReadPage)
            return;

        var credential = PlexSessionFor(source);

        if (credential is not { } session)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                PlexSessionRefusal(source),
                string.Empty);

            return;
        }

        var current = _remoteEntries.TryGetValue(source.Id, out var shown) ? shown : [];

        var start = trail.NextStart;

        var generation = NextPlexGeneration(source.Id);

        var listing = await PlexBrowser.ListLevelAsync(
            source, session, session.Token, trail.Current, start, RemoteMediaServerTimeout);

        // A second click, a rescan, a removal or a teardown while the request was in flight: the
        // answer is about a level nobody is looking at any more.
        if (_tornDown
            || generation != _plexBrowseGeneration.GetValueOrDefault(source.Id)
            || !_remoteSources.Any(candidate => candidate.Id == source.Id))
        {
            return;
        }

        if (listing.Status != PlexStatus.Available)
        {
            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForPlex(listing.Status),
                string.Empty);

            return;
        }

        // The kind of card the NEXT page builds follows the kind of request that produced the first
        // one. "Is this level a section" is NOT that question: after entering a section the level is
        // still a section while the page being continued is its contents.
        ApplyPlexPage(source, trail, current, listing, sectionLevel: false);
    }

    /// <summary>
    /// Merges one page into the level and repaints.
    ///
    /// <para>Separated from the request so the merge rules - no duplicate items, one action card,
    /// no card after the last page - can be exercised without a socket.</para>
    /// </summary>
    private void ApplyPlexPage(
        RemoteMediaSource source,
        PlexLevelTrail trail,
        IReadOnlyList<LibraryEntry> current,
        PlexListing listing,
        bool sectionLevel)
    {
        // The server's own offset and page length, before any parsing or filtering: these are the
        // only numbers the next offset may be based on.
        trail.RecordPage(listing.Offset, listing.ServerPageLength);

        var alreadyShown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in current)
        {
            if (!string.IsNullOrEmpty(entry.Path))
                alreadyShown.Add(entry.Path);
        }

        var added = new List<LibraryEntry>();

        foreach (var entry in sectionLevel
            ? BuildPlexSectionEntries(source, listing)
            : BuildPlexItemEntries(source, listing))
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

        // A total the server says is longer, AND something new arrived. The last clause is what
        // stops a server that keeps answering the same items from producing a "load more" that
        // never ends.
        var declined = listing.ServerPageLength <= 0 || added.Count == 0;

        if (listing.HasMore && !declined)
            merged.Add(LibraryEntry.FromPlexMore(source.Name, source.Id));

        _remoteEntries[source.Id] = merged;

        ApplyLibraryFilter();
    }

    /// <summary>One level request, replacing that source's cards on success.</summary>
    private async Task LoadPlexLevelAsync(RemoteMediaSource source, PlexLevelTrail trail, int generation)
    {
        var credential = PlexSessionFor(source);

        if (credential is not { } session)
        {
            // Back where the person was: a failed descend must not leave the trail naming a level
            // whose cards were never shown, or the next "up" press would skip one.
            trail.TryLeave();

            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Error,
                PlexSessionRefusal(source),
                string.Empty);

            return;
        }

        var depthBeforeRequest = trail.Depth;
        var level = trail.Current;

        // Which request this is depends on WHERE THE TRAIL IS. The sections are the trail's zero
        // state and only then: entering a section moves the trail to depth 1 while the level is
        // STILL a section, and that state asks for the section's CONTENTS. Testing "is this level a
        // section" would re-list the sections every time somebody opened one, which looks like a
        // working browse that never goes anywhere.
        var atSections = trail.Depth == 0;

        var listing = atSections
            ? await PlexBrowser.ListSectionsAsync(
                source, session, session.Token, RemoteMediaServerTimeout)
            : await PlexBrowser.ListLevelAsync(
                source, session, session.Token, level, 0, RemoteMediaServerTimeout);

        // A second click, a rescan or a teardown while the request was in flight: the answer is
        // about a level nobody is looking at any more.
        if (_tornDown
            || generation != _plexBrowseGeneration.GetValueOrDefault(source.Id)
            || !_remoteSources.Any(candidate => candidate.Id == source.Id))
        {
            return;
        }

        if (listing.Status != PlexStatus.Available)
        {
            // Put the level back: leaving the person where they were is the only honest answer
            // when the next one cannot be read. The trail is compared against the depth it had
            // when the request went out, so this is correct for a descend AND for a "go up" that
            // overtook another click.
            if (trail.Depth > depthBeforeRequest)
                trail.TryLeave();

            ShowPlaybackInfoBar(
                Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                StatusTextForPlex(listing.Status),
                string.Empty);

            return;
        }

        // Which cards this answer produces follows the SAME question the request did: an answer to
        // "list the sections" builds section cards, and an answer to "list this level" builds item
        // cards even when the level is a section.
        _remoteEntries[source.Id] = atSections
            ? BuildPlexSectionEntries(source, listing)
            : BuildPlexItemEntries(source, listing);

        // The FIRST page of the level is what "load more" continues from: the cursor is the
        // server's own offset and length, and it has to be recorded here or the first "load more"
        // would ask for offset zero again. The sections answer is not a page - it carries no paging
        // fields and the documentation does not describe it as paginated - so it records a zero
        // length, and a "load more" card is therefore never offered at the top of a browse.
        trail.RecordPage(listing.Offset, atSections ? 0 : listing.ServerPageLength);

        ApplyLibraryFilter();
    }

    private int NextPlexGeneration(Guid sourceId)
    {
        _plexBrowseGeneration[sourceId] = ++_plexBrowseTicket;

        return _plexBrowseTicket;
    }

    /// <summary>The sentence for a Plex failure, in the vocabulary the manager uses.</summary>
    private static string StatusTextForPlex(PlexStatus status)
    {
        var lang = AppContext.AppLang;

        return status switch
        {
            PlexStatus.TokenRejected => lang.RemoteLibraryPlexTokenRefused,
            PlexStatus.AccessDenied => lang.RemoteLibraryStatusAccessDenied,
            PlexStatus.TimedOut => lang.RemoteLibraryStatusTimedOut,
            PlexStatus.Maintenance => lang.RemoteLibraryPlexMaintenance,
            PlexStatus.Missing => lang.RemoteLibraryStatusMissing,
            PlexStatus.Malformed => lang.RemoteLibraryPlexUnreadable,
            PlexStatus.Unsupported => lang.RemoteLibraryPlexNoPart,
            PlexStatus.Cancelled => lang.RemoteLibraryStatusUnavailable,
            _ => lang.RemoteLibraryStatusUnavailable,
        };
    }
}
