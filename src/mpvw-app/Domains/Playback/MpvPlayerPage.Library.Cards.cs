using mpv_winui.Infrastructure.Common.Media;

using mpv_winui.Domains.Library;
using mpv_winui.Domains.Library.Remote;
using mpv_winui.Domains.Menu.Scene;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Platform.FileSystem;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Domains.Playback.Controls;
using mpv_winui.Domains.Playlist;
using System;
using System.ComponentModel;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.FileProperties;

// Part of MpvPlayerPage. The partial keyword means the compiler sees one class;
// this file exists so a reader looking for one responsibility opens one file
// instead of scrolling through three thousand lines.
namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// the cards: the grid, the hover overlay, the overflow menu, and the A-Z index rail.
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        /// <summary>
        /// The entry the overflow menu was opened for. Captured because the menu
        /// is a single shared MenuFlyout that outlives the card it points at.
        /// </summary>
        private LibraryEntry? _cardMenuEntry;

        /// <summary>
        /// The card whose overflow button opened the shared menu.
        ///
        /// Held so the menu's Closed event can put that card's overlay away. The
        /// card cannot hear Closed itself - the flyout is shared and lives on the
        /// page - and it will not receive PointerExited either, because the flyout
        /// takes the pointer with it.
        /// </summary>
        private LibraryCard? _cardMenuCard;

        /// <summary>
        /// Jumps to the first group filed under the clicked letter.
        ///
        /// StartBringIntoView rather than a hand-computed offset: the groups live in a
        /// StackPanel inside a ScrollViewer, so the framework already knows how to scroll
        /// a descendant to the top. Doing the arithmetic by hand is how the lyrics scroll
        /// ended up needing its own centring maths for no benefit.
        /// </summary>
        private void IndexRailButton_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not string letter)
            {
                return;
            }

            if (!_groupHeaders.TryGetValue(letter, out var header))
            {
                return;
            }

            header.StartBringIntoView(new BringIntoViewOptions
            {
                // 0.0 pins the heading to the top of the viewport, which is what a jump
                // list means - a ratio in the middle would leave the previous group
                // showing above the one that was clicked.
                VerticalAlignmentRatio = 0.0,
                AnimationDesired = true,
            });
        }

        /// <summary>
        /// The hover wave: the letter under the pointer grows, its neighbours grow less, and the
        /// effect falls off with distance.
        ///
        /// Reported as 字母排序不应出现诡异重叠的按钮，应只显示字母文字，悬浮放大并带波浪式渐变.
        /// The overlap half was measured and did not reproduce -- 27 single-letter buttons at an
        /// even 32 px pitch, no two overlapping -- so this is the missing half.
        ///
        /// The arithmetic lives in <see cref="IndexRailHover"/>, which is pure and unit-tested.
        /// That split is not decoration: no measurement in this repo can see the effect (the
        /// harness never holds the foreground, so hover input never arrives and the handler never
        /// runs), so the shape it produces is the only part that can be asserted at all.
        ///
        /// **Driven from each letter, not from the repeater.** The first version listened on
        /// LibraryIndexRail's own PointerMoved and never fired: an ItemsRepeater with no
        /// Background is not hit testable over its own area, only its children are.
        ///
        /// Layout is untouched on purpose -- RenderTransform and Opacity do not participate in
        /// layout. Animating Width or FontSize would re-measure the rail on every hover and push
        /// the neighbouring letters around, which is precisely the "buttons jumping about" the
        /// report complained about.
        /// </summary>
        private void IndexRailLetter_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is not FrameworkElement hovered)
            {
                return;
            }

            var rail = FindAncestorRepeater(hovered);
            if (rail is null)
            {
                return;
            }

            var count = RailEntryCount(rail);
            var peak = -1;

            for (var i = 0; i < count; i++)
            {
                if (ReferenceEquals(rail.TryGetElement(i), hovered))
                {
                    peak = i;
                    break;
                }
            }

            if (peak < 0)
            {
                return;
            }

            for (var i = 0; i < count; i++)
            {
                if (rail.TryGetElement(i) is FrameworkElement element)
                {
                    ApplyRailHover(element, i - peak);
                }
            }
        }

        private static ItemsRepeater? FindAncestorRepeater(DependencyObject node)
        {
            var current = node;
            while (current is not null)
            {
                if (current is ItemsRepeater repeater)
                {
                    return repeater;
                }

                current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static int RailEntryCount(ItemsRepeater rail) =>
            rail.ItemsSource is System.Collections.IEnumerable source
                ? source.Cast<object>().Count()
                : 0;

        /// <summary>
        /// One letter's share of the wave. <paramref name="strength"/> is 0 at rest and 1 under
        /// the pointer.
        ///
        /// Both properties are written every time rather than only when non-zero, so a letter that
        /// was at the peak returns to rest as the pointer moves away. A one-way setter leaves a
        /// trail of enlarged letters behind the cursor, which is the bug shape this always grows.
        /// </summary>
        private static void ApplyRailHover(FrameworkElement element, double slotsFromPointer)
        {
            var strength = IndexRailHover.StrengthAt(slotsFromPointer);
            var opacity = IndexRailHover.OpacityAt(slotsFromPointer);

            if (element.RenderTransform is not ScaleTransform transform)
            {
                transform = new ScaleTransform();
                element.RenderTransform = transform;
                // About the letter's own centre, not its top-left: scaling from the corner would
                // drag the glyph sideways as it grows.
                element.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            }

            var scale = 1.0 + (IndexRailHover.PeakScale - 1.0) * strength;
            transform.ScaleX = scale;
            transform.ScaleY = scale;

            element.Opacity = opacity;
        }

        /// <summary>
        /// Fills in thumbnails one card at a time, after the grid is already up.
        ///
        /// Serial rather than parallel on purpose: every card is the same disk
        /// and the same shell thumbnail service, and a burst of fifty decodes
        /// at once would make the grid appear instantly and then stutter while
        /// it filled. One at a time, the cards simply arrive.
        /// </summary>
        private async Task LoadThumbnailsAsync(int generation)
        {
            // Walked from the field rather than out of the grid: the video
            // library can be showing the grouped view, whose cards live in
            // per-folder repeaters and not in LibraryGrid.ItemsSource. Both
            // views hold the same LibraryEntry objects, so filling this list
            // fills whichever one is on screen.
            foreach (var entry in _visibleEntries)
            {
                if (generation != _libraryGeneration)
                {
                    return;
                }

                // A card whose file lives on a share gets no thumbnail, and that is a
                // decision rather than an omission: the shell provider would have to
                // open the file over SMB, one round trip per card, with no
                // cancellation and no cap - exactly the uncapped I/O this feature is
                // required to avoid. The fallback glyph is the designed state for a
                // card with no picture (see TryLoadThumbnailAsync), so the SMB grid
                // is a wall of media-kind glyphs and stays responsive while the share
                // is slow. The music tag and video length passes skip the same paths
                // for the same reason.
                if (entry.IsNetworkPath)
                {
                    continue;
                }

                if (entry.Thumbnail is not null)
                {
                    continue;
                }

                if (_libraryThumbnails.TryGetValue(entry.Path, out var cached))
                {
                    entry.SetThumbnail(cached);
                    continue;
                }

                if (_libraryWithoutThumbnail.Contains(entry.Path))
                {
                    continue;
                }

                var image = await TryLoadThumbnailAsync(entry);

                if (image is null)
                {
                    _libraryWithoutThumbnail.Add(entry.Path);
                    PlayChain.Page("thumb", "none for " + System.IO.Path.GetFileName(entry.Path));
                    continue;
                }

                PlayChain.Page("thumb", "got " + image.PixelWidth + "x" + image.PixelHeight
                    + " for " + System.IO.Path.GetFileName(entry.Path));

                _libraryThumbnails[entry.Path] = image;

                if (generation == _libraryGeneration)
                {
                    entry.SetThumbnail(image);

                    // A group's header shows its first track's cover, and that
                    // group was built before this decode finished. Telling every
                    // realised group that its cover may have moved is cheaper than
                    // rebuilding the tree - which is what the tag pass does, and
                    // what loses the scroll position.
                    NotifyGroupCoversFor(entry.Path);
                }
            }
        }

        /// <summary>
        /// Tells the groups whose first track is this path that their cover arrived.
        ///
        /// Only the first track of a group supplies its cover (see
        /// VideoFolderGroup.Cover), so only that one needs to notify. Walking the
        /// groups is cheaper than keeping an index for a handful of them.
        /// </summary>
        private void NotifyGroupCoversFor(string path)
        {
            foreach (var header in _groupHeaders.Values)
            {
                // The headers are ContentPresenters (see BuildMusicTagGroups and
                // BuildVideoFolderGroups), which is what holds the group object.
                if (header is ContentPresenter presenter
                    && presenter.Content is VideoFolderGroup group
                    && group.Items.Count > 0
                    && string.Equals(group.Items[0].Path, path, StringComparison.OrdinalIgnoreCase))
                {
                    group.RaiseCoverChanged();
                }
            }
        }

        /// <summary>
        /// One card's thumbnail.
        ///
        /// Audio first asks the player for the file's embedded picture, because
        /// the shell does not reliably have one. Measured: a music library of
        /// tagged files rendered as a wall of note glyphs, the video grid beside
        /// it full of frames. The shell's provider answers for what Explorer can
        /// preview, and for `.flac` / `.m4a` / `.ogg` it commonly answers with a
        /// type icon rather than the cover -- which the check below then rejects,
        /// correctly, leaving nothing.
        ///
        /// TryGetCoverArtForPath exists for exactly this and was already used by
        /// the album detail page; only the grid was not asking it. It reads the
        /// tags, so it works for a file that is not the one playing.
        ///
        /// Video still goes to the shell: a frame from the middle of the file is
        /// the right thumbnail for a video, and mpv would have to decode one.
        ///
        /// Returns null - never throws - when there is no thumbnail to be had.
        /// Null is a designed outcome: the card falls back to the media-kind
        /// icon, which is what a poster-less row should look like anyway.
        /// </summary>
        private async Task<BitmapImage?> TryLoadThumbnailAsync(LibraryEntry entry)
        {
            if (!entry.IsVideo && await TryLoadEmbeddedCoverAsync(entry) is { } cover)
            {
                return cover;
            }

            try
            {
                var file = await StorageFile.GetFileFromPathAsync(entry.Path);

                var mode = entry.IsVideo ? ThumbnailMode.VideosView : ThumbnailMode.MusicView;
                using var thumbnail = await file.GetThumbnailAsync(
                    mode, LibraryThumbnailSize, ThumbnailOptions.UseCurrentScale);

                // The shell answers with a generic type icon when it has no real
                // frame for the file. That icon is another app's idea of what a
                // video looks like, drawn at a size picked for Explorer, and
                // taking it would replace a correct Fluent icon with a wrong
                // one.
                if (thumbnail is null || thumbnail.Type != ThumbnailType.Image)
                {
                    return null;
                }

                var bitmap = new BitmapImage();
                await bitmap.SetSourceAsync(thumbnail);
                return bitmap;
            }
            catch (Exception)
            {
                // Missing file, no provider, unsupported container, a drive that
                // went away mid-scan. All of them mean the same thing here.
                return null;
            }
        }

        /// <summary>
        /// An audio file's embedded cover art, or null when it has none.
        ///
        /// The native getter does the tag parsing; this only turns the stream
        /// into something a card can show. Decoding is capped by the card size,
        /// so a 3000px sleeve does not cost 36 MB of bitmap per row.
        /// </summary>
        private async Task<BitmapImage?> TryLoadEmbeddedCoverAsync(LibraryEntry entry)
        {
            if (_mediaPlayer is null)
            {
                return null;
            }

            try
            {
                if (!_mediaPlayer.TryGetCoverArtForPath(entry.Path, out var stream) || stream is null)
                {
                    return null;
                }

                using (stream)
                {
                    // Physical pixels, matching what the shell path above asks
                    // for (LibraryThumbnailSize is the same 256 the shell call
                    // uses). Logical would shrink the decode at high DPI and then
                    // have the Image scale it back up, which is the softer of the
                    // two results for the same memory.
                    var bitmap = new BitmapImage
                    {
                        DecodePixelWidth = (int)LibraryThumbnailSize,
                        DecodePixelType = DecodePixelType.Physical,
                    };

                    await bitmap.SetSourceAsync(stream);
                    return bitmap;
                }
            }
            catch (Exception ex)
            {
                // A corrupt tag, an unsupported picture format, a file that
                // vanished. All of them mean "no cover", never "fail the grid".
                _logger.Debug(ex, "cover art unreadable: {0}", entry.Path);
                return null;
            }
        }

        /// <summary>
        /// Opens the file a card stands for.
        ///
        /// Kept as the click handler's entry point so the card control can stay
        /// ignorant of what a click means: on the Albums tab it opens the album,
        /// in selection mode it ticks, otherwise it plays.
        /// </summary>
        private void HandleCardActivation(LibraryEntry entry)
        {
            // In selection mode a click ticks rather than plays: the card's tick box is
            // an indicator, so the whole card is the hit target. Checked first, so a
            // tick cannot be mistaken for a play request on the Albums tab.
            if (_selectionMode)
            {
                ToggleEntryOnCurrentPage(entry);

                UpdateSelectionBar();

                return;
            }

            // A folder card opens the folder. Checked before every other branch: its
            // entry is a synthetic one, so any later branch would act on a path that is
            // a directory - the album branch would try to open an album named after a
            // folder, and the default would hand a directory to the player.
            if (entry.IsFolderEntry)
            {
                // The "more" card first of all: it names no path and no target, so it has to
                // be claimed before any branch that would look for one. A second press while
                // a page is in flight is harmless - the level request is idempotent and the
                // generation check drops the stale answer.
                if (entry.RemoteMore)
                {
                    if (SourceById(entry.RemoteSourceId) is { IsJellyfin: true } moreSource)
                        LoadMoreJellyfinAsync(moreSource).FireAndForget(OnException);
                    else if (SourceById(entry.RemoteSourceId) is { IsEmby: true } moreEmby)
                        LoadMoreEmbyAsync(moreEmby).FireAndForget(OnException);
                    else if (SourceById(entry.RemoteSourceId) is { IsPlex: true } morePlex)
                        LoadMorePlexAsync(morePlex).FireAndForget(OnException);

                    return;
                }

                // The "up" card next: it has no path, so reaching for the source that
                // owns a path would find nothing and the click would do nothing at all.
                // Routed by the id it carries, not by its display name - two sources may
                // share a name, and the manager refuses duplicate ROOTS, not names.
                if (entry.RemoteUp)
                {
                    if (SourceById(entry.RemoteSourceId) is { IsWebDav: true } upSource)
                        GoUpWebDavCollectionAsync(upSource).FireAndForget(OnException);
                    else if (SourceById(entry.RemoteSourceId) is { IsJellyfin: true } upJellyfin)
                        GoUpJellyfinAsync(upJellyfin).FireAndForget(OnException);
                    else if (SourceById(entry.RemoteSourceId) is { IsEmby: true } upEmby)
                        GoUpEmbyAsync(upEmby).FireAndForget(OnException);
                    else if (SourceById(entry.RemoteSourceId) is { IsPlex: true } upPlex)
                        GoUpPlexAsync(upPlex).FireAndForget(OnException);

                    return;
                }

                // A media-server item that is a folder: one more listing, requested here
                // because the person asked, and its children replace this level's.
                if (SourceForEntry(entry) is { IsJellyfin: true } jellyfinSource)
                {
                    OpenJellyfinItemAsync(jellyfinSource, entry).FireAndForget(OnException);

                    return;
                }

                if (SourceForEntry(entry) is { IsEmby: true } embySource)
                {
                    OpenEmbyItemAsync(embySource, entry).FireAndForget(OnException);

                    return;
                }

                if (SourceForEntry(entry) is { IsPlex: true } plexSource)
                {
                    OpenPlexItemAsync(plexSource, entry).FireAndForget(OnException);

                    return;
                }

                // A WebDAV collection is a folder that lives somewhere else: opening it
                // is one more PROPFIND, requested here because the person asked, and
                // its children replace this level's. A local or share folder is a view
                // over paths already in the library.
                if (SourceForEntry(entry) is { IsWebDav: true } davSource)
                {
                    OpenWebDavCollectionAsync(davSource, entry).FireAndForget(OnException);

                    return;
                }

                EnterFolder(entry.Path);

                return;
            }

            // On the Artists tab a card stands for a person: clicking it opens their
            // page, one level in, where their albums are. Checked BEFORE the album
            // branch because a tile is also square (IsAlbum is true for it), and the
            // album branch would otherwise open the carrier track's album instead.
            //
            // An empty artist is the "unknown artist" bucket - one tile like any other,
            // and it opens like one.
            if (_librarySection == LibrarySectionMusic && _musicGrouping == MusicGrouping.Artists)
            {
                OpenArtist(entry.Artist);

                return;
            }

            // On the Albums tab a card stands for its album, not for one track:
            // clicking it opens the album, which is what the reference player does
            // and what makes the tab more than a differently-sorted list.
            if (_librarySection == LibrarySectionMusic && _musicGrouping == MusicGrouping.Albums)
            {
                OpenAlbum(string.IsNullOrWhiteSpace(entry.Album)
                    ? AppContext.AppLang.LibraryUnknownAlbum
                    : entry.Album);

                return;
            }

            PlayLibraryEntry(entry);
        }

        /// <summary>
        /// Opens a card's file. The card click and the overlay's Play button are
        /// the same action, so they share this one path rather than drifting.
        /// </summary>
        private void PlayLibraryEntry(LibraryEntry entry)
        {
            MarkNowPlaying(entry);

            // Ask for the video surface BEFORE the load, every time.
            //
            // This is the fix for "play a video, press back, click another video,
            // and the playing page does not come back". FileStarted keeps the
            // library up when <see cref="_withdrewToLibrary"/> is set, which is
            // right for an auto-advance during browsing - but a card click is not
            // an advance, it is the user saying "show me this file". Without this
            // flag the second click was treated as a track change inside the
            // withdrawn session, so the video loaded behind a library that never
            // went away.
            //
            // Every other way of opening a file already sets it (the open menu,
            // a drop, a URL, a folder); the card was the one path that did not,
            // which is why the defect only ever appeared after pressing back.
            ShowVideoForNextOpen();

            // A WebDAV file goes through the same entry as everything else: the
            // difference is only which URL mpv is given (see
            // PlayRemoteUrlAsync). A share's path is handed over unchanged.
            var source = RemoteSourceFor(entry.Path);

            if (source is not null && source.IsWebDav)
            {
                PlayRemoteUrlAsync(entry.Path, source).FireAndForget(OnException);

                return;
            }

            // A Jellyfin item is played from the same entry point as every other card; what
            // differs is that the URL has to be resolved by the server first, and that the
            // session token may not go to mpv (see PlayJellyfinItemAsync).
            if (source is not null && source.IsJellyfin)
            {
                PlayJellyfinItemAsync(entry, source).FireAndForget(OnException);

                return;
            }

            // And an Emby item the same way, on its own client: the token is minted by a
            // different server, presented in a different header, and revoked somewhere else.
            if (source is not null && source.IsEmby)
            {
                PlayEmbyItemAsync(entry, source).FireAndForget(OnException);

                return;
            }

            // A Plex item the same way again: its token is presented as X-Plex-Token, and the
            // stream URL is the library part the server named rather than a path on its disk.
            if (source is not null && source.IsPlex)
            {
                PlayPlexItemAsync(entry, source).FireAndForget(OnException);

                return;
            }

            _mediaPlayer.OpenAsync(new FileItem(entry.Path)).FireAndForget(OnException);
        }

        /// <summary>
        /// The configured source that claims one path, or null for a local file.
        ///
        /// <para>Asked of the cache, which already answers "which source owns this
        /// path" for the filter and for the aggregate - and answers it with the most
        /// specific root, which is the same rule the cards were built by.</para>
        /// </summary>
        private RemoteMediaSource? RemoteSourceFor(string? path)
        {
            if (string.IsNullOrEmpty(path) || _remoteSources.Count == 0)
            {
                return null;
            }

            var id = _remoteCache.SourceOf(path);

            return id is null ? null : SourceById(id.Value);
        }

        /// <summary>
        /// The source an entry names, or - for an entry built before the id was carried -
        /// the one whose root claims its path. Never the one whose NAME matches: two
        /// sources may share a name, and a click that guessed would sometimes open the
        /// other one with the other one's credential.
        /// </summary>
        private RemoteMediaSource? SourceForEntry(LibraryEntry entry) =>
            SourceById(entry.RemoteSourceId) ?? RemoteSourceFor(entry.Path);

        /// <summary>One configured source by id, or null.</summary>
        private RemoteMediaSource? SourceById(Guid id)
        {
            if (id == Guid.Empty)
            {
                return null;
            }

            foreach (var source in _remoteSources)
            {
                if (source.Id == id)
                {
                    return source;
                }
            }

            return null;
        }

        /// <summary>
        /// Moves the playing marker to one entry, clearing it from the last.
        ///
        /// Exactly one card may carry it, so this is a sweep rather than a single
        /// assignment: a previous entry is not remembered on purpose, because the
        /// list is the authority on what is in it and an index would go stale on
        /// the first filter change. The lists are small - a library section, not
        /// the whole disk - so the sweep is cheaper than tracking is correct.
        ///
        /// The card watches IsNowPlaying, so the stripe appears without a rebuild;
        /// LoadMusicTagsAsync carries the flag across when it DOES rebuild.
        /// </summary>
        private void MarkNowPlaying(LibraryEntry playing)
        {
            foreach (var candidate in _libraryAll)
            {
                if (!ReferenceEquals(candidate, playing) && candidate.IsNowPlaying)
                {
                    candidate.SetNowPlaying(false);
                }
            }

            // The network half sweeps too, and for the same reason exactly one card
            // may carry the stripe. Wired here rather than at the call sites because
            // "which list is the file in" is the caller's question and "only one
            // stripe" is this method's.
            foreach (var entries in _remoteEntries.Values)
            {
                foreach (var candidate in entries)
                {
                    if (!ReferenceEquals(candidate, playing) && candidate.IsNowPlaying)
                    {
                        candidate.SetNowPlaying(false);
                    }
                }
            }

            playing.SetNowPlaying(true);
        }













        /// <summary>The card body was clicked.</summary>
        private void Card_Tapped(object? sender, EventArgs e)
        {
            if (sender is not LibraryCard { Entry: { } entry })
            {
                return;
            }

            HandleCardActivation(entry);
        }

        /// <summary>
        /// The card's tick box was clicked: the way into selection mode.
        ///
        /// The card does not decide this. The tick lives on the entry and the mode is
        /// the count of ticks (see UpdateSelectionBar), so the page flips the entry and
        /// then recomputes: that one call puts the bar up, tells every card to show its
        /// box, and - on the way back down - hides both again when the last tick goes.
        ///
        /// No play and no open ride along: the tick box is a Button inside the card's
        /// root Button, and WinUI's inner ButtonBase consumes the pointer press and
        /// release, so the root raises no Click for this gesture. Verified by hand,
        /// see LibraryCard.SelectionBox_Click.
        /// </summary>
        private void Card_SelectionRequested(object? sender, EventArgs e)
        {
            if (sender is not LibraryCard { Entry: { } entry })
            {
                return;
            }

            ToggleEntryOnCurrentPage(entry);

            UpdateSelectionBar();
        }

        /// <summary>The hover layer's play button was clicked.</summary>
        private void Card_PlayRequested(object? sender, EventArgs e)
        {
            if (sender is LibraryCard { Entry: { } entry })
            {
                PlayLibraryEntry(entry);
            }
        }

        /// <summary>The hover layer's overflow button was clicked.</summary>
        private void Card_MoreRequested(object? sender, EventArgs e)
        {
            if (sender is not LibraryCard { Entry: { } entry } card)
            {
                return;
            }

            _cardMenuEntry = entry;

            ShowCardContextMenu(card, entry);
            _cardMenuCard = card;
        }

        /// <summary>
        /// The card was right-clicked. Same menu as the overflow disc, opened
        /// where the pointer is.
        ///
        /// <para>The position is the reason this is not just a second call to
        /// <see cref="Card_MoreRequested"/>: a right-click means "the thing under
        /// the cursor", so a menu placed at the anchor's default spot would jump
        /// across the card. The overflow disc keeps the default placement, which
        /// is right for a button that has a fixed affordance.</para>
        /// </summary>
        private void Card_ContextMenuRequested(object? sender, CardContextRequestedEventArgs e)
        {
            if (sender is not LibraryCard { Entry: { } entry } card)
            {
                return;
            }

            _cardMenuEntry = entry;

            // The overlay stays down: a right-click never raised it, and the
            // menu's Closed handler would otherwise put away an overlay that was
            // never shown, fading a card that is not under the pointer.
            ShowCardContextMenu(card, entry, e.Position);
        }

        /// <summary>
        /// The overlay's overflow button: enables the items that need the file
        /// to exist, records which entry the menu is for, and shows the shared
        /// menu against this button.
        /// </summary>
        /// <summary>
        /// The shared menu closed: the card that opened it puts its overlay away.
        ///
        /// A flyout takes the pointer with it, so the card never receives its own
        /// PointerExited and the overlay would otherwise stay up behind the menu.
        /// </summary>
        private void CardMenu_Closed(object? sender, object e)
        {
            _cardMenuCard?.HideOverlayForMenu();
            _cardMenuCard = null;
        }

        private void ShowCardContextMenu(
            FrameworkElement anchor,
            LibraryEntry entry,
            Windows.Foundation.Point? position = null)
        {
            // The card menu is a scene menu now: configured in
            // Menus\menus.scenes.json instead of authored in XAML. The menu
            // object stays the page's own (Resources["LibraryCardContextMenu"])
            // so its Closed handler and the overlay teardown it does are
            // unchanged; only its contents come from the configuration.
            if (Resources["LibraryCardContextMenu"] is MenuFlyout cardMenu)
            {
                ShowSceneMenu(
                    SceneKind.LibraryCard,
                    cardMenu,
                    anchor,
                    position,
                    registerActions: () => RegisterLibrarySceneActions(entry),
                    state: node => CardSceneState(node, entry));
            }
        }

        /// <summary>
        /// What this card allows.
        ///
        /// <para>The rules are the ones the old XAML build applied by hand, kept
        /// where they were: the three entries that open the file need it to
        /// exist; copying a path or a title does not. The song submenu is
        /// hidden — not disabled — for anything that is not a local audio file,
        /// because a submenu whose every line is grey is a worse answer than no
        /// submenu.</para>
        /// </summary>
        private SceneItemState CardSceneState(SceneMenuNode node, LibraryEntry entry)
        {
            var lang = AppContext.AppLang;
            var folder = entry.IsFolderEntry;
            var missing = entry.IsMissing;
            var synthetic = entry.RemoteUp || entry.RemoteMore;
            var audio = !folder && MediaKinds.IsAudio(entry.Path);
            var remoteSource = entry.IsRemoteSource;
            var network = entry.IsNetworkPath;
            var localFolder = folder && !remoteSource && !network && !synthetic;
            var musicSection = _librarySection == LibrarySectionMusic;

            switch (node.Action)
            {
                case "library-play":
                case "library-add-to-queue":
                    return folder && !localFolder ? SceneItemState.Hide
                        : missing ? SceneItemState.Disabled(lang.SceneMenuMissingFile)
                        : SceneItemState.Shown;

                case "library-select":
                    return synthetic ? SceneItemState.Hide
                        : entry.IsSelected ? SceneItemState.Disabled()
                        : SceneItemState.Shown;

                case "library-copy-title":
                    return SceneItemState.Shown;

                case "library-copy-path":
                    return string.IsNullOrWhiteSpace(entry.Path)
                        ? SceneItemState.Disabled(lang.SceneMenuUnavailable)
                        : SceneItemState.Shown;

                case "library-media-info":
                case "library-open-location":
                    return folder || remoteSource || network
                        ? SceneItemState.Hide
                        : missing ? SceneItemState.Disabled(lang.SceneMenuMissingFile)
                        : SceneItemState.Shown;

                case "library-open-folder":
                    return folder && !synthetic
                        ? SceneItemState.Shown
                        : SceneItemState.Hide;

                case "library-refresh-folder":
                    return localFolder
                        ? SceneItemState.Shown
                        : SceneItemState.Hide;

                case "library-refresh-remote":
                    return remoteSource && !synthetic
                        ? SceneItemState.Shown
                        : SceneItemState.Hide;

                case "library-open-album":
                case "library-open-artist":
                    return musicSection && audio && !missing && !synthetic
                        ? SceneItemState.Shown
                        : SceneItemState.Hide;

                default:
                    break;
            }

            // These two submenus have no action of their own. Their children
            // still apply per action above; hide the parent only when the
            // object cannot supply any useful child at all.
            switch (node.Id)
            {
                case "add-to":
                    return string.IsNullOrWhiteSpace(entry.Path)
                        ? SceneItemState.Hide
                        : missing ? SceneItemState.Disabled(lang.SceneMenuMissingFile)
                        : SceneItemState.Shown;

                case "song-actions":
                    return audio && !missing && !synthetic
                        ? SceneItemState.Shown
                        : SceneItemState.Hide;
            }

            if (node.Action is not null && node.Action.StartsWith("song-", StringComparison.Ordinal))
            {
                var song = new SongActionTarget(
                    entry.Path, entry.Title, entry.Artist, entry.Album,
                    entry.Duration?.TotalSeconds ?? 0, SongLyricTrack.Open(entry.Path));
                return SongSceneState(node, song);
            }

            return SceneItemState.Shown;
        }

        /// <summary>
        /// The poster cards arriving, staggered so the grid reads as filling in
        /// rather than blinking on.
        ///
        /// This is the same behaviour the settings list uses, with the same
        /// distance, curve, duration and stagger - the two surfaces are meant to
        /// look like one product, and that only holds while both call this one
        /// name.
        /// </summary>
        private void LibraryGrid_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
        {
            // One assignment, no name search. The card is a typed control now, so
            // a part that stops existing fails the build instead of quietly
            // never painting: FindDescendant(card, "AlbumCardCoverImage") had no
            // link to the markup, so a rename broke only the picture.
            //
            // SetEntry is also where the overlay is reset and the entry's own
            // subscription is moved, because both are per-entry state on a
            // recycled element - the card cannot know when it is being reused.
            if (args.Element is LibraryCard card
                && sender.ItemsSourceView is { } view
                && args.Index >= 0 && args.Index < view.Count
                && view.GetAt(args.Index) is LibraryEntry entry)
            {
                // From the ENTRY, not the section. The home page now carries both
                // kinds side by side, so a section-level answer is wrong there: it
                // said "not the music section" for a track and gave the card a 16:9
                // tile. Measured as a 298x168 cover where a square was expected.
                //
                // A tile on the artists tab is a person, not a file: circular, always
                // wearing the person glyph, with no discs or tick box. That identity is
                // set on the CARD and never on the entry - the same entry instances are
                // also handed to the songs grid and the home bands, so a flag on the
                // entry would follow one track into those surfaces and turn it into an
                // unplayable circle.
                //
                // IsArtist goes FIRST: it decides the cover branch and the clip, and
                // SetEntry paints both from whatever it says at that moment.
                var isArtistTile = _librarySection == LibrarySectionMusic
                    && _musicGrouping == MusicGrouping.Artists;

                // A folder card is a place, not a file. The flag rides on the entry
                // because entries are what the repeater holds; it is only ever set by
                // LibraryEntry.FromFolder, so a real file cannot claim it.
                var isFolderCard = entry.IsFolderEntry;

                card.IsFolder = isFolderCard;

                card.IsArtist = isArtistTile;

                card.IsAlbum = isArtistTile || (!entry.IsVideo && MediaKinds.IsAudio(entry.Path));

                card.SetEntry(entry, ResolveCover(entry), insetActionHover: _librarySection == LibrarySectionHome);

                // The Albums tab's card stands for an album, not for the track that
                // happens to carry it. SetEntry has just painted the file name and the
                // length, so the caption is overwritten AFTER it - the same order the
                // artist page's album grid uses, and for the same reason: SetEntry
                // rewrites both lines on every prepare, so a caption written first would
                // be replaced the moment the element was recycled.
                //
                // The carrier's own entry is unchanged: OpenAlbum re-derives the album's
                // real track list from the library, so nothing downstream believes this
                // card is one track.
                if (_librarySection == LibrarySectionMusic && _musicGrouping == MusicGrouping.Albums)
                {
                    card.SetAlbumCaption(
                        string.IsNullOrWhiteSpace(entry.Album)
                            ? AppContext.AppLang.LibraryUnknownAlbum
                            : entry.Album,
                        string.IsNullOrWhiteSpace(entry.Artist) && string.IsNullOrWhiteSpace(entry.AlbumArtistText)
                            ? AppContext.AppLang.LibraryUnknownArtist
                            : (string.IsNullOrWhiteSpace(entry.Artist) ? entry.AlbumArtistText : entry.Artist));
                }

                card.CardTapped -= Card_Tapped;
                card.CardTapped += Card_Tapped;
                card.PlayRequested -= Card_PlayRequested;
                card.PlayRequested += Card_PlayRequested;
                card.MoreRequested -= Card_MoreRequested;
                card.MoreRequested += Card_MoreRequested;

                // Subscribe with the same care: the card is recycled, so a bare
                // += would stack one more handler per prep and open the menu
                // twice on the second visit to a card.
                card.ContextMenuRequested -= Card_ContextMenuRequested;
                card.ContextMenuRequested += Card_ContextMenuRequested;

                // Unsubscribe first, ALWAYS. The element is RECYCLED: the same
                // LibraryCard instance is prepared again for a different index, so a
                // bare += adds a second copy of the same handler each time it comes
                // back. The card would then raise SelectionRequested twice per click
                // and the tick would flip straight back off - a click that visibly
                // does nothing, on the one affordance this whole path exists for.
                card.SelectionRequested -= Card_SelectionRequested;
                card.SelectionRequested += Card_SelectionRequested;
            }

            var delay = TimeSpan.FromMilliseconds(Math.Min(args.Index, 8) * 20);
            MotionBehaviors.PosterEnter(args.Element, delay: delay);
        }

        /// <summary>
        /// The cover for an entry, cache first.
        ///
        /// Cache FIRST, entry second. A recycled card is prepared before the item it
        /// is being pointed at has had its Thumbnail filled, so entry.Thumbnail is
        /// routinely null for a card whose picture is already decoded and cached --
        /// measured in the log as "found=SongCardCoverImage thumb=null" repeating while
        /// a "thumb=present" line sat between them. Reading the cache first is what
        /// makes the cover survive recycling.
        /// </summary>
        private ImageSource? ResolveCover(LibraryEntry entry)
        {
            if (entry.Thumbnail is { } own)
            {
                return own;
            }

            return _libraryThumbnails.TryGetValue(entry.Path, out var cached) ? cached : null;
        }



    }
}
