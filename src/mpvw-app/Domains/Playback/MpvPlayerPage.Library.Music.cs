using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Domains.Playback.Cards;
using mpv_winui.Domains.Playback.Controls;

using mpv_winui.Domains.Library;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Lexicon.Language;
using mpv_winui.Domains.SettingsModel;
using mpv_winui.Platform.FileSystem;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Domains.Playlist;
using System;
using System.Globalization;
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
    /// the music library: its three groupings, the album page, and the tags behind both.
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        /// <summary>
        /// The genre dropdown's caption, its accessible name, and its items.
        ///
        /// <para>The items are rebuilt rather than declared because the vocabulary comes
        /// from the tracks that happen to be loaded: a genre that no file uses cannot be
        /// offered, and caching the list would keep offering one after its last file was
        /// removed.</para>
        /// </summary>
        private void ApplyGenreStrings()
        {
            var lang = AppContext.AppLang;

            AutomationProperties.SetName(MusicGenreButton, lang.LibraryColumnGenre);

            ToolTipService.SetToolTip(MusicGenreButton, lang.LibraryColumnGenre);

            // Two runs, two inks - same rule as the sort's caption: the label in ordinary
            // text, the chosen value in the accent colour, with the full-width colon closing
            // the label.
            MusicGenreLabel.Text = $"{lang.LibraryColumnGenre}\uff1a";

            MusicGenreText.Text = CurrentGenreLabel();

            if (MusicGenreButton.Flyout is not MenuFlyout menu)
            {
                return;
            }

            menu.Items.Clear();

            menu.Items.Add(GenreItem(lang.LibraryGenreAll, "all", _musicGenre.Kind == MusicGenreKind.All));

            foreach (var name in _musicGenreVocabulary)
            {
                var chosen = _musicGenre.Kind == MusicGenreKind.Named
                    && string.Equals(_musicGenre.Name, name, StringComparison.OrdinalIgnoreCase);

                menu.Items.Add(GenreItem(name, "genre:" + name, chosen));
            }

            // Unknown LAST: it is the fallback bucket, not the most important genre,
            // and a list that opens on "unknown" reads as if it were a real tag.
            menu.Items.Add(GenreItem(lang.LibraryUnknownGenre, "unknown", _musicGenre.Kind == MusicGenreKind.Unknown));
        }

        /// <summary>One ticked-able entry in the genre menu.</summary>
        private RadioMenuFlyoutItem GenreItem(string text, string tag, bool chosen)
        {
            var item = new RadioMenuFlyoutItem
            {
                Text = text,
                Tag = tag,
                GroupName = "MusicGenre",
                IsChecked = chosen,

                // The same template the sort menu wears: a chosen genre gets the
                // accent bar and accent ink, not a tick.
                Style = (Style)Resources["MpvCheckedMenuFlyoutItemStyle"],
            };

            item.Click += MusicGenre_Click;

            return item;
        }

        /// <summary>What the dropdown shows for the current choice.</summary>
        private string CurrentGenreLabel() => _musicGenre.Kind switch
        {
            MusicGenreKind.All => AppContext.AppLang.LibraryGenreAll,
            MusicGenreKind.Unknown => AppContext.AppLang.LibraryUnknownGenre,
            _ => _musicGenre.Name,
        };

        /// <summary>
        /// Rebuilds the genre menu each time it opens.
        ///
        /// <para>The vocabulary is filled by the library load, which finishes long after
        /// this page is constructed. Building the menu once at startup left it holding
        /// only the two fixed entries for the whole session - the genres arrived in the
        /// field and never reached the flyout. Rebuilding on open is also what makes a
        /// language change and a re-scan show up without a second code path.</para>
        /// </summary>
        private void MusicGenre_Opening(object sender, object e) => ApplyGenreStrings();

        private void MusicGenre_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioMenuFlyoutItem { Tag: string tag })
            {
                return;
            }

            _musicGenre = tag switch
            {
                "all" => MusicGenreSelection.All,
                "unknown" => MusicGenreSelection.Unknown,
                _ when tag.StartsWith("genre:", StringComparison.Ordinal)
                    => MusicGenreSelection.Named(tag["genre:".Length..]),
                _ => MusicGenreSelection.All,
            };

            ApplyGenreStrings();

            if (_libraryLoaded)
            {
                ApplyLibraryFilter();
            }
        }
        private void MusicTabSongs_Checked(object sender, RoutedEventArgs e) =>
            SetMusicGrouping(MusicGrouping.Songs);

        private void MusicTabAlbums_Checked(object sender, RoutedEventArgs e) =>
            SetMusicGrouping(MusicGrouping.Albums);

        private void MusicTabArtists_Checked(object sender, RoutedEventArgs e) =>
            SetMusicGrouping(MusicGrouping.Artists);

        private MusicGrouping _musicGrouping = MusicGrouping.Songs;

        /// <summary>
        /// The genre the dropdown is filtering to.
        ///
        /// <para>Session-only, and deliberately not persisted: a genre picked here is a
        /// look at the library right now, not a preference, and restoring it on the next
        /// launch would leave the user staring at a filtered library with no memory of
        /// having filtered it.</para>
        /// </summary>
        private MusicGenreSelection _musicGenre = MusicGenreSelection.All;

        /// <summary>
        /// Every genre name the loaded tracks use, sorted, for the dropdown.
        ///
        /// <para>Filled from the library BEFORE the genre filter is applied (spec 8.3.11).
        /// Taken after that filter, the entry the user just chose would vanish from the
        /// menu on the next reload: the button would still name it while the menu had
        /// nothing to tick.</para>
        /// </summary>
        private IReadOnlyList<string> _musicGenreVocabulary = [];

        private void SetMusicGrouping(MusicGrouping grouping)
        {
            if (_musicGrouping == grouping)
            {
                return;
            }

            _musicGrouping = grouping;

            // The grouping is part of the toolbar row's predicate - the artists tab
            // keeps no row - and ApplySectionHeader is where that predicate is
            // assigned, so switching tabs has to go through it. Before the load
            // guard on purpose: the three tabs are clickable before the first list
            // arrives, and a row that waits for the load would stay wrong until the
            // next section switch.
            ApplySectionHeader();

            if (_libraryLoaded)
            {
                ApplyLibraryFilter();
            }
        }

        private void AlbumBack_Click(object sender, RoutedEventArgs e) => CloseAlbum();

        /// <summary>The album's tracks, in table order, replacing the queue.</summary>
        private void AlbumPlayAll_Click(object sender, RoutedEventArgs e) => PlayAlbum(shuffle: false);

        /// <summary>
        /// The album's tracks in a shuffled order.
        ///
        /// Shuffled here rather than by mpv's shuffle property: this is a one-shot
        /// request to play this album in another order, and leaving mpv shuffling
        /// afterwards would silently change what "next" means for the rest of the
        /// session.
        /// </summary>
        private void AlbumShuffle_Click(object sender, RoutedEventArgs e) => PlayAlbum(shuffle: true);

        private void PlayAlbum(bool shuffle)
        {
            var paths = _albumTracks
                .Where(t => !t.IsMissing)
                .Select(t => t.Path)
                .ToList();

            if (paths.Count == 0)
            {
                return;
            }

            if (shuffle)
            {
                // Fisher-Yates with the shared Random: a single pass over the list
                // rather than OrderBy(random), which is both slower and biased.
                for (var i = paths.Count - 1; i > 0; i--)
                {
                    var j = Random.Shared.Next(i + 1);
                    (paths[i], paths[j]) = (paths[j], paths[i]);
                }
            }

            PlayFiles(paths, OpenMode.Replace).FireAndForget(OnException);
        }

        /// <summary>
        /// "Add to": appends the album to whatever is already queued.
        /// </summary>
        private void AlbumAddTo_Click(object sender, RoutedEventArgs e)
        {
            var paths = _albumTracks
                .Where(t => !t.IsMissing)
                .Select(t => t.Path)
                .ToList();

            if (paths.Count == 0)
            {
                return;
            }

            PlayFiles(paths, OpenMode.Append).FireAndForget(OnException);
        }

        /// <summary>
        /// The album currently shown, and the artist it was opened from.
        ///
        /// <para><b>Why the artist is part of the key.</b> The album page used to be
        /// identified by the album's name alone, and it filtered the library by that
        /// name alone. Two artists each having a "Greatest Hits" is ordinary, and both
        /// of their tracks landed on one page. From the artist page the album is a
        /// pair, so the pair is what gets remembered.</para>
        ///
        /// <para><b>Null means "opened from the Albums tab".</b> That tab groups by
        /// album name, so it has no artist to narrow by and must keep showing the
        /// whole album - the same page it showed before this existed.</para>
        ///
        /// <para>A tuple rather than a nullable record: it is a value type, so it can
        /// never be null, which is why <see cref="_albumOpened"/> carries the "is the
        /// page up at all" answer that the old <c>string?</c> used to carry.</para>
        /// </summary>
        private (string Album, string? Artist) _openAlbum;

        /// <summary>
        /// Whether the album page is up. The tuple cannot answer that by itself.
        /// </summary>
        private bool _albumOpened;

        /// <summary>
        /// The open artist, kept as the parent when one of their albums is open.
        /// </summary>
        private string? _openArtist;

        /// <summary>
        /// The entries of the open album, in playing order.
        ///
        /// Kept as a list rather than re-derived on every action: "play all" and
        /// "add to" must act on exactly what the table shows.
        /// </summary>
        private List<LibraryEntry> _albumTracks = [];

        /// <summary>
        /// Shows one album: its cover, its identity and its tracks.
        ///
        /// Called from a card click while the Albums tab is up, and from a card click
        /// on the artist page. The tracks are the library's own entries filtered by the
        /// same album key the grid grouped on, so the table cannot disagree with the
        /// cards behind it.
        /// </summary>
        private void OpenAlbum(string album) => OpenAlbum(album, artist: null);

        /// <summary>
        /// Shows one album, optionally narrowed to one artist.
        ///
        /// <paramref name="artist"/> null is the Albums tab: group by name, show the
        /// whole album. Non-null is the artist page, where the album was grouped inside
        /// that artist and a same-named album by someone else must not join it.
        ///
        /// An empty string is a REAL artist here - the "unknown artist" bucket - so the
        /// test is <c>is null</c>, never <c>IsNullOrWhiteSpace</c>.
        /// </summary>
        private void OpenAlbum(string album, string? artist)
        {
            _openAlbum = (album, artist);

            _albumOpened = true;

            _albumTracks = _librarySection == LibrarySectionMusic
                ? _libraryAll
                    .Where(e => MediaKinds.IsAudio(e.Path))
                    .Where(e => string.Equals(
                        string.IsNullOrWhiteSpace(e.Album) ? AppContext.AppLang.LibraryUnknownAlbum : e.Album,
                        album,
                        StringComparison.CurrentCultureIgnoreCase))
                    .Where(e => artist is null
                        || string.Equals(
                            string.IsNullOrWhiteSpace(e.Artist) ? string.Empty : e.Artist,
                            artist,
                            StringComparison.CurrentCultureIgnoreCase))
                    .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .ToList()
                : [];

            ApplyAlbumChrome();
            ShowLibraryDetail();
        }

        /// <summary>Closes the album page and puts the library back.</summary>
        private void CloseAlbum()
        {
            if (!_albumOpened)
            {
                return;
            }

            // From the artist page, "back" is one step, not all the way out: the album
            // was reached from that artist's albums, and dropping the user on the tile
            // wall would lose the place they were reading.
            if (_openArtist is not null)
            {
                _albumOpened = false;

                _albumTracks = [];

                ApplyArtistChrome();
                ShowLibraryDetail();

                return;
            }

            HideSurfacesOverLibrary();

            LibraryHost.Visibility = Visibility.Visible;

            // The grid may have been reloaded while the album was open (a folder
            // re-bind, a rescan); re-applying is cheaper than tracking that.
            ApplyLibraryFilter();
        }

        /// <summary>The artist page's back command: one level out, to the tile wall.</summary>
        private void ArtistBack_Click(object sender, RoutedEventArgs e) => CloseArtist();

        /// <summary>
        /// Shows one artist: their portrait, their name, and their albums.
        ///
        /// <para><b>The albums are grouped here, not carried in.</b> The wall's tiles
        /// hold one carrier entry each (a tile is a person, not a track), so the
        /// artist's real tracks are re-derived from the library. Grouping by album key
        /// gives one card per album, and the carrier for each card is that album's first
        /// track - the same trick the tiles use, for the same reason: a card needs an
        /// entry to render, and an album has none of its own.</para>
        ///
        /// <para><b>An empty artist is a real artist.</b> It is the "unknown artist"
        /// bucket, which is one group on the wall like any other, so it opens like any
        /// other.</para>
        /// </summary>
        private void OpenArtist(string artist)
        {
            // Normalised HERE, at the single entry point, rather than at each caller.
            // A whitespace-only tag and an absent one are the same artist as far as the
            // grouping is concerned - both land in the unknown bucket - so storing the
            // raw value would make the page open EMPTY: its own comparison normalises,
            // and "" would not match "   ". Normalising once also keeps CloseAlbum's
            // "did we come from an artist" test honest, since that test is a null check.
            _openArtist = string.IsNullOrWhiteSpace(artist) ? string.Empty : artist;

            _albumOpened = false;

            _albumTracks = [];

            ApplyArtistChrome();
            ShowLibraryDetail();
        }

        private void ShowLibraryDetail()
        {
            // The artist can remain in the back stack while an album is active.
            ArtistHost.Visibility = _albumOpened ? Visibility.Collapsed : Visibility.Visible;
            AlbumHost.Visibility = _albumOpened ? Visibility.Visible : Visibility.Collapsed;
            LibraryHost.Visibility = Visibility.Collapsed;
            LibraryDetailHost.Visibility = Visibility.Visible;
            MotionBehaviors.FadeIn(LibraryDetailHost);
        }

        private void HideLibraryDetail()
        {
            LibraryDetailHost.Visibility = Visibility.Collapsed;
            MotionBehaviors.Reset(LibraryDetailHost);
        }

        /// <summary>
        /// Closes the artist page and puts the library back.
        ///
        /// Goes through <see cref="HideSurfacesOverLibrary"/> rather than collapsing
        /// the host by hand: that method is the one place that knows every surface
        /// standing above the library, and it also drops the artist state.
        /// </summary>
        private void CloseArtist()
        {
            if (_openArtist is null)
            {
                return;
            }

            HideSurfacesOverLibrary();

            LibraryHost.Visibility = Visibility.Visible;

            ApplyLibraryFilter();
        }

        /// <summary>
        /// Fills the artist page from <see cref="_openArtist"/>: the header card's
        /// three lines, its three verbs, and the album grid under them.
        ///
        /// Its own method because two callers rebuild this page - opening an artist, and
        /// returning to it from one of their albums - and both must produce the same
        /// surface.
        /// </summary>
        private void ApplyArtistChrome()
        {
            var lang = AppContext.AppLang;

            var named = string.IsNullOrWhiteSpace(_openArtist)
                ? lang.LibraryUnknownArtist
                : _openArtist;

            ArtistDetailName.Text = named;

            var tracks = _libraryAll
                .Where(e => MediaKinds.IsAudio(e.Path))
                .Where(e => string.Equals(
                    string.IsNullOrWhiteSpace(e.Artist) ? string.Empty : e.Artist,
                    _openArtist ?? string.Empty,
                    StringComparison.CurrentCultureIgnoreCase))
                .ToList();

            // One card per album, in album order. The carrier is the album's first
            // track by title, so the grid is stable across rebuilds rather than
            // reshuffling with the library's own ordering.
            var albums = tracks
                .GroupBy(
                    e => string.IsNullOrWhiteSpace(e.Album) ? "\uFFFF" : e.Album,
                    StringComparer.CurrentCultureIgnoreCase)
                .Select(group => group
                    .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .First())
                .OrderBy(
                    e => string.IsNullOrWhiteSpace(e.Album) ? "\uFFFF" : e.Album,
                    StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            // ---- the counts line -------------------------------------------
            //
            // "1 album . 1 song . 4 minutes 25 seconds". Three fragments joined by
            // LibraryArtistStats' own separators, not by one format string: the parts
            // pluralise, and a single format cannot choose "1 song" over "2 songs".
            ArtistStats.Text = string.Format(
                lang.LibraryArtistStats,
                string.Format(lang.LibraryArtistAlbumCountFormat, albums.Count),
                string.Format(lang.LibraryArtistTrackCountFormat, tracks.Count),
                FormatTotalLengthInWords(tracks, lang));

            // ---- the kind / genre line -------------------------------------
            //
            // "Artist . Unknown genre". The genre is the artist's DOMINANT one - the
            // value most of their tracks carry - rather than their first track's: one
            // mistagged file would otherwise label the whole artist. Ties break on the
            // culture order so the same library reads the same way on every reload.
            var genre = tracks
                .Select(e => e.Genre)
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .GroupBy(g => g, StringComparer.CurrentCultureIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => g.Key)
                .FirstOrDefault();

            ArtistKindLine.Text = string.Format(
                lang.LibraryArtistKindLine,
                lang.LibraryArtistKind,
                string.IsNullOrWhiteSpace(genre) ? lang.LibraryUnknownGenre : genre);

            // ---- the heading over the albums --------------------------------
            ArtistInLibraryHeading.Text = lang.LibraryInLibrary;

            // ---- the three verbs --------------------------------------------
            ArtistPlayAllText.Text = lang.LibraryPlayAll;
            ArtistShuffleText.Text = lang.LibraryShufflePlay;
            ArtistAddToText.Text = lang.LibraryAlbumAddTo;

            // See the album page: geometry, not a codepoint.
            ArtistShuffleIcon.Data = FluentIcons.Geometry(FluentIcons.ArrowShuffle);

            // An icon beside a TextBlock leaves the button itself unnamed to UIA, so
            // each of the three carries its accessible name and tooltip from here - the
            // same rule the album page's three follow in ApplyAlbumChrome.
            AutomationProperties.SetName(ArtistPlayAllButton, lang.LibraryPlayAll);
            AutomationProperties.SetName(ArtistShuffleButton, lang.LibraryShufflePlay);
            AutomationProperties.SetName(ArtistAddToButton, lang.LibraryAlbumAddTo);
            ToolTipService.SetToolTip(ArtistPlayAllButton, lang.LibraryPlayAll);
            ToolTipService.SetToolTip(ArtistShuffleButton, lang.LibraryShufflePlay);
            ToolTipService.SetToolTip(ArtistAddToButton, lang.LibraryAlbumAddTo);

            // See the album page's overflow: a bare glyph needs a name and a tooltip.
            AutomationProperties.SetName(ArtistOverflowButton, lang.LibraryCardMore);
            ToolTipService.SetToolTip(ArtistOverflowButton, lang.LibraryCardMore);

            // Nothing to play, nothing to press - the album page's own rule.
            var empty = tracks.Count == 0;

            ArtistPlayAllButton.IsEnabled = !empty;
            ArtistShuffleButton.IsEnabled = !empty;
            ArtistAddToButton.IsEnabled = !empty;

            // ---- the grid ----------------------------------------------------
            ArtistAlbumGrid.Layout = AlbumCardLayout();

            // The template, without which an ItemsRepeater draws nothing at all and
            // ElementPrepared never fires - the grid was declared bare in markup and
            // this is the only place that fills it. Same resource the other three
            // repeaters use, so an album card here is the album card everywhere else.
            ArtistAlbumGrid.ItemTemplate = (DataTemplate)Resources["LibraryCardControlTemplate"];

            ArtistAlbumGrid.ItemsSource = albums;

            ArtistAlbumGrid.ElementPrepared -= ArtistAlbumGrid_ElementPrepared;
            ArtistAlbumGrid.ElementPrepared += ArtistAlbumGrid_ElementPrepared;

            // ---- the same band, as rows -------------------------------------
            //
            // The switch above this band asks for one of two shapes. Rows are built by the
            // SAME builder the library's list mode uses (BuildListRow), so a track looks
            // like a track on both pages - one row shape, one set of columns.
            ArtistTrackList.Children.Clear();

            _listRows.Clear();

            var listMode = MusicListMode;

            ArtistTrackList.Visibility = listMode ? Visibility.Visible : Visibility.Collapsed;

            ArtistAlbumGrid.Visibility = listMode ? Visibility.Collapsed : Visibility.Visible;

            if (listMode)
            {
                // Album order, then track order inside each album: how the artist's own
                // records present them, and the order the counts beside the name describe.
                var ordered = tracks
                    .OrderBy(
                        e => string.IsNullOrWhiteSpace(e.Album) ? "\uFFFF" : e.Album,
                        StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

                _listRowOrdinal = 0;

                foreach (var track in ordered)
                {
                    ArtistTrackList.Children.Add(BuildListRow(track, showAlbum: false));
                }
            }

        }

        /// <summary>
        /// Opens the album-level editor and writes whatever it produces.
        ///
        /// <para><b>Reads every file before showing anything.</b> The dialog needs each
        /// track's current tags to (a) fill its grid and (b) know which fields the user
        /// actually changed - and TagLib parses the container, which is disk work, so it
        /// happens once on a worker thread rather than per keystroke.</para>
        ///
        /// <para><b>The dialog stays open on failure.</b> A partial write is the one
        /// outcome a user must be able to act on, and closing would throw away the form
        /// they would have to retype. The result line names what was written and what was
        /// not; Save is pressed again to retry, and the retry only touches the failures
        /// because the successes have already been removed from the collected edits by
        /// <see cref="SongTagWriter.Write(SongTagEdit, byte[])"/> having succeeded.</para>
        ///
        /// <para><b>Nothing is reopened or rescanned.</b> Each written file is re-read and
        /// its entry swapped in place, the same way the single-song editor does it, so the
        /// album page behind the dialog shows the new words immediately.</para>
        /// </summary>
        private async void AlbumEditInfo_Click(object sender, RoutedEventArgs e)
        {
            if (!_albumOpened || _albumTracks.Count == 0)
            {
                return;
            }

            var lang = AppContext.AppLang;

            // The button is disabled for as long as the dialog is up: the reference shows
            // it that way, and a second dialog over the first would be two forms over one
            // set of files.
            AlbumEditInfoButton.IsEnabled = false;

            try
            {
                var paths = _albumTracks.Select(t => t.Path).ToList();

                var (tags, cover) = await Task.Run(() => (
                    paths.Select(SongTagWriter.Read).Where(x => x is not null).Select(x => x!).ToList(),
                    SongTagWriter.ReadCover(paths)));

                if (tags.Count == 0)
                {
                    ShowPlaybackInfoBar(InfoBarSeverity.Warning, lang.TagEditUnreadable, string.Empty);

                    return;
                }

                var editor = new AlbumTagEditor();

                editor.Initialize(tags, cover);

                var dialog = new ContentDialog
                {
                    Title = lang.AlbumEditDialogTitle,
                    Content = editor,

                    // No PrimaryButtonText and no CloseButtonText: this dialog draws its
                    // own Save / Cancel pair inside Content, because the reference's are
                    // equal width and span the dialog where a ContentDialog's pair is
                    // right-aligned and sized to its text.
                    XamlRoot = XamlRoot,
                };

                editor.CancelRequested += () => dialog.Hide();

                editor.CoverChosen += bytes =>
                {
                    editor.SetCover(bytes);

                    AlbumTagWriter.Cover = bytes;
                };

                editor.OnlineRequested += () => _ = LookupOnlineAsync(editor);

                editor.SaveRequested += collected =>
                    _ = SaveAlbumAsync(editor, collected);

                editor.ApplyStrings();

                await dialog.ShowAsync();
            }
            finally
            {
                AlbumEditInfoButton.IsEnabled = true;

                AlbumTagWriter.Cover = null;
            }
        }

        /// <summary>
        /// Asks the metadata service about this album and fills the form from the answer.
        ///
        /// <para>Three outcomes, three sentences: found (fill the form), no match (say so),
        /// offline (say so). Telling the last two apart matters - one means retype the
        /// name, the other means check the connection.</para>
        /// </summary>
        private async Task LookupOnlineAsync(AlbumTagEditor editor)
        {
            var lang = AppContext.AppLang;

            editor.SetBusy(true);

            try
            {
                var lookup = await AlbumMetadataClient.LookupAsync(
                    _openAlbum.Album,
                    _openAlbum.Artist);

                switch (lookup.Result)
                {
                    case AlbumMetadataResult.Found when lookup.Album is not null:
                        editor.ApplyOnline(lookup.Album);

                        if (lookup.Album.Cover is { Length: > 0 } bytes)
                        {
                            AlbumTagWriter.Cover = bytes;
                        }

                        break;

                    case AlbumMetadataResult.NoMatch:
                        editor.ShowResult(lang.AlbumEditNoMatch, isError: true);

                        break;

                    default:
                        editor.ShowResult(lang.AlbumEditOffline, isError: true);

                        break;
                }
            }
            finally
            {
                editor.SetBusy(false);
            }
        }

        /// <summary>
        /// Writes one collected album edit and reports what happened.
        ///
        /// <para>On failure the whole collected set is NOT retried from scratch: the
        /// edits whose files were already written are dropped, so pressing Save again
        /// covers only what is left. That is what keeps a retry from spending a second
        /// backup on every file that already succeeded.</para>
        /// </summary>
        private async Task SaveAlbumAsync(AlbumTagEditor editor, AlbumTagEditor.CollectedAlbumEdit collected)
        {
            var lang = AppContext.AppLang;

            editor.SetBusy(true);

            try
            {
                var result = await Task.Run(() => AlbumTagWriter.Write(collected.Tracks));

                // Bring the page back in step with the files that were actually written,
                // whether or not the batch as a whole succeeded.
                await RefreshWrittenTracksAsync(result);

                if (result.AllWritten)
                {
                    editor.ShowResult(lang.AlbumEditSavedAll, isError: false);

                    return;
                }

                var names = string.Join(
                    ", ",
                    result.FailedPaths.Select(Path.GetFileName));

                var message = string.Format(
                    CultureInfo.CurrentCulture,
                    lang.AlbumEditSavedCount,
                    result.WrittenCount,
                    result.AttemptedCount);

                editor.ShowResult($"{message} {lang.AlbumEditSaveFailures} {names}", isError: true);
            }
            finally
            {
                editor.SetBusy(false);
            }
        }

        /// <summary>
        /// Re-reads every file the batch wrote and swaps the rebuilt entries into the
        /// page's own list, so the album shows the new words without a rescan.
        ///
        /// <para><b>Swapped by identity, like the single-song path.</b> Every tag on
        /// <c>LibraryEntry</c> is init-only and the collections hold instances, so the new
        /// description has to replace the old one in <c>_libraryAll</c> or the grid keeps
        /// rendering what it already has.</para>
        ///
        /// <para><b>The album's own key can move.</b> Editing the album title changes the
        /// string this page filtered by, so <c>_openAlbum</c> is re-pointed at what the
        /// files now say before the page is redrawn - otherwise the header would keep the
        /// old name over rows that no longer match it.</para>
        /// </summary>
        private async Task RefreshWrittenTracksAsync(AlbumTagWriteResult result)
        {
            var written = result.Files
                .Where(f => f.Outcome == AlbumTagOutcome.Written)
                .Select(f => f.Path)
                .ToList();

            if (written.Count == 0)
            {
                return;
            }

            var fresh = await Task.Run(() => written
                .Select(path => (Path: path, Tags: SongTagWriter.Read(path)))
                .Where(pair => pair.Tags is not null)
                .ToList());

            foreach (var (path, tags) in fresh)
            {
                for (var i = 0; i < _libraryAll.Count; i++)
                {
                    if (!string.Equals(_libraryAll[i].Path, path, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var replacement = _libraryAll[i].WithTags(tags!);

                    _libraryAll[i] = replacement;

                    // The album page holds its own set of the same entries; keep the row
                    // the dialog just changed pointing at the rebuilt one.
                    for (var j = 0; j < _albumTracks.Count; j++)
                    {
                        if (string.Equals(_albumTracks[j].Path, path, StringComparison.OrdinalIgnoreCase))
                        {
                            _albumTracks[j] = replacement;

                            break;
                        }
                    }

                    break;
                }
            }

            // The album title is what this page filters by, so it is re-read from the
            // files rather than assumed unchanged.
            var renamed = _albumTracks
                .Select(t => t.Album)
                .FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));

            if (!string.IsNullOrWhiteSpace(renamed)
                && !string.Equals(renamed, _openAlbum.Album, StringComparison.Ordinal))
            {
                _openAlbum = (renamed, _openAlbum.Artist);
            }

            if (_libraryLoaded)
            {
                ApplyLibraryFilter();
            }

            ApplyAlbumChrome();
        }

        /// <summary>
        /// Whether the two action rows are currently drawn in full. Latched like
        /// <see cref="_heroWide"/>, and for the same reason: the decision is made inside a
        /// SizeChanged, where assigning Visibility re-triggers layout.
        /// </summary>
        private bool? _albumRowFull;

        private bool? _artistRowFull;

        /// <summary>
        /// The width the album action row needs when it is whole.
        ///
        /// <para><b>A horizontal StackPanel is never squeezed.</b> Given less room than its
        /// children need it keeps its children at full width and overflows the parent -
        /// which is why the row could be seen spilling past the hero card with a button
        /// clipped at its edge. So the row's OWN width, while it is whole, IS the width it
        /// needs; that is the number worth remembering, and it survives folding whereas the
        /// children's widths do not.</para>
        /// </summary>
        private double _albumRowFullWidth;

        private double _artistRowFullWidth;

        /// <summary>
        /// Folds a hero action row's secondary commands into the overflow when the row will
        /// not fit, and unfolds them when it will.
        ///
        /// <para><b>Measured, not a breakpoint.</b> A breakpoint would be a number that goes
        /// stale the first time a translation lengthens one label, and this app carries
        /// nine languages. So the question is asked of the controls themselves.</para>
        ///
        /// <para><b>"Play all" is never folded.</b> A small window is a reason to put the
        /// two secondary commands away, not the command the page exists for.</para>
        ///
        /// <para><b>The comparison is against the column, not against the row.</b> The row
        /// is the thing that overflows, so measuring it and comparing with itself always
        /// reports "fits" - the first version of this method did exactly that and never
        /// folded. The remembered whole-row width is compared with the room the row's
        /// container actually provides.</para>
        ///
        /// <para><b>Two thresholds.</b> Unfolding requires the full row to fit with the
        /// width that folding gives back to spare, so a row sitting on the boundary cannot
        /// flip on every layout pass.</para>
        /// </summary>
        private void ApplyActionRowFold(
            StackPanel row,
            double columnWidth,
            ref bool? latched,
            ref double rememberedFullWidth,
            Button playAll,
            Button firstSecondary,
            Button secondSecondary,
            Button overflow)
        {
            var room = columnWidth;

            if (room <= 0 || row.ActualWidth <= 0)
            {
                return;
            }

            var gap = row.Spacing;

            // While the row is whole its own width is the truth about what it needs.
            if (firstSecondary.Visibility == Visibility.Visible)
            {
                rememberedFullWidth = row.ActualWidth;
            }

            var needFull = rememberedFullWidth > 0
                ? rememberedFullWidth
                : playAll.ActualWidth
                    + firstSecondary.ActualWidth
                    + secondSecondary.ActualWidth
                    + (gap * 2);

            // What folding gives back: the two secondary buttons in place of one disc.
            var needFolded = playAll.ActualWidth + overflow.ActualWidth + gap;

            var full = latched == false
                ? room >= needFull + (needFull - needFolded)
                : room >= needFull;

            if (latched == full)
            {
                return;
            }

            latched = full;

            var secondaryVisibility = full ? Visibility.Visible : Visibility.Collapsed;

            firstSecondary.Visibility = secondaryVisibility;
            secondSecondary.Visibility = secondaryVisibility;

            overflow.Visibility = full ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// Keeps an overflow menu listing exactly the commands its row is currently
        /// standing in for.
        ///
        /// <para>Item text and handler both come from the live buttons, so the menu cannot
        /// describe a command differently from the button that would have run it - which is
        /// the failure mode of copying strings and handlers into markup. Called from the
        /// same pass that re-folds the row, so the text follows a language change.</para>
        /// </summary>
        private void RebuildOverflowMenu(Button overflow, params Button[] commands)
        {
            if (overflow.Flyout is not MenuFlyout menu)
            {
                return;
            }

            menu.Items.Clear();

            foreach (var source in commands)
            {
                // A menu is a list of what is hidden. Anything still on the row is already
                // in front of the pointer, and repeating it here would read as a duplicate.
                if (source.Visibility == Visibility.Visible)
                {
                    continue;
                }

                var item = new MenuFlyoutItem
                {
                    Text = AutomationProperties.GetName(source),
                };

                // Routed through one dispatcher rather than copied, so the menu and the
                // button cannot start disagreeing about what a command means.
                item.Click += (_, _) => InvokeRowCommand(source);

                menu.Items.Add(item);
            }
        }

        /// <summary>Runs the command a row button carries, for a menu item standing in.</summary>
        private void InvokeRowCommand(Button source)
        {
            var args = new RoutedEventArgs();

            if (source == AlbumPlayAllButton)
            {
                AlbumPlayAll_Click(source, args);
            }
            else if (source == AlbumShuffleButton)
            {
                AlbumShuffle_Click(source, args);
            }
            else if (source == AlbumAddToButton)
            {
                AlbumAddTo_Click(source, args);
            }
            else if (source == ArtistPlayAllButton)
            {
                ArtistPlayAll_Click(source, args);
            }
            else if (source == ArtistShuffleButton)
            {
                ArtistShuffle_Click(source, args);
            }
            else if (source == ArtistAddToButton)
            {
                ArtistAddTo_Click(source, args);
            }
        }

        /// <summary>
        /// Re-folds whichever action row changed size.
        ///
        /// <para>The sender is the COLUMN that holds the row, not the row: a horizontal
        /// StackPanel's own width follows its children, so it does not change when the
        /// window does. The column's width is the room the row has to fit into.</para>
        /// </summary>
        private void AlbumActionColumn_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ApplyActionRowFold(
                AlbumActionRow,
                e.NewSize.Width,
                ref _albumRowFull,
                ref _albumRowFullWidth,
                AlbumPlayAllButton,
                AlbumShuffleButton,
                AlbumAddToButton,
                AlbumOverflowButton);

            RebuildOverflowMenu(AlbumOverflowButton, AlbumShuffleButton, AlbumAddToButton);
        }

        private void ArtistActionColumn_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ApplyActionRowFold(
                ArtistActionRow,
                e.NewSize.Width,
                ref _artistRowFull,
                ref _artistRowFullWidth,
                ArtistPlayAllButton,
                ArtistShuffleButton,
                ArtistAddToButton,
                ArtistOverflowButton);

            RebuildOverflowMenu(ArtistOverflowButton, ArtistShuffleButton, ArtistAddToButton);
        }

        /// <summary>The hero's last applied top scale, for the sub-pixel guard.</summary>
        private double _heroScale = 1;

        /// <summary>
        /// Scales both heroes continuously with the window, instead of snapping between
        /// two sizes.
        ///
        /// <para><b>The endpoints are the two reference widths.</b> 813 is where the wide
        /// sizes were measured, 495 where the narrow ones were, and both still render at
        /// exactly those measured sizes. A window in between gets a proportional block
        /// rather than a jump.</para>
        ///
        /// <para><b>The width comes from the WINDOW, not from this page.</b> The page is
        /// not width-constrained by its parent: measured at a 700 DIP window it reported
        /// an ActualWidth of 1021, because the action row (which refuses to shrink) holds
        /// it wider than the visible area. Scaling from that number means scaling from a
        /// figure the content itself inflates - and it is why an earlier attempt appeared
        /// to react and then snap back: the page's own width changed again once the row
        /// had folded, which is a consequence of the size rather than the size.
        /// <c>XamlRoot.Size</c> is the window's logical size and does not care what the
        /// content wants.</para>
        ///
        /// <para><b>Eased, not linear.</b> A square root over the same span gives up size
        /// slowly while there is room and faster as it runs out, which is what a reader
        /// perceives as smooth; the endpoints are unchanged, so this is invisible in the
        /// two reference states and only affects what lies between them.</para>
        /// </summary>
        private void ApplyHeroScale(double windowWidth)
        {
            if (windowWidth <= 0)
            {
                return;
            }

            var wide = (double)Application.Current.Resources["MpvHeroTierThreshold"];

            var narrow = (double)Application.Current.Resources["MpvHeroScaleFloorWidth"];

            // The endpoints are reference CONTENT widths (813 / 495) but the parameter is
            // the whole window. The pane overlays at these sizes rather than taking a
            // column, so the difference is only the bar's padding - small enough that the
            // window width is the right number to interpolate on, and it is what the user
            // actually drags.
            var progress = Math.Clamp((windowWidth - narrow) / Math.Max(wide - narrow, 1), 0, 1);

            var eased = Math.Sqrt(progress);

            double Res(string key) => (double)Application.Current.Resources[key];

            var title = Lerp(Res("MpvHeroTitleFontSizeNarrow"), Res("MpvHeroTitleFontSizeWide"), eased);
            var subtitle = Lerp(Res("MpvHeroSubtitleFontSizeNarrow"), Res("MpvHeroSubtitleFontSizeWide"), eased);
            var art = Lerp(Res("MpvHeroArtSizeNarrow"), Res("MpvHeroArtSizeWide"), eased);

            // A quarter of a point is below anything a reader can see and well above the
            // noise a layout pass produces, so this is what stops the re-entrant loop that
            // assigning font sizes inside a layout notification would otherwise start.
            var scale = title / Math.Max(Res("MpvHeroTitleFontSizeWide"), 1);

            if (Math.Abs(scale - _heroScale) < 0.002)
            {
                return;
            }

            _heroScale = scale;

            AlbumDetailTitle.FontSize = title;
            ArtistDetailName.FontSize = title;

            AlbumArtist.FontSize = subtitle;
            ArtistStats.FontSize = subtitle;

            // The cover is a Grid whose child image fills it, so the slot's size is what
            // moves the picture; the portrait is a single Border. The portrait is a disc,
            // so its radius has to stay half its size or it becomes a rounded square.
            AlbumArtworkSlot.Width = art;
            AlbumArtworkSlot.Height = art;

            ArtistPortraitDisc.Width = art;
            ArtistPortraitDisc.Height = art;

            ArtistPortraitDisc.CornerRadius = new CornerRadius(art / 2);
        }

        private static double Lerp(double from, double to, double t) => from + ((to - from) * t);

        /// <summary>
        /// The one place the hero scale is driven from: the page, reading the window.
        /// </summary>
        private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // DIP, not pixels. XamlRoot.Size is reported in PHYSICAL pixels: measured 964
            // at 175% scaling on a 980 px window, and the style tokens this feeds are all
            // in DIP. Dividing by RasterizationScale is what makes the threshold mean the
            // number it says - without it the scale sat pinned at 1.0 because every real
            // window was "wider" than 813 by a factor of the display's scaling.
            var root = XamlRoot;

            if (root is null)
            {
                return;
            }

            var width = root.Size.Width / Math.Max(root.RasterizationScale, 0.01);

            if (width > 0)
            {
                ApplyHeroScale(width);
            }
        }

        /// <summary>
        /// "4 minutes 25 seconds" - the running time of everything this artist has.
        ///
        /// <para>Spelled out rather than 4:25, because it sits in a sentence about how
        /// much music there is, not in a table cell a column can align. A zero minute
        /// part is dropped ("25 seconds"), and so is a zero second part ("4 minutes");
        /// neither is a rounding, both are simply the true number said out loud.</para>
        ///
        /// <para>A file whose length the tag pass skipped contributes nothing rather
        /// than failing the line: the two counts beside it are still true, so the length
        /// is the one number that may be short.</para>
        /// </summary>
        private static string FormatTotalLengthInWords(IReadOnlyList<LibraryEntry> tracks, AppLang lang)
        {
            var known = tracks.Where(t => t.Duration is not null).ToList();

            if (known.Count == 0)
            {
                return "--:--";
            }

            var total = TimeSpan.FromTicks(known.Sum(t => t.Duration!.Value.Ticks));

            var minutes = (int)total.TotalMinutes;

            var seconds = total.Seconds;

            if (minutes == 0)
            {
                return Unit(seconds, lang.LibraryDurationSecondUnit, lang.LibraryDurationSecondUnitPlural, lang);
            }

            if (seconds == 0)
            {
                return Unit(minutes, lang.LibraryDurationMinuteUnit, lang.LibraryDurationMinuteUnitPlural, lang);
            }

            // Both parts: the four-placeholder form, which is where a language's own
            // spacing between a number and its unit lives ("4 minutes 25 seconds",
            // "4\u520625\u79d2").
            return string.Format(
                lang.LibraryArtistDurationFormat,
                minutes,
                minutes == 1 ? lang.LibraryDurationMinuteUnit : lang.LibraryDurationMinuteUnitPlural,
                seconds,
                seconds == 1 ? lang.LibraryDurationSecondUnit : lang.LibraryDurationSecondUnitPlural);
        }

        /// <summary>One "4 minutes" fragment, through the same four-placeholder form.</summary>
        private static string Unit(int count, string singular, string plural, AppLang lang) => string.Format(
            lang.LibraryArtistDurationFormat,
            count,
            count == 1 ? singular : plural,
            string.Empty,
            string.Empty).TrimEnd();

        /// <summary>The artist page's Play all: every track, in album then title order.</summary>
        private void ArtistPlayAll_Click(object sender, RoutedEventArgs e) => PlayArtist(shuffle: false);

        /// <summary>
        /// The artist page's Shuffle: the same tracks in another order.
        ///
        /// Shuffled here rather than by mpv's shuffle property, for the reason
        /// <see cref="PlayAlbum"/> gives: this is a one-shot request to hear THIS artist
        /// in another order, and leaving mpv shuffling afterwards would change what
        /// "next" means for the rest of the session.
        /// </summary>
        private void ArtistShuffle_Click(object sender, RoutedEventArgs e) => PlayArtist(shuffle: true);

        /// <summary>
        /// The artist page's Add to: appends this artist to whatever is queued.
        ///
        /// Append, so <see cref="PlayFiles"/> does NOT ask for the playing page - the
        /// user is reading the artist, not asking to watch anything.
        /// </summary>
        private void ArtistAddTo_Click(object sender, RoutedEventArgs e)
        {
            var paths = ArtistTrackPaths();

            if (paths.Count == 0)
            {
                return;
            }

            PlayFiles(paths, OpenMode.Append).FireAndForget(OnException);
        }

        private void PlayArtist(bool shuffle)
        {
            var paths = ArtistTrackPaths();

            if (paths.Count == 0)
            {
                return;
            }

            if (shuffle)
            {
                // Fisher-Yates with the shared Random, the same pass PlayAlbum uses:
                // OrderBy(random) is both slower and biased.
                for (var i = paths.Count - 1; i > 0; i--)
                {
                    var j = Random.Shared.Next(i + 1);

                    (paths[i], paths[j]) = (paths[j], paths[i]);
                }
            }

            PlayFiles(paths, OpenMode.Replace).FireAndForget(OnException);
        }

        /// <summary>
        /// The open artist's tracks, in album then title order.
        ///
        /// Derived from the library rather than cached beside the grid: the three verbs
        /// must act on exactly what the page describes, and a cache would go stale the
        /// moment the tag pass replaces the entry objects (which it does on every
        /// reload). Missing files are left out, so mpv failing on the first loadfile
        /// does not read as "the button did nothing".
        /// </summary>
        private List<string> ArtistTrackPaths() => _libraryAll
            .Where(e => MediaKinds.IsAudio(e.Path))
            .Where(e => !e.IsMissing)
            .Where(e => string.Equals(
                string.IsNullOrWhiteSpace(e.Artist) ? string.Empty : e.Artist,
                _openArtist ?? string.Empty,
                StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(
                e => string.IsNullOrWhiteSpace(e.Album) ? "\uFFFF" : e.Album,
                StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(e => e.Path)
            .ToList();

        /// <summary>
        /// Prepares one album card on the artist page.
        ///
        /// <para><b>Two things differ from the same card on the Albums tab.</b> The
        /// caption is the album and its artist rather than the file name - this grid
        /// lists albums, and "01 - Track.flac" says nothing about which album a card
        /// stands for. And the click opens the album narrowed to this artist, because
        /// the album was grouped inside them.</para>
        /// </summary>
        private void ArtistAlbumGrid_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
        {
            if (args.Element is not LibraryCard card
                || sender.ItemsSourceView is not { } view
                || args.Index < 0 || args.Index >= view.Count
                || view.GetAt(args.Index) is not LibraryEntry album)
            {
                return;
            }

            card.IsArtist = false;

            card.IsAlbum = true;

            card.SetEntry(album, ResolveCover(album));

            // The caption, over the top of what SetEntry just wrote. Done here rather
            // than by a card mode because it is one grid's rule, not a property of the
            // card: the Songs and Albums tabs show the file name and must keep doing so.
            //
            // Reassigned on every prepare, so a recycled element cannot arrive wearing
            // the previous album's name.
            card.SetAlbumCaption(album.AlbumTitle, album.AlbumArtistText);

            card.CardTapped -= ArtistAlbumCard_Tapped;
            card.CardTapped += ArtistAlbumCard_Tapped;

            // The two discs and the tick box are live on this card, so they have to mean
            // something here. All three get the same handlers the rest of the library
            // uses, which is what keeps an artist-page card from clicking into silence:
            // the disc plays the album's carrier track, "more" opens the shared card menu,
            // and the tick behaves as it does everywhere else - album cards are tickable
            // (「专辑卡也能勾选，和点击不冲突」), which is a different rule from the artist
            // TILES, whose lack of a tick box is spec 8.1.4 and a fact about the person,
            // not about this card.
            card.PlayRequested -= Card_PlayRequested;
            card.PlayRequested += Card_PlayRequested;

            card.MoreRequested -= Card_MoreRequested;
            card.MoreRequested += Card_MoreRequested;

            card.ContextMenuRequested -= Card_ContextMenuRequested;
            card.ContextMenuRequested += Card_ContextMenuRequested;

            card.SelectionRequested -= Card_SelectionRequested;
            card.SelectionRequested += Card_SelectionRequested;
        }

        /// <summary>Opens the album a card on the artist page stands for.</summary>
        private void ArtistAlbumCard_Tapped(object? sender, EventArgs e)
        {
            if (_openArtist is null || sender is not LibraryCard { Entry: { } album })
            {
                return;
            }

            OpenAlbum(
                string.IsNullOrWhiteSpace(album.Album)
                    ? AppContext.AppLang.LibraryUnknownAlbum
                    : album.Album,
                _openArtist);
        }

        /// <summary>
        /// Fills the album page from <see cref="_openAlbum"/> and
        /// <see cref="_albumTracks"/>.
        ///
        /// All strings, the artwork and the labels come from here rather than
        /// from markup, because the page is one surface reused for every album.
        /// </summary>
        private async void ApplyAlbumChrome()
        {
            var lang = AppContext.AppLang;

            // There is no back button on this page any more: the window key at the top left
            // walks the same stack (album -> artist -> wall -> section -> Home), so a second
            // arrow here was the duplication the shell key split was meant to end.


            AlbumPlayAllText.Text = lang.LibraryPlayAll;
            AlbumShuffleText.Text = lang.LibraryShufflePlay;
            AlbumAddToText.Text = lang.LibraryAlbumAddTo;

            AlbumEditInfoText.Text = lang.AlbumEditInfo;

            // The shuffle mark, as geometry rather than a codepoint. Set beside the words
            // so a language change re-applies both and neither can go missing on its own.
            AlbumShuffleIcon.Data = FluentIcons.Geometry(FluentIcons.ArrowShuffle);

            // Same reason as the selection bar: an icon beside a TextBlock
            // leaves the button itself unnamed to UIA, so the four album
            // actions carry their accessible name and tooltip from here.
            //
            // AlbumBackButton is NOT named here: its word depends on where the page
            // was opened from, and that is decided above. Naming it twice would let
            // the second write undo the first - measured in this file before.
            AutomationProperties.SetName(AlbumPlayAllButton, lang.LibraryPlayAll);
            AutomationProperties.SetName(AlbumShuffleButton, lang.LibraryShufflePlay);
            AutomationProperties.SetName(AlbumAddToButton, lang.LibraryAlbumAddTo);
            ToolTipService.SetToolTip(AlbumPlayAllButton, lang.LibraryPlayAll);
            ToolTipService.SetToolTip(AlbumShuffleButton, lang.LibraryShufflePlay);
            ToolTipService.SetToolTip(AlbumAddToButton, lang.LibraryAlbumAddTo);

            // The overflow is a bare three-dot glyph, so it has neither a name nor a
            // tooltip unless one is set here. Same passing as the three it stands in for.
            AutomationProperties.SetName(AlbumOverflowButton, lang.LibraryCardMore);
            ToolTipService.SetToolTip(AlbumOverflowButton, lang.LibraryCardMore);

            // The album editor's own action, named and tipped with its three siblings.
            AutomationProperties.SetName(AlbumEditInfoButton, lang.AlbumEditInfo);
            ToolTipService.SetToolTip(AlbumEditInfoButton, lang.AlbumEditInfo);

            AlbumDetailTitle.Text = _openAlbum.Album;

            // The artist line is the album's own artist, which every track of an
            // album shares; the first track that has one speaks for the album.
            var artist = _albumTracks
                .Select(e => e.Artist)
                .FirstOrDefault(a => !string.IsNullOrWhiteSpace(a)) ?? string.Empty;

            AlbumArtist.Text = artist;

            // Three parts: the count, the clock, and the word that says the clock is a
            // length. The caption is its own key so a translator can inflect it.
            AlbumSummary.Text = string.Format(
                lang.LibraryAlbumSummary,
                string.Format(lang.LibraryArtistTrackCountFormat, _albumTracks.Count),
                FormatTotalLength(_albumTracks),
                lang.LibraryAlbumLengthCaption);

            // Rows, not an ItemsSource: this page draws the same row the songs tab does,
            // which is built in code (BuildListRow) rather than bound through a template.
            // Two renderings of "a track" is what let this page drift into a text grid while
            // the songs tab drew cards.
            AlbumTrackList.Children.Clear();

            _listRows.Clear();

            _listRowOrdinal = 0;

            foreach (var track in _albumTracks)
            {
                AlbumTrackList.Children.Add(BuildListRow(track, showAlbum: false));
            }

            var empty = _albumTracks.Count == 0;

            AlbumEmptyText.Text = lang.LibraryAlbumEmpty;

            AlbumEmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;

            AlbumTrackList.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;

            AlbumPlayAllButton.IsEnabled = !empty;
            AlbumShuffleButton.IsEnabled = !empty;
            AlbumAddToButton.IsEnabled = !empty;

            await ApplyAlbumArtworkAsync();
        }

        /// <summary>
        /// Total running time of the open album, or "--:--" when no track reports
        /// one.
        ///
        /// Not printed as 0:00 for an album whose lengths the index skipped: that
        /// reads as an empty album rather than an unknown one.
        /// </summary>
        private static string FormatTotalLength(IReadOnlyList<LibraryEntry> tracks)
        {
            var known = tracks.Where(t => t.Duration is not null).ToList();

            if (known.Count == 0)
            {
                return "--:--";
            }

            var total = TimeSpan.FromTicks(known.Sum(t => t.Duration!.Value.Ticks));

            return total.TotalHours >= 1
                ? $"{(int)total.TotalHours}:{total.Minutes:00}:{total.Seconds:00}"
                : $"{total.Minutes}:{total.Seconds:00}";
        }

        /// <summary>
        /// The album's cover.
        ///
        /// From the first track's embedded picture, through the same native getter
        /// the music page uses - the player is told which path to read, so this
        /// does not depend on the album's own file being the one playing.
        /// </summary>
        /// <summary>
        /// The cover for one of the open album's tracks.
        ///
        /// <para><b>The cache FIRST, and this is the whole fix.</b> Covers are decoded once
        /// while the library loads and kept in _libraryThumbnails; the cards read them
        /// through ResolveCover for exactly that reason. The album page used to skip that
        /// cache and ask the getter again, which for these files answers nothing - measured
        /// in the log as three tracks, a live player, and three nulls. The entry on screen
        /// and the album page therefore disagreed about whether the same album has a
        /// sleeve.</para>
        ///
        /// <para>Order: the entry's own picture, then the cache, then a fresh decode - the
        /// same three steps ResolveCover takes, with the decode added because this page can
        /// be reached before the wall has ever shown these tracks.</para>
        /// </summary>
        private async Task<ImageSource?> ResolveAlbumCoverAsync(LibraryEntry entry)
        {
            if (entry.Thumbnail is { } own)
            {
                return own;
            }

            if (_libraryThumbnails.TryGetValue(entry.Path, out var cached))
            {
                return cached;
            }

            if (_libraryWithoutThumbnail.Contains(entry.Path))
            {
                return null;
            }

            var decoded = await TryLoadEmbeddedCoverAsync(entry);

            if (decoded is not null)
            {
                _libraryThumbnails[entry.Path] = decoded;
            }

            return decoded;
        }

        private async Task ApplyAlbumArtworkAsync()
        {
            AlbumArtwork.Visibility = Visibility.Collapsed;
            AlbumArtworkFallbackIcon.Visibility = Visibility.Visible;

            if (_albumTracks.Count == 0)
            {
                return;
            }

            // ---- the embedded cover, from the getter the cards use -----------
            //
            // NOT entry.Thumbnail: that field is filled by LoadThumbnailsAsync, which
            // walks the library WALL visible entries. Opening an album never runs it,
            // so the field is null here however long the page stays up - which is why
            // the artist page shows a sleeve for this album and this page showed grey.
            //
            // TryLoadEmbeddedCoverAsync is the same getter that fills those thumbnails,
            // so both views get the identical picture from the identical source.
            foreach (var track in _albumTracks)
            {
                if (await ResolveAlbumCoverAsync(track) is not { } cover)
                {
                    continue;
                }

                AlbumArtwork.Source = cover;

                AlbumArtwork.Visibility = Visibility.Visible;

                AlbumArtworkFallbackIcon.Visibility = Visibility.Collapsed;

                return;
            }

            if (_mediaPlayer is null)
            {
                return;
            }

            try
            {
                // The player as a fallback, for a file the tag getter cannot read.
                foreach (var track in _albumTracks)
                {
                    if (!_mediaPlayer.TryGetCoverArtForPath(track.Path, out var stream) || stream is null)
                    {
                        continue;
                    }

                    var bitmap = new BitmapImage();

                    await bitmap.SetSourceAsync(stream);

                    AlbumArtwork.Source = bitmap;

                    AlbumArtwork.Visibility = Visibility.Visible;

                    AlbumArtworkFallbackIcon.Visibility = Visibility.Collapsed;

                    return;
                }
            }
            catch (Exception ex)
            {
                // Same rule as the music page: no art is a normal state.
                _logger.Warn(ex, "album: cover art unavailable");
            }
        }

        /// <summary>
        /// Grows or shrinks one heading's text under the pointer.
        ///
        /// <para>A RenderTransform rather than a font-size change: a font change re-measures
        /// the line and nudges every card below it, so the list would twitch as the pointer
        /// moved down it. A scale transform moves nothing but the pixels of the text, and
        /// its centre is the text's own centre, which is what makes it read as the label
        /// growing rather than sliding.</para>
        /// </summary>
        private static void ScaleHeader(TextBlock label, float factor)
        {
            label.RenderTransformOrigin = new Windows.Foundation.Point(0, 0.5);

            if (label.RenderTransform is not ScaleTransform scale)
            {
                scale = new ScaleTransform();

                label.RenderTransform = scale;
            }

            scale.ScaleX = factor;

            scale.ScaleY = factor;
        }

        /// <summary>How many letters fit across the sheet before it wraps.</summary>
        private const int PickerColumns = 8;

        /// <summary>
        /// Opens the heading picker over the content area.
        ///
        /// <para><b>A sheet, not a flyout.</b> The picker used to be a flyout anchored to the
        /// heading that was tapped - sized to its content, hanging off one row, and the reader
        /// had to find it. It now covers the rectangle the cards occupy, centred in it, so
        /// opening it reads as the content becoming the index.</para>
        ///
        /// <para><b>The letters are built here, into a Grid.</b> An ItemsRepeater with
        /// UniformGridLayout cannot lay out under an infinite height constraint, and centring
        /// the repeater asks for exactly that - it collapsed and took the whole content area
        /// with it, twice, before it was traced. Fifty-three buttons need no virtualisation,
        /// and a Grid filled by hand has no constraint to disagree with.</para>
        /// </summary>
        private void GroupHeader_Tapped(object sender, TappedRoutedEventArgs e)
        {

            FillGroupPicker();

            // Sized BEFORE it is shown, and that order is the whole of the fix for the
            // twitch.
            //
            // Visibility used to come first, so the sheet was laid out and painted once at
            // its natural scale - full size - and only then did the first timer tick drop it
            // to 0.55 and start growing. One frame at 100% followed by a jump to 55% is the
            // 抽搐: it looked like the sheet flinched before expanding.
            ResetSheetTransform(0.55f, 0f);

            LibraryGroupPickerHost.Visibility = Visibility.Visible;

            PlaySheetAnimation(from: 0.55f, to: 1f, fromOpacity: 0f, toOpacity: 1f);
        }

        /// <summary>
        /// Puts the sheet at a given scale and opacity without animating.
        ///
        /// <para>Called before the sheet is made visible, so the very first frame it paints is
        /// already the small one. Setting these properties on an element that is still
        /// Collapsed is free - nothing is measured or painted until it is shown.</para>
        /// </summary>
        private void ResetSheetTransform(float scaleTo, float opacityTo)
        {
            var sheet = LibraryGroupPickerSheet;

            var scale = sheet.RenderTransform as ScaleTransform ?? new ScaleTransform();

            sheet.RenderTransform = scale;

            scale.ScaleX = scaleTo;

            scale.ScaleY = scaleTo;

            sheet.Opacity = opacityTo;
        }

        /// <summary>
        /// The expansion: the sheet grows out of the middle while the list behind it softens.
        ///
        /// <para><b>Driven frame by frame, not by an animation.</b> Three earlier attempts all
        /// took the process down: a compositor StartAnimation on the scroll port's visual
        /// (0xc000027b on the XAML side), and a code-built Storyboard whose target could not be
        /// resolved through the XAML namescope (0x80070578 from combase). A DispatcherQueueTimer
        /// asks the UI thread for a tick, writes two plain properties, and returns - nothing in
        /// it can fail on a namescope, a compositor, or an element's visual lifetime.</para>
        ///
        /// <para><b>Eased, not linear.</b> The 0-1 progress is cubed out of the way by
        /// <see cref="Ease"/>: an expanding surface that moves at constant speed reads as
        /// mechanical, and the whole point of the motion is that the letters arrive.</para>
        /// </summary>
        private void PlaySheetAnimation(float from, float to, float fromOpacity, float toOpacity)
        {
            _sheetAnimation?.Stop();

            var sheet = LibraryGroupPickerSheet;

            var scale = sheet.RenderTransform as ScaleTransform ?? new ScaleTransform();

            sheet.RenderTransform = scale;

            var steps = 16;

            var step = 0;

            var timer = DispatcherQueue.CreateTimer();

            timer.Interval = TimeSpan.FromMilliseconds(12);

            timer.IsRepeating = true;

            timer.Tick += (_, _) =>
            {
                step++;

                var progress = Ease((float)step / steps);

                scale.ScaleX = from + ((to - from) * progress);

                scale.ScaleY = scale.ScaleX;

                sheet.Opacity = fromOpacity + ((toOpacity - fromOpacity) * progress);

                // The list softens over the same span, so the two movements are one gesture
                // rather than a fade and a grow that happen to overlap.
                LibraryScroll.Opacity = 1.0 - progress;

                if (step < steps)
                {
                    return;
                }

                timer.Stop();

                sheet.Opacity = toOpacity;

                scale.ScaleX = to;

                scale.ScaleY = to;

                LibraryScroll.Opacity = 1.0 - toOpacity;
            };

            _sheetAnimation = timer;

            timer.Start();
        }

        /// <summary>Fast at the start, settled at the end: cubic ease-out.</summary>
        private static float Ease(float t)
        {
            var inverse = 1f - t;

            return 1f - (inverse * inverse * inverse);
        }

        /// <summary>
        /// Builds the letter buttons into <see cref="LibraryGroupPickerLetters"/>.
        ///
        /// <para>Rebuilt on every open rather than cached: which buckets have content is a
        /// function of the current list, and a cached grid would keep pointing at headings
        /// that no longer exist.</para>
        /// </summary>
        private void FillGroupPicker()
        {
            LibraryGroupPickerLetters.Children.Clear();

            LibraryGroupPickerLetters.ColumnDefinitions.Clear();

            LibraryGroupPickerLetters.RowDefinitions.Clear();

            var entries = BuildGroupPickerEntries();

            var columns = System.Math.Min(PickerColumns, System.Math.Max(1, entries.Count));

            for (var column = 0; column < columns; column++)
            {
                LibraryGroupPickerLetters.ColumnDefinitions.Add(new ColumnDefinition());
            }

            var rows = (entries.Count + columns - 1) / columns;

            for (var row = 0; row < rows; row++)
            {
                LibraryGroupPickerLetters.RowDefinitions.Add(new RowDefinition());
            }

            var current = CurrentGroupKey();

            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];

                var letter = new Button
                {
                    Content = entry.Letter,
                    Tag = entry.Letter,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),

                    // 1, not 0: the hover outline is the same border, just coloured. Zero
                    // thickness would reserve no room and the cell would shift 1px on hover.
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    Style = (Style)Resources["MpvLetterButtonStyle"],

                    // An empty bucket cannot be clicked. A grey letter that still accepted a
                    // press would scroll nowhere, which reads as a broken button.
                    IsEnabled = entry.HasContent,
                };

                letter.Click += GroupPickerItem_Click;

                // Hover rendering. The style's template is deliberately bare - one
                // ContentPresenter and no visual states - so there is nothing for a
                // pointer to light up. A faint accent wash does it: the glyph already
                // carries the meaning, and tinting the ink would fight the accent that
                // marks where the reader already is.
                // The hover pair: a darkened fill and a hairline outline.
                //
                // Same shape as the card hover frame - radius 8, 1px stroke - so a letter
                // and a card answer the pointer the same way. The fill DARKENS rather than
                // tinting with the accent: in a dense grid of glyphs an accent wash reads as
                // "this one is selected", which is what the full-strength accent is already
                // saying about the letter the reader is standing on.
                var hoverFill = new SolidColorBrush(Windows.UI.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

                var hoverStroke = new SolidColorBrush(Windows.UI.Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));

                var clearFill = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

                var clearStroke = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

                letter.PointerEntered += (s, _) =>
                {
                    // A dimmed bucket cannot be clicked, so it must not light up either: a
                    // hover wash on a dead letter promises a jump that will not happen.
                    if (((Button)s).IsEnabled)
                    {
                        ((Button)s).Background = hoverFill;

                        ((Button)s).BorderBrush = hoverStroke;
                    }
                };

                letter.PointerExited += (s, _) =>
                {
                    ((Button)s).Background = clearFill;

                    ((Button)s).BorderBrush = clearStroke;
                };

                if (!entry.HasContent)
                {
                    letter.Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"];
                }
                else if (entry.Letter == current)
                {
                    // Where the reader already is, in the accent: a plain dark weight was
                    // indistinguishable from every other letter that has content.
                    letter.Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];
                }

                Grid.SetRow(letter, index / columns);

                Grid.SetColumn(letter, index % columns);

                LibraryGroupPickerLetters.Children.Add(letter);
            }
        }

        /// <summary>
        /// What the sheet offers: every bucket under a letter sort, only the real headings
        /// under any other.
        ///
        /// <para>A letter sort is a closed set - "is there anything under Q" needs Q to be
        /// visible and dimmed when the answer is no. Years, artists and months have no such
        /// set: padding those would invent headings the list does not have.</para>
        /// </summary>
        private List<LibraryIndexBucket> BuildGroupPickerEntries()
        {
            var keyType = GroupKeyFor(EffectiveMusicSort, _musicGrouping == MusicGrouping.Albums);

            if (keyType == LibraryGroupKey.Letter)
            {
                return LibraryIndexLetter.BuildRail(_groupHeaders.Keys);
            }

            return _groupHeaders.Keys
                .Select(key => new LibraryIndexBucket(LabelForPicker(key), true))
                .ToList();
        }

        /// <summary>
        /// What one button prints: a letter prints its bucket, anything else its own heading
        /// label, because a year or an artist name is what the reader is looking for.
        /// </summary>
        private string LabelForPicker(string key)
        {
            if (_groupHeaders.TryGetValue(key, out var header)
                && header is ContentPresenter { Content: VideoFolderGroup group })
            {
                return group.Name;
            }

            return key;
        }

        /// <summary>
        /// Closes the sheet when the pointer is pressed on the empty area around it.
        ///
        /// <para><b>Press, not tap, and that is on purpose.</b> A tap on empty space used to
        /// close the sheet, which meant a mis-aimed click while reaching for a letter threw
        /// the reader back to the list. The request was 「不是随便点到某个地方就可以退出去，
        /// 必须要点到某个字母、某个按钮才会退出去」: a pressed click outside is a deliberate
        /// 'not this' and still closes, but a stray tap does nothing.</para>
        /// </summary>
        private void LibraryGroupPickerBackdrop_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            CloseGroupPicker();
        }

        /// <summary>
        /// Takes the sheet down with no motion.
        ///
        /// <para>For the case where the list underneath is being replaced rather than the
        /// reader closing the sheet: switching library section rebuilds every heading, so
        /// there is nothing for a shrink to land on. Animating here would play a close over
        /// content that has already changed.</para>
        /// </summary>
        private void HideGroupPicker()
        {
            _sheetAnimation?.Stop();

            LibraryGroupPickerHost.Visibility = Visibility.Collapsed;

            LibraryScroll.Opacity = 1.0;

            ResetSheetTransform(1f, 1f);
        }

        /// <summary>Hides the sheet, if it is up.</summary>
        private void CloseGroupPicker()
        {
            // Shrinks back the way it came, then hides. Hiding first would make the sheet
            // vanish rather than close, and the list would snap to full weight under nothing.
            _sheetAnimation?.Stop();

            var sheet = LibraryGroupPickerSheet;

            var scale = sheet.RenderTransform as ScaleTransform ?? new ScaleTransform();

            sheet.RenderTransform = scale;

            var steps = 10;

            var step = 0;

            var timer = DispatcherQueue.CreateTimer();

            timer.Interval = TimeSpan.FromMilliseconds(12);

            timer.IsRepeating = true;

            timer.Tick += (_, _) =>
            {
                step++;

                var progress = Ease((float)step / steps);

                var shrink = 1f - (0.45f * progress);

                scale.ScaleX = shrink;

                scale.ScaleY = shrink;

                sheet.Opacity = 1f - progress;

                LibraryScroll.Opacity = progress;

                if (step < steps)
                {
                    return;
                }

                timer.Stop();

                LibraryGroupPickerHost.Visibility = Visibility.Collapsed;

                sheet.Opacity = 1f;

                scale.ScaleX = 1f;

                scale.ScaleY = 1f;

                LibraryScroll.Opacity = 1.0;
            };

            _sheetAnimation = timer;

            timer.Start();
        }

        /// <summary>Jumps to the heading that was picked, and closes the sheet.</summary>
        private void GroupPickerItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: string key })
            {
                return;
            }

            if (_groupHeaders.TryGetValue(key, out var header))
            {
                header.StartBringIntoView(new BringIntoViewOptions
                {
                    // A little air above the heading, so the row it labels is not pinned to the
                    // very top edge of the scroll port.
                    VerticalAlignmentRatio = 0.1,
                });
            }

            CloseGroupPicker();
        }

        /// <summary>Which heading is nearest the top of the port, as a plain key.</summary>
        private string CurrentGroupKey()
        {
            foreach (var (key, header) in _groupHeaders)
            {
                if (header.TransformToVisual(LibraryScroll).TransformPoint(new Windows.Foundation.Point(0, 0)).Y >= 0)
                {
                    return key;
                }
            }

            return _groupHeaders.Count > 0 ? _groupHeaders.Keys.First() : string.Empty;
        }


        /// <summary>
        /// Fills a grouped music tab: songs under headings, or albums as cards.
        ///
        /// <para><b>What groups by what.</b> The sort decides the headings. A-Z and Z-A
        /// file under index letters; the year sort files under years; the artist sort
        /// files under artist names. That is why the grouping lives in
        /// <see cref="LibraryGrouper"/> rather than here: the three tabs and four key
        /// types would otherwise be twelve chances to disagree about where an untagged
        /// file goes.</para>
        ///
        /// <para><b>Albums become cards, not headings.</b> The Albums tab used to put the
        /// album name in a heading and hang its tracks beneath as track cards. It now puts
        /// one ALBUM card in the grid, captioned with the album and its artist - the same
        /// shape as the artist page's album grid. A card needs an entry to render, so each
        /// album contributes its first track as a carrier and the caption is overwritten;
        /// the album's real track list comes from <see cref="OpenAlbum"/>, which reads the
        /// whole library rather than this carrier.</para>
        /// </summary>
        private void BuildMusicTagGroups(List<LibraryEntry> entries)
        {
            VideoFolderGroups.Children.Clear();

            var albumMode = _musicGrouping == MusicGrouping.Albums;

            var cardTemplate = (DataTemplate)Resources["LibraryCardControlTemplate"];

            // The ONE-LINE header, the same one the artists tab uses. The music header
            // carried a 56px sleeve, the album name on its own row, the path under it and
            // a track count at the trailing edge - which was right when the heading WAS the
            // album and the cards under it were its tracks. Now the heading is a letter or a
            // year and the cards are albums or songs, so a sleeve for it is a picture of
            // nothing and the count read 0 on every row.

            var key = GroupKeyFor(EffectiveMusicSort, albumMode);

            // One item per heading for the Albums tab: the album's carrier. Songs tab
            // keeps one item per track, because a song card stands for a song.
            var sources = albumMode ? AlbumCarriers(entries) : entries;

            var groups = LibraryGrouper.Group(
                Enumerable.Range(0, sources.Count).ToList(),
                key,
                i => albumMode ? sources[i].Album : sources[i].Title,
                i => albumMode ? sources[i].Year : sources[i].Year,
                i => sources[i].Artist,
                i => sources[i].AddedAt,
                ch => PinyinInitial.For(ch.ToString()),
                descending: EffectiveMusicSort == VideoSortMode.NameDesc);

            _groupHeaders.Clear();

            _groupItems.Clear();

            foreach (var group in groups)
            {
                // The heading: a TextBlock that is the hit target, and nothing else.
                //
                // LEFT, not Stretch. The Border used to fill the row, so the whole width of
                // the grid was clickable and the pointer grew the letter from wherever it
                // happened to be. Only the words are the target now - "应该是只在文字上交互
                // 而不是一整行都是按钮".
                //
                // No Box: a Border with no background and no border paints nothing, which is
                // the point. What it has is a Tapped handler and a Tag, so the words are
                // clickable without a control template putting a rectangle around them.
                var headerLabel = new TextBlock
                {
                    Text = LabelForGroup(group),
                    FontSize = 22,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = (Brush)Application.Current.Resources["MpvAccentHeadingBrush"],
                    TextTrimming = TextTrimming.CharacterEllipsis,

                    // The growth happens about the text's own centre, and the transform has
                    // to be allowed to draw OUTSIDE the layout slot or the glyphs are clipped
                    // the moment they grow - which read as the heading vanishing on hover.
                    RenderTransformOrigin = new Windows.Foundation.Point(0, 0.5),
                };

                var header = new Border
                {
                    Child = headerLabel,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    Padding = new Thickness(0),

                    // The frame gutter, the same 6 the pictures carry. Without it the heading
                    // starts at the cell's outer edge and overhangs the thumbnails to the left.
                    Margin = new Thickness(CardMetrics.HoverFrameInset, 16, 0, 8),
                };

                header.Tag = group.SortKey;

                header.Tapped += GroupHeader_Tapped;

                // The only pointer feedback: the text grows from its left edge. A growth from
                // the left keeps the heading's left edge exactly where the thumbnails' is, so
                // hovering never makes the column look like it moved.
                header.PointerEntered += (_, _) => ScaleHeader(headerLabel, 1.08f);

                header.PointerExited += (_, _) => ScaleHeader(headerLabel, 1f);


                VideoFolderGroups.Children.Add(header);

                _groupHeaders.TryAdd(group.SortKey, header);

                var items = group.Items.Select(i => sources[i]).ToList();

                _groupItems[group.SortKey] = items;

                var repeater = new ItemsRepeater
                {
                    ItemTemplate = cardTemplate,
                    ItemsSource = items,
                };

                repeater.Layout = AlbumCardLayout();

                repeater.ElementPrepared += LibraryGrid_ElementPrepared;

                VideoFolderGroups.Children.Add(repeater);
            }
        }

        /// <summary>Which heading a sort produces.</summary>
        private static LibraryGroupKey GroupKeyFor(VideoSortMode sort, bool albumMode) => sort switch
        {
            VideoSortMode.Year => LibraryGroupKey.Year,
            VideoSortMode.Artist => LibraryGroupKey.Artist,
            VideoSortMode.Added => LibraryGroupKey.AddedMonth,
            _ => LibraryGroupKey.Letter,
        };

        /// <summary>
        /// One track per album, chosen stably, for the Albums tab's cards.
        ///
        /// <para>Ordered by title so the carrier does not follow scan order: the same
        /// album must pick the same track on every rebuild, or its artwork would change
        /// when the user switched tabs.</para>
        /// </summary>
        private static List<LibraryEntry> AlbumCarriers(List<LibraryEntry> entries)
        {
            return entries
                .GroupBy(
                    entry => string.IsNullOrWhiteSpace(entry.Album) ? string.Empty : entry.Album,
                    StringComparer.CurrentCultureIgnoreCase)
                .Select(album => album
                    .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .First())
                .ToList();
        }

        /// <summary>
        /// What a heading prints.
        ///
        /// <para>The grouper returns an empty label for its unknown bucket because it
        /// cannot reach the language table; the page names it here.</para>
        /// </summary>
        private string LabelForGroup(LibraryGrouping group)
        {
            if (group.Label.Length > 0)
            {
                return group.Label;
            }

            return _musicGrouping == MusicGrouping.Albums
                ? AppContext.AppLang.LibraryUnknownAlbum
                : AppContext.AppLang.LibraryUnknownArtist;
        }

        /// <summary>
        /// Fills the artists tab: one circular tile per artist, filed under letters.
        ///
        /// <para><b>Grouped by LETTER, not by artist.</b> A repeater draws its items
        /// across the row, so a one-item repeater is one tile on a line of its own: the
        /// tab became a single column of circles, each under a heading repeating the name
        /// printed on the tile below it.</para>
        ///
        /// <para><b>The tile is a carrier, not a track.</b> Each artist contributes
        /// exactly one entry - their first track by title - so the grid holds people
        /// rather than songs. The artist's real track list is re-derived by
        /// <see cref="OpenArtist"/>.</para>
        /// </summary>
        private void BuildArtistTiles(List<LibraryEntry> entries)
        {
            VideoFolderGroups.Children.Clear();

            var cardTemplate = (DataTemplate)Resources["LibraryCardControlTemplate"];


            var carriers = entries
                .GroupBy(
                    entry => string.IsNullOrWhiteSpace(entry.Artist) ? string.Empty : entry.Artist,
                    StringComparer.CurrentCultureIgnoreCase)
                .Select(artist => artist
                    .OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
                    .First())
                .ToList();

            // Artists are never sorted - the tab has no sort menu - so the key is always
            // the letter. Expressed through the same grouper so a Chinese artist lands in
            // 拼音X here exactly as it does on the other two tabs.
            var groups = LibraryGrouper.Group(
                Enumerable.Range(0, carriers.Count).ToList(),
                LibraryGroupKey.Letter,
                i => carriers[i].Artist,
                i => carriers[i].Year,
                i => carriers[i].Artist,
                i => carriers[i].AddedAt,
                ch => PinyinInitial.For(ch.ToString()));

            _groupHeaders.Clear();

            _groupItems.Clear();

            foreach (var group in groups)
            {
                // A plain TextBlock in a hit-testing Border, not a Button.
                //
                // A heading is a LABEL, and a Button brings its own box: a Rest fill, a
                // hover fill, a pressed fill and a focus ring, all of which draw a
                // rectangle around a single letter. What the heading should do is grow a
                // little under the pointer, which is a property of the text, not of a
                // control template.
                //
                // The Button was added in an earlier pass to give this a click pattern and
                // an automation name. Both are kept: a Border with a Tapped handler still
                // hit-tests, and AutomationProperties still names it.
                var headerLabel = new TextBlock
                {
                    Text = LabelForGroup(group),
                    FontSize = 22,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = (Brush)Application.Current.Resources["MpvAccentHeadingBrush"],
                    TextTrimming = TextTrimming.CharacterEllipsis,

                    // Grows from its left edge so the column never looks like it moved, and
                    // may draw outside its slot or the glyphs are clipped as they grow.
                    RenderTransformOrigin = new Windows.Foundation.Point(0, 0.5),
                };

                var header = new Border
                {
                    Child = headerLabel,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    Padding = new Thickness(0),

                    // The frame gutter, the same 6 the pictures carry. Without it the heading
                    // starts at the cell's outer edge and overhangs the thumbnails to the left.
                    Margin = new Thickness(CardMetrics.HoverFrameInset, 16, 0, 8),
                };

                header.Tag = group.SortKey;

                header.Tapped += GroupHeader_Tapped;

                // The only pointer feedback: the text grows from its left edge. No fill, no
                // ring, no box - the heading is a label that happens to be clickable.
                header.PointerEntered += (_, _) => ScaleHeader(headerLabel, 1.08f);

                header.PointerExited += (_, _) => ScaleHeader(headerLabel, 1f);

            AutomationProperties.SetAutomationId(header, "LibraryGroupHeader");

                VideoFolderGroups.Children.Add(header);

                _groupHeaders.TryAdd(group.SortKey, header);

                var items = group.Items.Select(i => carriers[i]).ToList();

                _groupItems[group.SortKey] = items;

                var repeater = new ItemsRepeater
                {
                    ItemTemplate = cardTemplate,
                    ItemsSource = items,
                };

                repeater.Layout = AlbumCardLayout();

                repeater.ElementPrepared += LibraryGrid_ElementPrepared;

                VideoFolderGroups.Children.Add(repeater);
            }
        }


        /// <summary>
        /// The tick boxes of the rows currently built, so the page can repaint them
        /// without rebuilding the list.
        ///
        /// Keyed by ENTRY rather than held as a list of controls: the entry is what the
        /// tick is about, and a row element has no stable identity across a rebuild.
        /// </summary>
        private readonly Dictionary<LibraryEntry, (Button Box, FontIcon Glyph)> _listRows = [];

        /// <summary>
        /// Builds the music library in LIST mode.
        ///
        /// <para><b>Two shapes, one method.</b> On Songs and Albums a heading is followed by
        /// its rows. On Artists the unit is an ALBUM, not a person: the album card sits on
        /// the left and that album's own tracks are the rows on the right - the user's own
        /// arrangement ("按专辑分段：每张专辑一组（左卡 + 它自己的歌）").</para>
        ///
        /// <para>Rows rather than cards because the two answer different questions: a card
        /// wall asks "which one", a list asks "what exactly is in here". The columns are the
        /// album page's own (title / artist / genre / length), so a row means the same thing
        /// wherever it appears.</para>
        /// </summary>
        private void BuildMusicListGroups(List<LibraryEntry> entries)
        {
            LibraryListGroups.Children.Clear();

            _listRows.Clear();
            _listRowOrdinal = 0;

            if (_musicGrouping == MusicGrouping.Artists)
            {
                BuildArtistListRows(entries);

                return;
            }

            // Songs and Albums share the grouped list: the same heading key the cards use,
            // so switching modes does not reshuffle what the reader was looking at.
            var albumMode = _musicGrouping == MusicGrouping.Albums;

            var key = GroupKeyFor(EffectiveMusicSort, albumMode);

            var sources = albumMode ? AlbumCarriers(entries) : entries;

            var groups = LibraryGrouper.Group(
                Enumerable.Range(0, sources.Count).ToList(),
                key,
                i => albumMode ? sources[i].Album : sources[i].Title,
                i => sources[i].Year,
                i => sources[i].Artist,
                i => sources[i].AddedAt,
                ch => PinyinInitial.For(ch.ToString()),
                descending: EffectiveMusicSort == VideoSortMode.NameDesc);

            foreach (var group in groups)
            {
                LibraryListGroups.Children.Add(BuildListHeading(LabelForGroup(group)));

                foreach (var index in group.Items)
                {
                    var entry = sources[index];
                    FrameworkElement row = albumMode
                        ? BuildMusicCollectionRow(entry.AlbumTitle, entry.AlbumArtistText, () => OpenAlbum(entry.Album))
                        : BuildListRow(entry, showAlbum: true);
                    LibraryListGroups.Children.Add(row);
                }
            }
        }

        private void BuildArtistListRows(List<LibraryEntry> entries)
        {
            var lang = AppContext.AppLang;
            foreach (var artist in entries.GroupBy(entry => entry.Artist, StringComparer.CurrentCultureIgnoreCase))
            {
                var name = artist.Key;
                var title = string.IsNullOrWhiteSpace(name) ? lang.LibraryUnknownArtist : name;
                var count = string.Format(lang.PlaylistItemCount, artist.Count());
                LibraryListGroups.Children.Add(BuildMusicCollectionRow(title, count, () => OpenArtist(name)));
            }
        }

        private static Button BuildMusicCollectionRow(string title, string detail, Action open)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrWhiteSpace(detail))
            {
                content.Children.Add(new TextBlock
                {
                    Text = detail,
                    Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            }

            var button = new Button
            {
                Content = content,
                Style = (Style)Application.Current.Resources["MpvPageActionButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetName(button, title);
            ToolTipService.SetToolTip(button, title);
            button.Click += (_, _) => open();
            return button;
        }

        /// <summary>A group heading in list mode: the same words, sized for a list.</summary>
        private TextBlock BuildListHeading(string label)
        {
            return new()
            {
                Text = label,
            Margin = new Thickness(CardMetrics.HoverFrameInset, 16, 0, 8),
            FontSize = 22,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["MpvAccentHeadingBrush"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }

        /// <summary>
        /// One row: tick box, play disc, title, artist, genre, length.
        ///
        /// <para><b>Not a ListView.</b> The card wall is a repeater and these rows hang off
        /// the same grouping; a ListView would want its own ItemsSource and the two would
        /// disagree about what is on screen.</para>
        ///
        /// <para>Clicking the row follows the card's rule exactly: in selection mode it
        /// ticks, otherwise it plays or opens (see HandleRowActivation).</para>
        /// </summary>
        private Border BuildListRow(LibraryEntry entry, bool showAlbum = false)
        {
            var row = new Grid
            {
                // 46, measured from the reference: its band is 80 physical px at 175%
                // DPI = 45.7 DIP. It was 44. The band's own height IS the row's, because
                // the reference puts no gap between its rows that this app should copy -
                // its pitch comes from its own list spacing.
                MinHeight = 46,
                ColumnSpacing = 12,
            };

            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 96 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });

            // The album column exists only where the rows are a mixed set. On an album
            // or artist page every row would repeat the same word, which is the one thing
            // the reference does NOT do: its album page has four columns and its library
            // list has five.
            if (showAlbum)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            }

            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 56 });

            // Column indices, DERIVED from the shape rather than counted by hand.
            //
            // Hand-counting here already cost one build: the first version wrote the
            // length column as 7 when the row had seven definitions (0..6), and
            // Grid.SetColumn past the last one throws - inside a page that Frame.Navigate
            // wraps, so the symptom was not an error but a window that closed. Deriving
            // each index from the previous one makes that class of mistake impossible
            // rather than merely fixed.
            const int tickColumn = 0;
            const int playColumn = 1;
            const int titleColumn = 2;
            const int artistColumn = 3;

            var albumColumn = artistColumn + 1;

            var genreColumn = showAlbum ? albumColumn + 1 : albumColumn;

            var lengthColumn = genreColumn + 1;

            var columnCount = lengthColumn + 1;

            // A real check, not Debug.Assert: that call is compiled out of Release, and
            // Release is the only configuration that ever runs here - so it would guard
            // nothing. The condition is a fact about this method's own two halves, so it
            // is decided once at build time of the row, not per frame.
            if (row.ColumnDefinitions.Count != columnCount)
            {
                throw new InvalidOperationException(
                    $"list row declared {row.ColumnDefinitions.Count} columns but indexes {columnCount}");
            }

            var tick = new Button
            {
                Width = 20,
                Height = 20,
                Padding = new Thickness(0),
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,

                // **No MpvCardIconButtonStyle.** That style is declared inside
                // LibraryCard.xaml own resource dictionary, not in this page, so
                // Resources[...] threw KeyNotFoundException the moment a row was built -
                // which is what took the window down when the list mode was first opened.
                // The tick box sets its own surface anyway (ApplyListRowState), so what it
                // needs from a style is only the transparent chrome.
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                // Opacity rather than Visibility: the box keeps its slot, so the title
                // does not jump sideways when the pointer arrives.
                Opacity = 0,

            };

            var tickGlyph = new FontIcon
            {
                FontSize = 12,
                Glyph = entry.SelectionGlyph,
            };

            tick.Content = tickGlyph;

            tick.Click += (_, _) =>
            {
                ToggleEntryOnCurrentPage(entry);

                UpdateSelectionBar();

                RefreshListRowTicks();
            };

            AutomationProperties.SetName(tick, AppContext.AppLang.LibraryCardSelect);

            ToolTipService.SetToolTip(tick, AppContext.AppLang.LibraryCardSelect);

            Grid.SetColumn(tick, tickColumn);
            row.Children.Add(tick);

            var play = new Button
            {
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
            };

            var playGlyph = new FontIcon
            {
                FontFamily = (FontFamily)Application.Current.Resources["MpvIconFontFamily"],
                FontSize = 14,
                // F605: the same play glyph the album page and the card discs use.
                // E768 is Segoe Fluent Icons own triangle and this font has no such
                // codepoint - it drew a slash, which is what the first list-mode
                // screenshot showed.
                Glyph = "\uF605",
            };

            play.Content = playGlyph;
            play.Click += (_, _) => HandleRowActivation(entry, playOnly: true);

            AutomationProperties.SetName(play, AppContext.AppLang.LibraryCardPlay);

            ToolTipService.SetToolTip(play, AppContext.AppLang.LibraryCardPlay);

            Grid.SetColumn(play, playColumn);
            row.Children.Add(play);

            row.Children.Add(ListCell(entry.Title, titleColumn, primary: true, end: false));
            // Fallbacks, not raw tags: a file whose index entry carries no artist would
            // leave the column blank, which reads as a rendering bug rather than as a fact
            // about the file. The same two words the cards and the album page use.
            var lang = AppContext.AppLang;

            row.Children.Add(ListCell(
                string.IsNullOrWhiteSpace(entry.Artist) ? lang.LibraryUnknownArtist : entry.Artist,
                artistColumn,
                primary: false,
                end: false));

            if (showAlbum)
            {
                row.Children.Add(ListCell(
                    string.IsNullOrWhiteSpace(entry.Album) ? lang.LibraryUnknownAlbum : entry.Album,
                    albumColumn,
                    primary: false,
                    end: false));
            }

            row.Children.Add(ListCell(
                string.IsNullOrWhiteSpace(entry.Genre) ? lang.LibraryUnknownGenre : entry.Genre,
                genreColumn,
                primary: false,
                end: false));
            row.Children.Add(ListCell(entry.DurationText, lengthColumn, primary: false, end: true));

            // The whole-row target, underneath the two buttons so they keep their presses -
            // the same z-order arrangement the card uses for its tick box.
            var hit = new Button
            {
                Opacity = 0,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
            };

            Grid.SetColumnSpan(hit, columnCount);

            AutomationProperties.SetName(hit, entry.Title);
            hit.Click += (_, _) => HandleRowActivation(entry, playOnly: false);

            Canvas.SetZIndex(hit, -1);

            row.Children.Add(hit);

            var banded = (_listRowOrdinal++ % 2) == 0;
            var border = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = row,
            };
            var hovered = false;
            var cells = row.Children.OfType<TextBlock>().ToArray();

            void RefreshAppearance()
            {
                var emphasized = entry.IsNowPlaying || entry.IsSelected;
                var tinted = emphasized || banded || hovered;
                border.Background = tinted ? ThemeResource.Brush(border, "MpvCardHoverScrimBrush") : null;
                border.BorderBrush = hovered ? ThemeResource.Brush(border, "MpvCardFrameBrush")
                    : tinted ? ThemeResource.Brush(border, "MpvRowFrameBrush") : null;
                tick.Opacity = hovered || entry.IsSelected || tick.FocusState != FocusState.Unfocused ? 1 : 0;
                play.Opacity = hovered || entry.IsNowPlaying || play.FocusState != FocusState.Unfocused ? 1 : 0;
                playGlyph.Foreground = ThemeResource.Brush(border,
                    emphasized ? "AccentTextFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");

                foreach (var cell in cells)
                {
                    var column = Grid.GetColumn(cell);
                    cell.Foreground = ThemeResource.Brush(border, emphasized ? "AccentTextFillColorPrimaryBrush"
                        : column == titleColumn ? "TextFillColorPrimaryBrush"
                        : column == lengthColumn ? "TextFillColorTertiaryBrush" : "TextFillColorSecondaryBrush");
                }
            }

            void EntryChanged(object? sender, PropertyChangedEventArgs args)
            {
                if (args.PropertyName is nameof(LibraryEntry.IsNowPlaying) or nameof(LibraryEntry.IsSelected))
                {
                    RefreshAppearance();
                }
            }

            void SetHovered(bool value)
            {
                hovered = value;
                RefreshAppearance();
            }

            border.Loaded += (_, _) =>
            {
                entry.PropertyChanged += EntryChanged;
                RefreshAppearance();
            };
            border.Unloaded += (_, _) => entry.PropertyChanged -= EntryChanged;
            border.ActualThemeChanged += (_, _) => RefreshAppearance();
            border.PointerEntered += (_, _) => SetHovered(true);
            border.PointerExited += (_, _) => SetHovered(false);
            border.PointerCanceled += (_, _) => SetHovered(false);
            tick.GotFocus += (_, _) => RefreshAppearance();
            tick.LostFocus += (_, _) => RefreshAppearance();
            play.GotFocus += (_, _) => RefreshAppearance();
            play.LostFocus += (_, _) => RefreshAppearance();

            _listRows[entry] = (tick, tickGlyph);
            ApplyListRowState(entry, tick, tickGlyph);
            return border;
        }

        private int _listRowOrdinal;

        /// <summary>One text cell of a row.</summary>
        private static TextBlock ListCell(string text, int column, bool primary, bool end)
        {
            var cell = new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            cell.Foreground = (Brush)Application.Current.Resources[
                end ? "TextFillColorTertiaryBrush"
                    : primary ? "TextFillColorPrimaryBrush"
                    : "TextFillColorSecondaryBrush"];

            if (end)
            {
                cell.HorizontalAlignment = HorizontalAlignment.Right;
                cell.Margin = new Thickness(0, 0, 12, 0);
            }

            Grid.SetColumn(cell, column);

            return cell;
        }

        /// <summary>
        /// A row was clicked.
        ///
        /// <para><b>In selection mode the row ticks.</b> The user's rule for cards, applied
        /// to rows so the two cannot disagree: once something is ticked, a click on the body
        /// of an item is about the selection. The play disc is exempt and still plays - it
        /// says what it does.</para>
        /// </summary>
        private void HandleRowActivation(LibraryEntry entry, bool playOnly)
        {
            if (_selectionMode && !playOnly)
            {
                ToggleEntryOnCurrentPage(entry);

                UpdateSelectionBar();

                RefreshListRowTicks();

                return;
            }

            HandleCardActivation(entry);
        }

        /// <summary>Repaints every row's tick box from the entries.</summary>
        private void RefreshListRowTicks()
        {
            foreach (var (entry, (box, glyph)) in _listRows)
            {
                ApplyListRowState(entry, box, glyph);
            }
        }

        /// <summary>
        /// One row's tick box: accent-filled when ticked, hollow otherwise.
        ///
        /// The same two brushes the card's tick box reads, so a ticked row and a ticked card
        /// are the same mark.
        /// </summary>
        private static void ApplyListRowState(LibraryEntry entry, Button box, FontIcon glyph)
        {
            var ticked = entry.IsSelected;

            glyph.Glyph = entry.SelectionGlyph;

            // A ticked row keeps its box on screen; an unticked one leaves that to the
            // pointer (see BuildListRow). This is the statement half of the rule.
            if (ticked)
            {
                box.Opacity = 1;
            }

            // The same two pairs LibraryCard.UpdateSelectionBoxForState uses, so a ticked
            // row and a ticked card are literally the same mark: accent fill + contrast
            // ink when ticked, the neutral surface and ring when not.
            box.Background = (Brush)Application.Current.Resources[
                ticked ? "AccentFillColorDefaultBrush" : "MpvCardTickBoxFillBrush"];

            box.BorderBrush = (Brush)Application.Current.Resources[
                ticked ? "AccentFillColorDefaultBrush" : "MpvCardTickBoxRingBrush"];

            glyph.Foreground = (Brush)Application.Current.Resources[
                ticked ? "TextOnAccentFillColorPrimaryBrush" : "MpvCardTickGlyphBrush"];
        }

        /// <summary>
        /// Fills in album / artist / length for the music entries, in one batch.
        ///
        /// The folder scan cannot carry these: it enumerates paths and never opens
        /// a file, because doing so for a thousand-track folder takes minutes.
        /// Reading them afterwards keeps the grid on screen while the tags arrive,
        /// and only the music library pays for it.
        /// </summary>
        private async Task LoadMusicTagsAsync(int generation)
        {
            // Local files only. A path on a share would be opened per track over the
            // network with no cap and no cancellation, which is the uncapped I/O this
            // feature must not do; a share's own files come from the source's listing
            // and carry the file name as their caption.
            var audio = _libraryAll
                .Where(e => !e.IsVideo && !e.IsNetworkPath && MediaKinds.IsAudio(e.Path))
                .ToList();

            if (audio.Count == 0)
            {
                return;
            }

            var paths = audio.Select(e => e.Path).ToList();

            try
            {
                var tags = await LibraryTagsReader.ReadAsync(paths);

                if (generation != _libraryGeneration)
                {
                    return;
                }

                // Album sizes, counted ONCE from the entries that are about to be
                // rebuilt. Doing it inside the loop would make it O(n^2) over a
                // library of a thousand tracks.
                //
                // Keyed by PATH, not by album name. The entries here have not been
                // through the tag pass yet - their Album is empty, because a history
                // entry never opens the file - so counting by album name groups every
                // track into one bucket in the first pass while the second pass looks
                // up real tag names and finds nothing. Measured: the count stayed
                // null for a one-track album until this changed.

                for (var i = 0; i < _libraryAll.Count; i++)
                {
                    var entry = _libraryAll[i];

                    if (!tags.TryGetValue(entry.Path, out var found))
                    {
                        continue;
                    }

                    var replaced = LibraryEntry.FromFileWithTags(
                        entry.Path, entry.Title, entry.Time, found);

                    if (replaced is null)
                    {
                        continue;
                    }

                    // The tag read builds a NEW entry, and the thumbnail is not a
                    // tag - so it has to be carried across or the card loses its
                    // cover. This is the "cover shows once, then goes grey" bug:
                    // the thumbnails load into the instances this loop replaces.
                    //
                    // The instance being replaced is the authority: it already holds
                    // whatever LoadThumbnailsAsync decoded for this path.
                    if (entry.Thumbnail is { } existing)
                    {
                        replaced.SetThumbnail(existing);
                    }

                    // The tick is state on the ENTRY, so a rebuild that replaces the
                    // entry would silently untick a card the user had just selected.
                    // Outside the thumbnail check on purpose: selection must survive
                    // whether or not a cover has decoded yet, and the thumbnail source
                    // and the entry being replaced are different objects.
                    replaced.SetSelected(entry.IsSelected);

                    // Same argument for the playing marker, and the symptom is the
                    // same shape: the tags finish, the tree is rebuilt, and the
                    // stripe vanishes from under the user's eye. Carrying it here is
                    // what makes the marker survive a rebuild nobody asked for.
                    replaced.SetNowPlaying(entry.IsNowPlaying);

                    replaced.SetSelectionMode(_selectionMode);

                    _libraryAll[i] = replaced;
                }

                // Second pass: the count is per album, the entries are per file, and
                // the instances have just been replaced. Writing it here keeps
                // FromFileWithTags ignorant of a fact it cannot know from one file.
                //
                // The sizes are recounted HERE, from the entries as they now are.
                // The first count ran before the tag pass, when every Album was still
                // empty - so it grouped the whole library into one bucket. Counting
                // again after the pass is the fix, and it costs one pass over a list
                // that is already in memory.
                var albumSizes = _libraryAll
                    .Where(e => !e.IsVideo && MediaKinds.IsAudio(e.Path))
                    .GroupBy(e => string.IsNullOrWhiteSpace(e.Album) ? "\uFFFF" : e.Album,
                        StringComparer.CurrentCultureIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.Count(),
                        StringComparer.CurrentCultureIgnoreCase);

                for (var i = 0; i < _libraryAll.Count; i++)
                {
                    var entry = _libraryAll[i];

                    if (entry.IsVideo || !MediaKinds.IsAudio(entry.Path))
                    {
                        continue;
                    }

                    var key = string.IsNullOrWhiteSpace(entry.Album) ? "\uFFFF" : entry.Album;

                    if (albumSizes.TryGetValue(key, out var size) && entry.TrackCount is null)
                    {
                        _libraryAll[i] = entry.WithTrackCount(AlbumTrackCount.For(size));
                    }
                }

                // The grid holds the same objects the list did, so it has to be
                // handed the new instances rather than refreshed in place.
                if (_librarySection == LibrarySectionMusic && _libraryLoaded)
                {
                    ApplyLibraryFilter();
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "library: music tags unavailable");
            }
        }

        /// <summary>
        /// Fills in video lengths, so their cards can show one.
        ///
        /// <para><b>Why a pass of its own.</b> <see cref="LoadMusicTagsAsync"/> reads
        /// <c>MusicProperties</c>, which has no handler for a video container - it
        /// throws, the reader swallows it into <c>MusicTags.Empty</c>, and a video
        /// entry never gained a <c>Duration</c>. So the card's second line never
        /// appeared, which is what 「视频没有显示秒数」 was reporting: not a formatting
        /// bug, a missing read. Folding this into the music pass would not work
        /// either, because that one rebuilds entries through
        /// <c>FromFileWithTags</c> and would write empty music tags over the video
        /// entry's fields.</para>
        ///
        /// <para>Same shape as the music pass: cards first, numbers second, and the
        /// mutable state carried across so a cover that just decoded and a tick the
        /// user just made both survive the rebuild.</para>
        /// </summary>
        private async Task LoadVideoDurationsAsync(int generation)
        {
            // Local files only, for the same reason the music tag pass skips a share:
            // a length costs one open per file, and a listing is not worth an
            // uncapped burst of network I/O.
            var videos = _libraryAll
                .Where(e => e.IsVideo && !e.IsNetworkPath && e.Duration is null)
                .ToList();

            if (videos.Count == 0)
            {
                return;
            }

            var paths = videos.Select(e => e.Path).ToList();

            try
            {
                var lengths = await LibraryTagsReader.ReadDurationsAsync(paths);

                if (generation != _libraryGeneration)
                {
                    return;
                }

                for (var i = 0; i < _libraryAll.Count; i++)
                {
                    var entry = _libraryAll[i];

                    if (!entry.IsVideo || entry.Duration is not null)
                    {
                        continue;
                    }

                    if (!lengths.TryGetValue(entry.Path, out var length))
                    {
                        // No length from the index: leave the entry alone so the card
                        // keeps its one caption line. Writing a zero instead would
                        // print 0:00, which is a lie about the file.
                        continue;
                    }

                    _libraryAll[i] = entry.WithDuration(length);
                }

                // Rebuilt so the new second line actually appears: the entry carries
                // the length, but the card that drew it was built before the value
                // existed. Safe here because the caller has awaited the thumbnail
                // decodes - see FinishVideoDurationsAsync - so ResolveCover finds the
                // covers in _libraryThumbnails instead of racing them.
                if (_libraryLoaded)
                {
                    ApplyLibraryFilter();
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "library: video lengths unavailable");
            }
        }

        /// <summary>
        /// Groups video entries by the directory each was played from, ordered
        /// by folder name. Two directories that share a leaf name (two
        /// "Downloads" folders) stay separate groups: the key is the full path,
        /// only the label is the leaf.
        /// </summary>
        /// <summary>
        /// The card grid metrics, in one place.
        ///
        /// The flat grid's numbers live in MpvPlayerPage.xaml; these two repeaters are
        /// built in code and used to carry their own copy. When the card became 16:9
        /// the markup moved and these did not, which would have laid landscape cards
        /// out in square cells in both grouped views.
        ///
        /// 265 x 216 is the markup's pair: 253 of picture through 16:9 is 142, plus
        /// caption lines. Change both together - the markup comment says so too.
        /// </summary>
        /// <summary>
        /// The album grid: squarer, narrower tiles than the video grid.
        ///
        /// MinItemWidth 170 is the reference's own cover size (255 px at DPI 1.5), and
        /// MinItemHeight leaves room for a square cover plus the album and artist lines.
        ///
        /// Its own method rather than a parameter on CardLayout(): the two widths mean
        /// different things - a 16:9 card is 253 wide BECAUSE it is 142 tall, while a
        /// square tile is 170 for its own sake - and a shared method taking two magic
        /// numbers would hide which one belongs to which kind of card.
        /// </summary>
        /// <summary>
        /// The home section: two bands, watched and listened, each with its own grid.
        ///
        /// The home grid used to show every entry in one flow, and the two kinds of
        /// card are different shapes - a 16:9 frame and a square sleeve. Dropping a
        /// square card into a landscape cell is what made a music card read as "a
        /// strange rectangle": it was a square tile stretched into a 16:9 slot, with
        /// the same MinItemHeight as its neighbours.
        ///
        /// Two bands with two layouts fixes both the mixing and the shape, and it is
        /// why the home section reuses the group container: that container already
        /// holds a stack of header + repeater pairs, which is exactly two bands.
        /// </summary>
        private int BuildHomeSections(List<LibraryEntry> entries)
        {
            VideoFolderGroups.Children.Clear();

            _groupHeaders.Clear();

            var cardTemplate = (DataTemplate)Resources["LibraryCardControlTemplate"];
            var lang = AppContext.AppLang;
            var preferences = HomeNavigationPreferences
                .Read(AppContext.AppSetting.HomeNavigationPreferences)
                .Normalize();
            var visibleSections = preferences.HomeSections
                .Where(item => item.Visible
                    && HomeNavigationIds.HomeSections.Contains(item.Id, StringComparer.Ordinal))
                .ToList();
            var shown = 0;

            foreach (var section in visibleSections)
            {
                var wantListened = string.Equals(
                    section.Id, HomeNavigationIds.Listened, StringComparison.Ordinal);
                var band = entries
                    .Where(entry => !entry.IsFolderEntry && !entry.RemoteUp)
                    .Where(entry => HomeNavigationPolicy.MatchesSource(
                        entry.RemoteSourceId, entry.IsRemoteSource, section.Source))
                    .Where(entry =>
                    {
                        var remote = entry.RemoteSourceId != Guid.Empty || entry.IsRemoteSource;
                        var listened = HomeNavigationPolicy.IsListened(
                            remote, entry.IsVideo, MediaKinds.IsAudio(entry.Path));
                        return listened == wantListened;
                    })
                    .ToList();
                if (band.Count == 0)
                {
                    continue;
                }

                shown += band.Count;
                var caption = wantListened
                    ? lang.LibraryHomeRecentListened
                    : lang.LibraryHomeRecentWatched;
                AddHomeBand(section.Id, caption, band, isAlbum: wantListened, section.Rows);
            }

            return shown;

            void AddHomeBand(string id, string caption, List<LibraryEntry> band, bool isAlbum, int rows)
            {
                // A plain heading rather than the group header: these two bands are
                // not groups of a tag, they are the two halves of the home page, and
                // the count belongs nowhere in particular.
                //
                // The LEFT margin is the frame's gutter, and it is the whole of
                // 「视频音频卡片和最近观看这些主页文本的对齐应该是同内侧缩略图对齐，不是外部
                // 遮罩框」. Every card's cell begins with CardMetrics.HoverFrameInset of
                // empty gutter before its picture does, so a heading at margin 0 lined
                // up with the hover frame's outer edge - an invisible box - while the
                // thumbnails began 6 DIP further in. Indenting by the same 6 puts the
                // heading on the pictures' left edge.
                var heading = new TextBlock
                {
                    Text = caption,
                    Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                    Margin = new Thickness(CardMetrics.HoverFrameInset, 12, 0, 8),
                };
                AutomationProperties.SetAutomationId(heading, "HomeSectionHeading_" + id);

                VideoFolderGroups.Children.Add(heading);

                var repeater = new ItemsRepeater
                {
                    ItemTemplate = cardTemplate,
                    Layout = isAlbum ? AlbumCardLayout() : CardLayout(),
                    ItemsSource = band,
                };
                AutomationProperties.SetAutomationId(repeater, "HomeSectionCards_" + id);
                repeater.ElementPrepared += LibraryGrid_ElementPrepared;

                if (rows > 0)
                {
                    var full = band;
                    var lastCount = -1;
                    var contentWidth = isAlbum ? 150d : 222d;
                    var cellWidth = CardMetrics.CellWidthFor(contentWidth);
                    var spacing = CardMetrics.GridColumnSpacing;

                    void ApplyRowLimit()
                    {
                        var width = repeater.ActualWidth;
                        var columns = width > 0
                            ? Math.Max(1, (int)Math.Floor((width + spacing) / (cellWidth + spacing)))
                            : 0;
                        var count = HomeNavigationPolicy.TakeCount(rows, columns, full.Count);
                        if (count == lastCount)
                        {
                            return;
                        }

                        lastCount = count;
                        repeater.ItemsSource = count >= full.Count
                            ? full
                            : full.Take(count).ToList();
                    }

                    repeater.SizeChanged += (_, _) => ApplyRowLimit();
                    repeater.Loaded += (_, _) => ApplyRowLimit();
                }

                VideoFolderGroups.Children.Add(repeater);
            }
        }
        /// <summary>
        /// Points the flat grid's single ItemsRepeater at the cell shape its
        /// section needs.
        ///
        /// An ItemsRepeater has ONE Layout, and every section shares this
        /// repeater, so the shape has to be switched rather than declared. The
        /// markup carries the landscape one because that is what Home, Videos and
        /// Search use; only the music library is square.
        ///
        /// Assigning a new Layout is a full re-flow of the repeater, which is why
        /// this is called from ApplyLibraryFilter (once per filter change) and not
        /// from a size-changed handler.
        /// </summary>
        private void ApplyLibraryGridLayout(bool square)
        {
            if (square)
            {
                LibraryGrid.Layout = AlbumCardLayout();

                return;
            }

            // Rebuilt rather than restored from a field: UniformGridLayout is not
            // shared between two repeaters in this page, so a fresh instance cannot
            // pick up a stale MinItemHeight from whichever section ran last.
            LibraryGrid.Layout = CardLayout();
        }

        private static UniformGridLayout AlbumCardLayout()
        {
            // 136 is 0.8 x the 170 this used to be, scaled with the landscape grid's
            // 253 -> 202 so the two keep their ratio. The cell height is derived: the
            // square tile plus the caption band.
            //
            // As in CardLayout, this is the CONTENT's width: CellWidthFor adds the
            // frame's gutter, so the cell is 148 and the sleeve stays 136. Both
            // spacings come from CardMetrics so the two grids cannot drift apart.
            const double width = 150;

            return new UniformGridLayout
            {
                MinItemWidth = CardMetrics.CellWidthFor(width),
                MinItemHeight = CardMetrics.CellHeightFor(width, isAlbum: true),
                MinColumnSpacing = CardMetrics.GridColumnSpacing,
                MinRowSpacing = CardMetrics.GridRowSpacing,
            };
        }
    }
}
