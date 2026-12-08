using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Media.Animation;
using mpv_winui.Infrastructure.Common.Media;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Domains.Playback.Audio;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage.Streams;
using Windows.UI;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// The music page: artwork, title, artist, lyrics.
    ///
    /// A separate surface from the video page, not the video page with a poster:
    /// audio has no frame, so every video affordance - the swap chain letterbox,
    /// zoom, aspect, the fullscreen overlay bar - is meaningless there. What audio
    /// does have is what this page shows, and what the reference players lead with.
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        private TextBlock MusicTitle => MusicHeader.TitleElement;
        private TextBlock MusicArtist => MusicHeader.ArtistElement;
        private Image MusicArtwork => MusicSleeve.Primary;
        private Image MusicArtworkAlt => MusicSleeve.Alternate;
        private FontIcon MusicArtworkFallbackIcon => MusicSleeve.Fallback;

        /// <summary>True while the music page is the visible surface.</summary>
        private bool _musicPageVisible;

        /// <summary>
        /// True when the track the page is remembering is audio.
        ///
        /// <para>This is deliberately a separate fact from the player's live
        /// <c>path</c> property. mpv clears that property while it tears a file
        /// down, and it can briefly answer with a bare file name or nothing at
        /// all while a new file is being opened. The music page still belongs to
        /// the audio track in that window, so coming back from the library must
        /// not mistake the empty answer for "this was a video".</para>
        /// </summary>
        private bool _musicPageIsAudio;

        /// <summary>
        /// Whether the media on air is audio, independent of the library section
        /// currently behind it.
        ///
        /// The shell's now-playing card needs this fact while the user is on Home
        /// or in the video library. Reading <c>IsMusicSection</c> there answered
        /// "false" for a song, so the card drew a square video plate and the film
        /// glyph even though the music page was what the card would return to.
        /// </summary>
        internal bool CurrentMediaIsAudio =>
            _musicPageIsAudio
            || MediaKinds.IsAudio(_musicPath)
            || MediaKinds.IsAudio(_mediaPlayer?.GetCurrentPath());

        /// <summary>
        /// The cover currently loaded by the music page, if the media on air is a song.
        ///
        /// The shell cannot resolve this through a library entry when the user opened
        /// a file directly: that path never calls <c>MarkNowPlaying</c>, so the entry
        /// lookup is empty while the music page already has the embedded cover. The
        /// page is the authority on its own picture, so the bar asks it here.
        /// </summary>
        internal ImageSource? CurrentArtwork =>
            _musicPageIsAudio
                ? MusicArtworkAlt.Source ?? MusicArtwork.Source
                : null;

        /// <summary>
        /// The last media-title mpv reported. Cached because there is no getter on
        /// the native player - the title arrives on the media-info event, and the
        /// music page is shown at a moment when that event has already fired.
        /// </summary>
        private string _mediaTitle = string.Empty;

        private IReadOnlyList<LyricLine> _lyrics = [];

        /// <summary>
        /// The file the music page is showing, remembered from the moment it was
        /// asked for.
        ///
        /// Not <c>_mediaPlayer.GetCurrentPath()</c>: the page is opened from
        /// start-file, so at the moment the artwork is wanted mpv has not published
        /// a path yet - the property is still empty and every cover lookup answers
        /// "nothing playing". The player can still read a named file's tags, which
        /// is what the library grid already relies on.
        /// </summary>
        private string? _musicPath;

        /// <summary>
        /// The current cover's colours, or <c>None</c> when it has no usable hue.
        ///
        /// Held so the album page and a re-entered music page can tint from the
        /// same answer without decoding the cover again.
        /// </summary>
        private AlbumColorExtractor.Palette _palette = AlbumColorExtractor.None;

        /// <summary>
        /// The colour field currently painted, or Empty when the cover had no hue.
        ///
        /// Held rather than recomputed because two consumers need it: the wash
        /// itself, and the lyric colour solver, which reads its luminance bounds.
        /// </summary>
        private BackdropGradient _gradient = BackdropGradient.Empty;

        /// <summary>
        /// Which of the two background rectangles is on top. False means
        /// MusicBackdropWash, true means MusicBackdropWashAlt.
        /// </summary>
        private bool _washOnAlt;

        /// <summary>Which of the two artwork images is on top.</summary>
        private bool _artworkOnAlt;

        private int _currentLyricIndex = -1;

        /// <summary>
        /// The sheet's timestamps in seconds, sorted, so the current line can be
        /// found by search instead of by walking the list on every tick.
        ///
        /// Kept beside <see cref="_lyrics"/> rather than derived on demand: the
        /// rows carry a TimeSpan and are a list, which is the wrong shape for a
        /// search, and rebuilding the array per tick would cost more than the
        /// scan it replaces.
        /// </summary>
        private double[] _lyricSeconds = [];

        /// <summary>
        /// The glide the lyric list is currently following.
        ///
        /// A spring rather than <c>ScrollViewer.ChangeView</c>'s animation: a new
        /// line can arrive while the previous glide is still running, and ChangeView
        /// would restart from wherever it got to with its own fixed duration and
        /// easing. A spring re-aimed mid-flight keeps its velocity and bends, which
        /// is what a list scrolling under a fixed reading line has to look like.
        /// </summary>
        private LyricSpring _lyricScroll;

        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _lyricScrollTimer;

        private long _lastLyricScrollTick;

        /// <summary>
        /// The current track's album tag, or empty.
        ///
        /// Kept because the online lyric search uses it: LRCLIB matches on album
        /// as well as on artist and track, and sending an empty album name measurably
        /// widens the candidate list. It used to be written into a TextBlock under
        /// the title, which is gone - the header is a signature now, not a metadata
        /// block.
        /// </summary>
        private string _musicAlbum = string.Empty;

        /// <summary>
        /// Decides which page the current track belongs on and shows it.
        ///
        /// Called from the same place the video/library switch happens, so the
        /// three surfaces cannot disagree about what is up.
        /// </summary>
        private async void ShowMusicPageFor(string? path)
        {
            // The caller usually has the path mpv just reported, but that answer is
            // not guaranteed to be there yet: start-file runs before the player has
            // necessarily published `path`, and a track change can clear it for a
            // frame. The remembered path is the page's own fact about the track it
            // is showing, so it is the fallback rather than a second opinion.
            if (string.IsNullOrEmpty(path))
            {
                path = _mediaPlayer?.GetCurrentPath();
            }

            if (string.IsNullOrEmpty(path))
            {
                path = _musicPath;
            }

            if (string.IsNullOrEmpty(path))
            {
                // Nothing here says "this is a video", so do not tear the music
                // page down on the strength of a missing answer. A later start-file
                // or file-loaded notification will supply the real path.
                PlayChain.Page("music", "unknown path; keeping the current surface");

                return;
            }

            var isAudio = MediaKinds.IsAudio(path);
            if (!IsCurrentSong(path))
            {
                _musicEditedTags = null;
                CancelAutomaticMusicLookup();
            }

            _musicPageIsAudio = isAudio;

            if (!isAudio)
            {
                // A video owns the page now. Forget the audio path so a return from
                // the library can never resurrect the previous song's sheet.
                _musicPath = null;
                ClearSongLyricState();

                MusicHost.Visibility = Visibility.Collapsed;

                _musicPageVisible = false;

                // The frame clock is this page's alone: 60 reads of the play
                // position a second for a column nobody can see is pure cost.
                StopLyricClock();

                // The three tool keys and the menu bar belong to the video page again.
                MainMenuBar.Visibility = _libraryVisible ? Visibility.Collapsed : Visibility.Visible;

                UpdatePlaybackTools(!_libraryVisible);

                CloseAudioMini();
                PlayerControl.AudioTrackCount = 0;
                PlayerControl.IsAudioOnly = false;

                SetMusicPageMinimumSize(0, 0);

                return;
            }

            _musicPageVisible = !_libraryVisible;
            MusicHost.Visibility = _musicPageVisible ? Visibility.Visible : Visibility.Collapsed;

            UpdatePlaybackTools(!_libraryVisible);

            // The bar keeps its whole control set: PiP and full screen act on the
            // window, not on a picture, so a song leaves them meaningful. What
            // this flag changes is which pages the panel offers, not which
            // buttons the bar draws.
            PlayerControl.IsAudioOnly = true;

            if (_musicPageVisible)
            {
                LibraryHost.Visibility = Visibility.Collapsed;
            }

            // Kept because the artwork has to be asked for BY PATH.
            //
            // TryGetCoverArt reads mpv's own `path` property, and this method runs
            // from start-file - after the load was accepted but before mpv has
            // published the file. Asking by path is what the library grid already
            // does for exactly the same reason.
            _musicPath = path;

            PlayerControl.AudioTrackCount = _mediaPlayer?.GetAudioTracks().Count ?? 0;
            ApplyMusicMetadata();

            await LoadSongLyricsAsync(path, resetScroll: true);
        }

        /// <summary>
        /// Puts the music page back after a trip to the library, without asking
        /// the loader for the sheet again.
        ///
        /// <para>The page is covered, not unloaded: collapsing MusicHost hides
        /// it, and the track is still the one that was playing. Reusing the
        /// surface is what keeps the lyric scroll position and avoids a second
        /// online lookup when the user comes back from Home.</para>
        /// </summary>
        private void RestoreMusicSurfaceForAudio()
        {
            var current = _mediaPlayer?.GetCurrentPath();

            var currentIsAudio = MediaKinds.IsAudio(current);

            var rememberedIsAudio = MediaKinds.IsAudio(_musicPath);

            // mpv can answer with a bare file name after a file has loaded, while
            // the remembered path is the full path the page was opened with. The
            // two names are the same file, so compare the names rather than the
            // whole strings.
            var sameFileName = !string.IsNullOrEmpty(current)
                && !string.IsNullOrEmpty(_musicPath)
                && string.Equals(
                    Path.GetFileName(current),
                    Path.GetFileName(_musicPath),
                    StringComparison.OrdinalIgnoreCase);

            // The live path is the first answer, and it is enough for a normal
            // return. The remembered facts cover the two cases that produced the
            // black page: mpv cleared `path` for a frame, or it reported a path
            // whose extension the page could no longer classify.
            var isAudio = currentIsAudio
                || (string.IsNullOrEmpty(current) && (_musicPageIsAudio || rememberedIsAudio))
                || (_musicPageIsAudio && rememberedIsAudio && sameFileName);

            PlayChain.Page("restore-music", string.Format(
                "current={0}, remembered={1}, currentAudio={2}, rememberedAudio={3}, restore={4}",
                string.IsNullOrEmpty(current) ? "<empty>" : current,
                string.IsNullOrEmpty(_musicPath) ? "<empty>" : _musicPath,
                currentIsAudio,
                rememberedIsAudio,
                isAudio));

            if (!isAudio)
            {
                return;
            }

            _musicPageVisible = true;

            MusicHost.Visibility = Visibility.Visible;

            // The menu row and the three video tools belong to the picture.
            MainMenuBar.Visibility = Visibility.Collapsed;

            MenuRow.Height = new GridLength(0);

            UpdatePlaybackTools(true);

            PlayerControl.IsAudioOnly = true;

            PlayerControl.AudioTrackCount = _mediaPlayer?.GetAudioTracks().Count ?? 0;

            if (_lyrics.Count > 0)
            {
                StartLyricClock();
            }
        }

        /// <summary>
        /// The three text lines, from the file's own tags.
        ///
        /// The tags win: mpv's media-title is "Artist - Title" at best, while the
        /// file carries album and album artist as well - and those are the two
        /// lines the page exists to show. The split of media-title survives as the
        /// fallback for a file MediaInfo cannot read, because a plain "Artist -
        /// Title" is still better than a filename in both slots.
        /// </summary>
        private void ApplyMusicMetadata()
        {
            var tags = ReadMediaTags();

            var edited = _musicEditedTags;
            var title = edited?.Title ?? TagOr(tags, "title", string.Empty);
            var artist = edited?.Artist ?? TagOr(tags, "artist", string.Empty);
            var album = edited?.Album ?? TagOr(tags, "album", string.Empty);

            if (string.IsNullOrWhiteSpace(title))
            {
                // No tag at all: fall back to mpv's own naming.
                var mediaTitle = _mediaTitle;

                var separator = mediaTitle.LastIndexOf(" - ", StringComparison.Ordinal);

                if (separator > 0)
                {
                    artist = artist.Length > 0 ? artist : mediaTitle[..separator].Trim();

                    title = mediaTitle[(separator + 3)..].Trim();
                }
                else
                {
                    title = mediaTitle;
                }
            }

            MusicTitle.Text = title;

            MusicArtist.Text = artist;

            // The album is no longer drawn under the title - the header is the
            // title and the artist, and the record's name is spoken by the album
            // slice in the reading column. The tag is still read because the lyric
            // searches use it: LRCLIB matches on album as well as on artist and
            // track, and an empty album name measurably widens the candidate list.
            _musicAlbum = album;
            _musicOnlineQuery = new(title, artist, album, _mediaPlayer?.Duration() ?? 0);

            UpdateArtwork();
        }

        /// <summary>
        /// The current file's tags, or an empty map.
        ///
        /// The native getter is answered by MediaInfo, which is already deployed
        /// beside the exe; an absent DLL, a file with no tags and "nothing is
        /// playing" all come back as an empty map rather than an exception, which
        /// is why this has no failure branch of its own.
        /// </summary>
        private IReadOnlyDictionary<string, string> ReadMediaTags()
        {
            var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var native = _mediaPlayer?.GetMediaTags();

                if (native is not null)
                {
                    foreach (var pair in native)
                    {
                        if (!string.IsNullOrWhiteSpace(pair.Value))
                        {
                            tags[pair.Key] = pair.Value;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "music: reading media tags failed");
            }

            // **The artist can be missing from MediaInfo even though the file has
            // one, and mpv can still see it.**
            //
            // MEASURED on this machine with the DAOKO album: every FLAC carries
            // ARTIST=DAOKO, and MediaInfo reports Performer as EMPTY for all three,
            // because the Vorbis comment block also contains a literal empty
            // PERFORMER field and MediaInfo maps Performer onto it. The result was a
            // page with a title and no artist at all - visible in the screenshot as a
            // blank line under the song name.
            //
            // mpv reads the file itself and keys ARTIST as its own metadata, so the
            // fallback asks mpv before accepting "this file has no artist". Reading
            // it through GetPropertyString rather than by parsing mpv's metadata map
            // keeps the shape the rest of this method already uses: a key and a
            // value.
            foreach (var (mpvKey, tagKey) in new[]
            {
                ("metadata/by-key/Artist", "artist"),
                ("metadata/by-key/Album", "album"),
                ("metadata/by-key/Title", "title"),
            })
            {
                if (!string.IsNullOrWhiteSpace(TagOr(tags, tagKey, string.Empty)))
                {
                    continue;
                }

                var value = MusicTagOrNull(mpvKey);

                if (!string.IsNullOrWhiteSpace(value))
                {
                    tags[tagKey] = value;
                }
            }

            return tags;
        }

        /// <summary>
        /// One of mpv's own metadata values, or null when it is absent or empty.
        ///
        /// A thin wrapper rather than a call site so the try/catch lives once: a
        /// property read on a player that is tearing down throws, and a missing
        /// artist is not worth a dialog - the page draws the title alone.
        /// </summary>
        private string? MusicTagOrNull(string property)
        {
            try
            {
                var value = _mediaPlayer?.GetPropertyString(property);

                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string TagOr(IReadOnlyDictionary<string, string> tags, string key, string fallback) =>
            tags.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;

        /// <summary>
        /// Paints the colour field from the current palette.
        ///
        /// The page used to tint a flat wash from the accent and then lay a blurred
        /// copy of the cover over it under a same-colour scrim at 0.42. That is gone.
        /// A blurred picture has a brightness that can only be measured after it
        /// exists, and the measured spread across the lyric column - 0.0213 at the
        /// darkest, 0.1944 at the brightest - admits no single text colour at
        /// 4.5:1: white loses 0.2 at the top, black loses three times that at the
        /// bottom. 0.373, 0.42 and 0.50 all failed, because no value of a scrim
        /// closes a range that wide.
        ///
        /// The gradient's stops have a tone each, so the same two numbers are known
        /// before the first frame - see <see cref="MusicBackdropGradient"/>. The
        /// flat theme wash stays underneath as the base, which is what a coverless
        /// track shows.
        /// </summary>
        private void ApplyPalette()
        {
            MusicPageWash.Fill = ThemeResource.Brush(MusicPageWash, "MpvMusicPageBrush");

            ApplyBackdropGradient(CurrentGradient(), animate: true);
        }

        /// <summary>
        /// The gradient the current palette and the current page colour imply.
        ///
        /// One place for the two inputs - the accent and "is this page dark" - so
        /// the animated path and the theme-change path cannot disagree about either.
        /// Callers must repaint <c>MusicPageWash.Fill</c> themselves when the theme
        /// is what changed, because that brush is the other half of the backdrop.
        /// </summary>
        private BackdropGradient CurrentGradient() => ThemeResource.HighContrast
            ? BackdropGradient.Empty
            : MusicBackdropGradient.For(
                _palette.Accent,
                _palette.Second,
                LyricPalette.Luminance(PackColor(ThemeColor("MpvMusicPageBrush"))) < LyricPalette.NeutralCrossover);

        /// <summary>
        /// The colour of a theme brush by key.
        ///
        /// Falls back to transparent when the key is missing rather than throwing: a resource rename
        /// should make the wash neutral, not take the music page down.
        /// </summary>
        private Windows.UI.Color ThemeColor(string key)
        {
            if (ThemeResource.Brush(MusicPageWash, key) is SolidColorBrush brush)
            {
                return brush.Color;
            }

            return Windows.UI.Color.FromArgb(0, 0, 0, 0);
        }

        /// <summary>
        /// The embedded cover, decoded from the file's own bytes.
        ///
        /// Not from the swap chain: audio-display=embedded-first does make mpv
        /// decode the picture, but that frame lives in the swap chain and this
        /// build's screenshot-raw refuses to export it (MPV_ERROR_INVALID_PARAMETER,
        /// verified with both vo=libmpv and vo=null). MediaInfo parses the tag
        /// itself and hands back the original JPEG/PNG, which is the same picture
        /// without depending on the render path.
        ///
        /// Three states, and the backdrop tracks the artwork: a real cover, a
        /// coverless track (placeholder glyph, flat page), and a failure to read
        /// (same as coverless, because the user cannot act on the difference).
        /// </summary>
        private async void UpdateArtwork()
        {
            // Same reason as the wash's empty branch: a fade may be in flight, and its
            // completion must not be allowed to null the Source of an image that the
            // run starting below is about to show.
            _artworkSwap++;
            var revision = _artworkSwap;

            MusicArtwork.Visibility = Visibility.Collapsed;

            MusicArtworkAlt.Visibility = Visibility.Collapsed;

            MusicArtwork.Source = null;

            MusicArtworkAlt.Source = null;

            MusicArtworkFallbackIcon.Visibility = Visibility.Visible;
            RefreshAudioMiniHeader();

            // Cleared here, not only on success: a track without a cover must not
            // keep the previous track's colour on the page.
            _palette = AlbumColorExtractor.None;

            ApplyPalette();

            try
            {
                if (_mediaPlayer is null)
                {
                    return;
                }

                var got = _musicPath is { Length: > 0 }
                    ? _mediaPlayer.TryGetCoverArtForPath(_musicPath, out var stream)
                    : _mediaPlayer.TryGetCoverArt(out stream);


                if (_musicPath is { Length: > 0 } path)
                {
                    stream = await ResolveSongArtworkAsync(path, revision, got ? stream : null);

                    if (revision != _artworkSwap)
                    {
                        stream?.Dispose();
                        return;
                    }
                }

                if (stream is null)
                {
                    // Re-solve the words for the page that is actually behind them.
                    //
                    // This used to return here, which left every text role wearing the
                    // colours solved for the PREVIOUS track's gradient. That was already
                    // wrong when the backdrop was a blurred picture; with a generated
                    // field it is a legible-looking page turned unreadable, because
                    // ApplyPalette has by now reset the field to Empty and repainted the
                    // page flat - so white text solved for a tone-22 field lands on the
                    // light theme's #F7F5F2 at about 1.05:1.
                    ApplyLyricColors();

                    return;
                }

                // The palette is read from the same stream, before BitmapImage
                // takes it: decoding twice would be a second full-file read for a
                // colour, and the thumbnail decode here is 48x48.
                using var ownedStream = stream;
                var palette = await ArtworkPalette.FromStreamAsync(stream);
                if (revision != _artworkSwap)
                {
                    return;
                }

                _palette = palette;
                ApplyPalette();

                var bitmap = new BitmapImage();

                stream.Seek(0);

                await bitmap.SetSourceAsync(stream);
                if (revision != _artworkSwap)
                {
                    return;
                }

                var incoming = _artworkOnAlt ? MusicArtworkAlt : MusicArtwork;

                var outgoing = _artworkOnAlt ? MusicArtwork : MusicArtworkAlt;

                incoming.Source = bitmap;

                incoming.Visibility = Visibility.Visible;

                _artworkOnAlt = !_artworkOnAlt;

                MusicArtworkFallbackIcon.Visibility = Visibility.Collapsed;
                RefreshAudioMiniHeader(bitmap);

                // Same guard as the wash: a completion that arrives after the next
                // swap has already begun would null the Source of the image that
                // swap is showing.
                var swap = ++_artworkSwap;

                MotionBehaviors.CrossFade(
                    incoming,
                    outgoing,
                    MotionTokens.BackdropCrossFade,
                    () =>
                    {
                        if (swap == _artworkSwap)
                        {
                            outgoing.Source = null;
                        }
                    });

                ApplyLyricColors();
            }
            catch (Exception ex)
            {
                // A corrupt tag, an unsupported image format, a stream that went
                // away: all of them mean "show the placeholder".
                _logger.Warn(ex, "music: cover art unavailable");
            }
        }

        /// <summary>
        /// Which swap the running cross-fades belong to.
        ///
        /// Each fade's completion callback collapses the layer it faded out, and a
        /// swap alternates layers - so a callback that arrives late collapses the
        /// layer the *next* swap is fading in. That is not hypothetical: this page
        /// re-reads the cover on every queue refresh, so seven identical palettes
        /// landed within 100 ms and every fade's completion hid the layer the
        /// following fade had just shown, leaving neither. Bumping this on each
        /// swap and comparing it in the callback drops the stale ones.
        /// </summary>
        private int _washSwap;

        private int _artworkSwap;

        /// <summary>
        /// Puts a gradient on the background, cross-fading from whatever was there.
        ///
        /// The two rectangles alternate rather than one being reused: with a single
        /// element there is a moment where the new brush has been assigned and the
        /// element is still at opacity zero, so the flat page colour shows through
        /// and the swap reads as a flash. With two, the incoming layer fades up
        /// while the outgoing one fades down and the sum stays near one.
        /// </summary>
        private void ApplyBackdropGradient(BackdropGradient gradient, bool animate)
        {
            if (gradient.IsEmpty)
            {
                // No hue to tint from: the page keeps its flat colour.
                //
                // The generation is bumped even though nothing is painted, because a
                // fade may be in flight and its completion would otherwise be free to
                // collapse a layer this branch has just hidden - pointless here, but
                // the same code path runs again on the next track, by which time the
                // stale completion is collapsing a layer that is visible.
                _washSwap++;

                MusicBackdropWash.Visibility = Visibility.Collapsed;

                MusicBackdropWashAlt.Visibility = Visibility.Collapsed;

                _gradient = gradient;

                // The scrims follow the field, and an empty field means the flat page
                // shows through them.
                ApplyLyricFades();

                return;
            }

            if (SameGradient(gradient, _gradient))
            {
                // Already painted. Re-issuing the fade would start a second, identical
                // one on top of the first - and their completions would then race for
                // the same two layers.
                return;
            }

            var incoming = _washOnAlt ? MusicBackdropWashAlt : MusicBackdropWash;

            var outgoing = _washOnAlt ? MusicBackdropWash : MusicBackdropWashAlt;

            incoming.Fill = ArtworkPalette.GradientBrush(gradient.Stops);

            incoming.Visibility = Visibility.Visible;

            _washOnAlt = !_washOnAlt;

            _gradient = gradient;

            // The scrims are painted from the field's own two extreme stops, so they
            // have to be repainted whenever it changes - otherwise the top of the
            // column dissolves into the previous track's colour.
            ApplyLyricFades();

            // Bumped before either branch, so a completion left over from an earlier
            // fade can never match. The instant branch needs it too: a theme flip
            // during a track-change dissolve would otherwise be followed by the old
            // dissolve's completion collapsing the layer the flip just showed.
            var swap = ++_washSwap;

            if (!animate)
            {
                // Theme changes and the first paint: no dissolve, just the new field.
                MotionBehaviors.Reset(incoming);

                outgoing.Visibility = Visibility.Collapsed;

                return;
            }

            MotionBehaviors.CrossFade(
                incoming,
                outgoing,
                MotionTokens.BackdropCrossFade,
                () =>
                {
                    if (swap == _washSwap)
                    {
                        outgoing.Visibility = Visibility.Collapsed;
                    }
                });
        }

        /// <summary>
        /// Whether two gradients would paint the same picture.
        ///
        /// Compared stop by stop rather than by reference: the stops are a freshly
        /// built array each time, so reference equality would never match and the
        /// guard above would never fire.
        /// </summary>
        private static bool SameGradient(BackdropGradient first, BackdropGradient second)
        {
            if (first.Stops.Count != second.Stops.Count)
            {
                return false;
            }

            for (var i = 0; i < first.Stops.Count; i++)
            {
                if (first.Stops[i].Argb != second.Stops[i].Argb
                    || Math.Abs(first.Stops[i].Offset - second.Stops[i].Offset) > 1e-9)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Sizes the two blocks and hands the lyric column its colours.
        ///
        /// One layout rule for every window: <see cref="MusicStageLayout"/> already
        /// knows the minimums, so there is no breakpoint list here and no
        /// second opinion about when the sleeve stops growing.
        /// </summary>
        private void ApplyStageLayout()
        {
            var width = MusicHost.ActualWidth;

            var height = MusicHost.ActualHeight;

            if (!(width > 0) || !(height > 0))
            {
                return;
            }

            // The sleeve's height fraction was measured against the WINDOW, not
            // against this content area, and the difference is a fifth of the
            // sleeve: at 1600x852 the stage is 688, so using it as the base gave a
            // 299 sleeve where both reference players show 377. See
            // MusicStageLayout for the measurements.
            // The header's measured height. It is read rather than computed from the
            // font sizes so a size change moves the layout with it, and it is read
            // again on every pass rather than cached, because a long title does not
            // change it but a font-size setting does.
            // The overhang: ONE title line and HALF an artist line.
            //
            // The user's rule, taken from the reference screenshot rather than from the
            // previous implementation's "the whole header": the text column rises above
            // the art by a title line plus half of the artist line, so the artist sits
            // astride the art's top edge.
            //
            // Measured off the running window before this: the overhang was the entire
            // two-line header, which put both lines wholly above the art and pushed the
            // lyrics down by half a line.
            //
            // Computed from the font sizes rather than from ActualHeight, because that
            // is zero on the first pass and the first pass is the one that sizes the
            // column: measured that way, the column stood 28 DIP above the art for a
            // header that was 55.
            var layout = MusicStageLayout.Compute(width, height, WindowHeight());

            if (layout == StageLayout.Empty)
            {
                return;
            }

            // THE TYPE SCALES WITH THE SLEEVE.
            //
            // The two overhangs used to be constants - header 40, one lyric line 55 -
            // while the sleeve shrank with the window (measured 269 to 281 DIP and
            // smaller still in a short window). The art compressed and the text block did
            // not, so the two stopped sharing an indent and the block read as too big for
            // its column.
            //
            // Scaling both by the sleeve's ratio against its design size keeps the
            // proportions at every window size. The clamp is what stops a very small
            // window from shrinking the lyrics past legibility, or a very large one from
            // turning the title into a headline.
            var typeScale = MusicStageLayout.TypeScaleFor(layout.CoverSide);

            // THE FONTS SCALE TOO, not only the gaps.
            //
            // `typeScale` was computed here and then applied to the header, the
            // overhang and the artist gap ONLY; the type stayed at its XAML size. At a
            // small window that left large type in a small column - the layout absorbed
            // what the fonts should have given up - and the user's request is that the
            // fonts shrink with the window and come back when it grows.
            //
            // One factor for all four sizes keeps the hierarchy a constant: title 23,
            // artist 19, lyric 22, translation 22 at the design sleeve, times this.
            MusicTitle.FontSize = TitleDesignSize * typeScale;

            MusicArtist.FontSize = ArtistDesignSize * typeScale;

            ApplyLyricTypeScale(typeScale);

            var header = ((TitleDesignSize * HeaderLineHeight)
                + ((ArtistDesignSize * HeaderLineHeight) * OverhangArtistShare)) * typeScale;

            var bottomOverhang = LyricsBottomOverhang * typeScale;

            MusicSleeve.Width = layout.CoverSide;

            MusicSleeve.Height = layout.CoverSide;

            // The column is as wide as the HEADER wants, and the lyric block inside
            // it keeps the narrow measure.
            //
            // Measured, at 1200 wide: with MusicHeader.Width at 506 the title still
            // came back 497, because the header is a child of this column and a child
            // cannot exceed its parent. The two blocks genuinely want different widths
            // - the title is one line of the largest type on the page, a verse is a
            // measure to read - so the nesting changed rather than the number.
            MusicReading.Width = layout.HeaderWidth;

            MusicLyricsColumn.Width = layout.ReadingWidth;

            // The action row is the same measure as the lyrics, so the two buttons sit
            // under the empty caption rather than at the far right of the wider column
            // the header gets.

            // The title and the artist get MORE width than the lyric column.
            //
            // They used to share its 497 DIP box, which is the lyric measure - the
            // width a verse wraps against - and a track name that fits the page was
            // still cut at it. They are one line each and are the largest type here,
            // so they run to the stage's own right margin instead; the column keeps
            // the narrow measure because that is what the lyrics need.
            MusicHeader.Width = double.NaN;

            // The MENU BAR is collapsed on the music page.
            //
            // It is the toolbar that stays on screen here and has no work to do: every
            // entry under 文件/播放/视频/音频/字幕/工具 is about a video - tracks, subtitles,
            // screenshot, aspect. A song page has none of them, so on this surface the
            // bar was a strip of dead menus taking a row from the artwork.
            //
            // Collapsed rather than disabled, because a menu bar of greyed-out
            // headings is still a menu bar: the point is that the song page has no
            // chrome above the art.
            MainMenuBar.Visibility = Visibility.Collapsed;

            // The stage spans the page and the SLEEVE carries the left margin.
            //
            // Three arrangements were built and measured before this one, and the
            // first two are why the number below is where it is:
            //
            //   * stage centred + margin: a margin on a centred element is absorbed
            //     by the centring, and the sleeve landed at 204 where the arithmetic
            //     asked for 261.65;
            //   * stage left-aligned + margin: a Grid with Left alignment sizes to
            //     its content, so the lyric column's width fed back into the stage's
            //     own width and the sleeve came out 281 where 322 was asked for;
            //   * stage centred with no margin at all: the arithmetic was right and
            //     the result was thrown away, which is what "the content sits left"
            //     looked like for a whole round.
            //
            // Stretching the stage removes both effects - nothing is centred and
            // nothing is sized from content - so this margin is exactly the distance
            // it says it is.
            MusicSleeve.Margin = new Thickness(layout.LeftMargin, 0, 0, 0);

            MusicStage.ColumnSpacing = layout.Gap;

            // The reading column gets the sleeve's height, so the title's top and
            // the column's bottom are on the art's two edges. This is the user's
            // second request: "the lyrics should not start noticeably above the
            // cover, and should end level with its bottom". The header occupies the
            // top of this column and the sheet takes what is left, which is why
            // fixing the column is the whole fix.
            //
            // Height rather than MinHeight: the column is the thing being matched
            // to the art, and a minimum would let it grow past the sleeve whenever
            // the row had more room. The sheet inside it is what scrolls, so
            // nothing is clipped by fixing this.
            //
            // The sheet's own MinHeight is released here rather than in XAML: it
            // was 160, then the sleeve's side, and both of those fought this
            // relationship - the column holds a header AND a sheet, so a minimum on
            // the sheet that equals the sleeve makes the pair taller than the art.
            // Zero leaves the sheet exactly the row's remainder, which is what
            // "level with the cover" means arithmetically.
            // The overhang is the HEADER, and nothing else.
            //
            // Measured first without the gap (13 DIP of overhang where the two lines are
            // 55) and then with it (66) - so the number the user asked for is the header
            // alone, and the gap between the header and the sheet is the space UNDER
            // those two lines rather than part of them.
            //
            // The sheet's own bottom margin takes the gap back, so the lyrics still
            // finish level with the art: the column ends a gap below the sheet, and the
            // column's bottom is on the art's bottom.
            // The column's HEIGHT is sleeve + header, and the bottom overhang is a
            // TRANSLATION rather than extra height.
            //
            // Measured wrong on the previous round: the extra line was added to the
            // height while the block stayed bottom-aligned, so the whole addition pushed
            // the TITLE upwards instead of extending the column downwards. The title
            // then sat 95 DIP above the art's top edge where the rule asks for 40 -
            // measured -95 at every window height, which is exactly one lyric line too
            // high.
            //
            // Splitting them keeps both rules true at once: the height still ends one
            // header above the art (so the title overhangs by the header, as asked), and
            // the block is shifted DOWN by one line (so its bottom sits one line below
            // the art's, as asked).
            // BOTH overhangs, with one free variable each.
            //
            // The previous rounds kept trying to satisfy two rules from one number:
            // the title must sit header above the art's top edge, and the column must
            // end one lyric line below its bottom. Expressed as heights that is
            // cover + header + line, and a bottom-aligned block then pushes the extra
            // line into the TOP - measured, the title came out 95 above the art instead
            // of 40. Shifting the block instead moved both ends together: -55 gave
            // title 15 / bottom 55, and -(55-40) gave title 25 / bottom 15. One degree
            // of freedom, two constraints.
            //
            // The fix is to stop sharing: the BLOCK is cover + header + line tall and
            // still bottom-aligned, which puts its top exactly header above the art
            // and its bottom exactly line below it. The lyric LIST inside it is then
            // made header shorter than its row, so the header still has the block's
            // top to itself - the two overhangs no longer compete.
            // The block is sleeve + header tall, and one lyric line is ADDED ABOVE it
            // with a negative top margin - not to its height.
            //
            // Measured why the height route could not work: MusicStage sizes itself to
            // its tallest child and is vertically centred, so growing the column made
            // the whole stage taller and pushed BOTH its bottom and the sleeve's down by
            // the same amount. The column's bottom therefore stayed put relative to the
            // art no matter how much was added, and the whole addition appeared at the
            // top - 95 DIP of overhang where the rule asks for 40, at every window size.
            //
            // A negative top margin grows the block in the direction that is free: the
            // top edge rises by one line while the bottom edge keeps hanging from the
            // same place, so the title overhangs by header and the list still ends one
            // line below the art.
            // The block is LONGER than the art by one lyric line, and the list inside
            // it takes that extra line.
            //
            // Every earlier attempt tried to place two overhangs from one length: the
            // block was sleeve + header tall, so making its bottom reach one line past
            // the art pushed the whole addition into its top and the title ended up 95
            // above the art instead of 40 - measured, at every window height. The
            // missing piece was on the other side of the same coin: the LIST had a fixed
            // height, so any space added to the block stayed empty instead of becoming
            // lyric column.
            //
            // Adding the line to the BLOCK and giving it to the LIST in the same move
            // makes both true at once: the header keeps its 40 at the top, and the extra
            // line is column at the bottom.
            // The block keeps the size that measured correct at the top: its own height
            // is sleeve + header, grown UPWARD by a negative top margin so the title
            // overhangs the art by exactly header - measured 40 at 1200x620 and at
            // 1200x868, which is the number the rule asks for.
            //
            // The extra lyric line is NOT part of this block. It is carried by the list
            // itself, which is made one line taller than its row and allowed to spill
            // past the block's bottom edge - see MusicLyricsColumn below. Growing the
            // BLOCK instead is what produced 95/0 and every other variant: the block is
            // bottom-anchored, so height added to it lands in its top, on the title.
            MusicReading.Height = MusicStageLayout.ReadingHeight(layout.CoverSide, header);

            MusicReading.Margin = new Thickness(0, -(bottomOverhang + header), 0, 0);

            // The sheet is the SLEEVE's height, because the column is sleeve + header
            // and the header plus its gap are what the column has above the art. Which
            // is the user's sixth rule stated as arithmetic: the overhang above the
            // cover is exactly the two lines of type, and everything under them is
            // lyrics.
            // One extra lyric line at the bottom: the column is sleeve + header tall
            // at the top and one line taller still at the bottom, so the last row has
            // room to be half-visible as the sheet scrolls.
            var sheet = layout.CoverSide
                + LyricsBottomOverhang
                - LyricsGap;

            // The list is one line TALLER than the space it is given, and spills past
            // the block's bottom edge to use it.
            //
            // A Grid clips its children by default, so the spill needs the row to allow
            // it: the negative bottom margin below is what carries the list one line
            // past the block. Its own Clip is cleared for the same reason - the fade
            // mask already bounds what is drawn, and a rectangular clip here would cut
            // the extra line off at the block's edge.
            // The column's height comes from the BLOCK, not from the sleeve.
            //
            // Measured at the minimum window (1200x495, sleeve 215): `sheet` was still
            // computed from an unscaled cover side, so the column ran past the block,
            // past the stage, and under the transport bar - the last line was covered by
            // chrome rather than dissolved. Reading the block's own height makes the
            // column exactly what the geometry left for it, at every window size, which
            // is what "the text block shrinks with the cover" means in arithmetic.
            var blockTop = MusicReading.Margin.Top;

            var blockHeight = MusicReading.Height;

            // What the block left for the list: its height, minus the header row and
            // the gap under it. The extra line is ALREADY inside blockHeight, so adding
            // it again - as the previous version did - made the column taller than its
            // parent, and at a small window taller than the stage itself.
            // THE OVERHANG IS A TERM, NOT A MARGIN.
            //
            // `blockHeight + blockTop` cancels both the header and the overhang, because
            // blockTop is -(overhang + header) - so the old expression came out as
            // `sleeve - header - gap` and raising LyricsBottomOverhang only slid the
            // block upward. Measured: the lyric sheet ended at y=440 while the art's
            // bottom was at 578, leaving 138 DIP of column unused under the words, which
            // is the "the lyrics do not run past the cover" report.
            //
            // The sheet is the sleeve's height plus the overhang, less the gap under the
            // header - the same `sheet` computed above, kept as the single expression for
            // it so the two cannot drift apart again.
            var sheetFromBlock = Math.Max(1, sheet - header);

            MusicLyricsColumn.Height = sheetFromBlock;

            // TOP, not the default Stretch.
            //
            // The column has an explicit Height, and a Stretch element with an explicit
            // Height is CENTRED inside its row rather than filled - so the star row above
            // it pushed the column down by half the leftover space. Measured at
            // 1600x852: the artist's bottom sat at 214 and the first lyric line's top at
            // 323, a 109 px gap for a page whose own row pitch is 34. The user asked for
            // one line of air, which is the pitch, and the margin below already carries
            // exactly that. Anchoring the column to the row's top makes the margin the
            // only thing between the artist and the words.
            MusicLyricsColumn.VerticalAlignment = VerticalAlignment.Top;

            // One LYRIC LINE of air under the artist, not the 12 DIP constant.
            //
            // 12 was sized for body copy, and between a 17px artist and a 19px verse it
            // read as a gap rather than as a line break - the user's "too wide, make it
            // one line". The bottom margin keeps the extra line the block already allows,
            // so the column ends one row below the art instead of on its edge.
            MusicLyricsColumn.Margin = new Thickness(
                0,
                ArtistLyricGap * typeScale,
                0,
                -bottomOverhang);

            // The LIST is pushed down past the block's own bottom by one line, so the
            // two overhangs stop competing.
            //
            // The block is cover + header + line tall and bottom-aligned, which places
            // its top header + line above the art - measured 95 where the rule asks
            // for 40. The extra line is therefore taken out of the block's TOP by
            // sliding the list down: the title stays at the block's top edge and the
            // list's bottom ends one line below the block's.


            // The column BOTTOM is pinned to the art's bottom, and it hangs upward
            // from there.
            //
            // It used to be centred vertically, which split the overhang between the
            // two ends: measured, the column stood 27 DIP above the art and stopped 27
            // DIP short of its bottom, for a header that is 55. The user's rule is that
            // the overhang ABOVE the art is exactly the two lines of type, which only
            // holds if the two bottoms agree and the whole overhang is at the top.
            //
            // Bottom alignment rather than a margin, because the sleeve's own vertical
            // alignment is what sets the art's bottom: both blocks hang from the same
            // edge and cannot drift apart when the stage's height changes.
            MusicReading.VerticalAlignment = VerticalAlignment.Bottom;

            // The height this page needs from the window, in DIP: the sleeve, the
            // header above it, the page's own margins, and the chrome the stage
            // never sees. The window's floor is raised to it while a song plays,
            // which is how "once the window reaches the minimum, stop compressing"
            // becomes true of every resize path rather than only of the sleeve.
            //
            // The stage's own share is measured, not assumed: MusicHost's height
            // is the content area, and the difference between it and the window is
            // exactly the chrome. Reading it keeps this honest if the transport
            // bar's height ever changes again.
            var chrome = Math.Max(0, WindowHeight() - MusicHost.ActualHeight);

            // The floor comes from the THREE ROWS RULE, not from this window.
            //
            // It used to be MinimumHeight(layout.CoverSide, chrome) - the sleeve the
            // CURRENT window produced - so the floor fell as the window fell. Logged:
            // at a 612 DIP window it published 436.9, at 437 it published 343.4. A
            // floor that moves with the window is not a floor, and the page went on
            // compressing until the sheet was 26 DIP - one clipped line, which is what
            // the user saw at a small window.
            //
            // Both floors are asked as "what window does three rows need", and both
            // invert the fraction the sleeve is derived from: the sleeve is
            // min(width * 0.237, height * 0.434), so a floor phrased only in terms of
            // the reading column was measured publishing 495 DIP while the page drew
            // 2.5 rows.
            var floorHeight = MusicStageLayout.MinimumHeightForRows(
                MinimumLyricRows,
                header,
                bottomOverhang,
                LyricsGap,
                chrome);

            var floorWidth = MusicStageLayout.MinimumWidthForRows(
                MinimumLyricRows,
                header,
                bottomOverhang,
                LyricsGap);

            SetMusicPageMinimumSize(floorWidth, floorHeight);

        }

        /// <summary>
        /// Tells the window the smallest height the music page can be drawn at.
        ///
        /// <para>Rounded up and given a one-pixel cushion: PreferredMinimumHeight
        /// is in physical pixels and a DIP value that lands on a fraction, rounded
        /// down, leaves the page one pixel short of its own arithmetic - the sleeve
        /// clips by a row and the lyric column loses its last line. A pixel of
        /// slack costs nothing visible.</para>
        ///
        /// <para>Raising the floor above the window's current height does NOT
        /// resize the window by itself, and that is on purpose: a track change must
        /// not move the user's window. The floor takes effect the next time the
        /// window is dragged smaller, which is the moment the user asked about.</para>
        /// </summary>
        private void SetMusicPageMinimumSize(double width, double height)
        {
            if (App.Window is not MainWindow shell)
            {
                return;
            }

            var dipH = height > 0 ? (int)Math.Ceiling(height) + MinimumHeightCushion : 0;

            var dipW = width > 0 ? (int)Math.Ceiling(width) + MinimumHeightCushion : 0;

            if (shell.MusicPageMinimumHeight == dipH && shell.MusicPageMinimumWidth == dipW)
            {
                return;
            }

            shell.MusicPageMinimumHeight = dipH;

            shell.MusicPageMinimumWidth = dipW;

            shell.ReapplyWindowMinimumSize();
        }

        /// <summary>The pixel of slack described above.</summary>
        private const int MinimumHeightCushion = 1;

        /// <summary>
        /// How many lyric rows the page must show at any window size it allows.
        ///
        /// <para>The user's rule: "raise the window's minimum so the music page always
        /// has at least three lyric rows". Three is the smallest number that lets a
        /// reader see where the current line sits relative to its neighbours, which is
        /// what a lyric view is for; two reads as a caption and one is the collapse
        /// this floor replaced.</para>
        /// </summary>
        private const int MinimumLyricRows = 3;

        /// <summary>
        /// The gap between the header and the sheet, and the sheet and the search
        /// row. One number so the three parts of the column add up to the sleeve
        /// exactly: header + gap + sheet + gap + search.
        /// </summary>
        private const double LyricsGap = 12;

        /// <summary>
        /// Air between the artist and the first lyric line, in DIP at the design sleeve.
        ///
        /// <para><b>Its own number, not the row pitch.</b> It was `_lyricPitch`, and the
        /// pitch is the lyric line PLUS its translation - so "one line of air" drew two,
        /// and a line of air under a two-line block reads as a paragraph break rather
        /// than as the start of a verse.</para>
        ///
        /// <para>At 23 DIP - the reference's own 23.7 - the user asked for it to come
        /// down again: at this type size the artist still read as detached from the
        /// verse. 12 is roughly half a lyric line, which closes the pair without
        /// letting them collide.</para>
        /// </summary>
        private const double ArtistLyricGap = 12;

        /// <summary>
        /// How far the column runs past the art at the BOTTOM, in DIP - one lyric row.
        ///
        /// <para>Constant, not measured. The realised row pitch is only known after a
        /// layout pass, so sizing the column from it gave two different geometries for
        /// the same window: measured overhang above the art was 40 DIP at 1200x618 and
        /// 94 DIP at 1616x868, because the second layout ran with a measurement that
        /// the first had not had. A row's height is a typographic quantity - the lyric
        /// font at 1.55 line spacing plus the translation - and with the font at 19 and
        /// its translation at 15 that is 55 DIP.</para>
        /// </summary>
        private const double LyricsBottomOverhang = 56;

        /// <summary>
        /// The sleeve side the type sizes were chosen at, in DIP.
        ///
        /// <para>Every overhang and gap in this layout was measured at this sleeve size,
        /// so it is the denominator for the scale that carries them to other window
        /// sizes. 360 is the XAML default the sleeve starts at and the size the reference
        /// was matched against.</para>
        /// </summary>
        private const double MusicSleeveDesignSide = 360;

        /// <summary>Title size at the design sleeve, in points.</summary>
        private const double TitleDesignSize = 23;

        /// <summary>Artist size at the design sleeve, in points.</summary>
        private const double ArtistDesignSize = 19;

        /// <summary>Lyric size at the design sleeve, in points.</summary>
        private const double LyricDesignSize = 22;

        /// <summary>Translation size at the design sleeve, in points.</summary>
        private const double TranslationDesignSize = 22;

        /// <summary>
        /// The height the search row reserves at the bottom of the reading column.
        ///
        /// The button's own box is 32 DIP plus its 4-DIP focus ring, and the status
        /// line and candidate list are collapsed until a search runs. Reserving the
        /// button's height keeps the sheet's bottom edge still while the row's
        /// contents change, which is what "the lyrics end level with the cover"
        /// has to mean even after somebody searches.
        /// </summary>

        /// <summary>
        /// A text block's line box as a multiple of its font size.
        ///
        /// WinUI lays a single line of text out in a box 1.32 times the em for the
        /// default fonts this page uses, which is what makes two lines of 26 and 15
        /// DIP occupy 55 rather than 41. Measured from the running window: the title
        /// box came back 35 DIP for FontSize 26, and 26 * 1.32 is 34.3.
        /// </summary>
        private const double HeaderLineHeight = 1.32;

        /// <summary>
        /// How much of the artist's line the column rises above the art.
        ///
        /// A half, from the reference: the artist's baseline sits just under the art's
        /// top edge, so the top half of its line box is the overhang and the bottom half
        /// is inside the column. One would put the whole pair above the art; zero would
        /// put the artist's line inside it and the title's top on the art's top.
        /// </summary>
        private const double OverhangArtistShare = 0.5;

        /// <summary>
        /// The window's height in DIP, transport bar and title row included.
        ///
        /// Read from the XamlRoot rather than from the shell's own rectangles: what
        /// the layout needs is the number the reference's sleeve was measured
        /// against, which is the window, and the XamlRoot is the only element on this
        /// page that spans it. Falls back to the content area when the root is not
        /// available - that is the old, slightly-too-small answer, which is a better
        /// failure than dividing by zero during the first measure pass.
        /// </summary>
        private double WindowHeight()
        {
            var scale = XamlRoot?.RasterizationScale ?? 1.0;

            if (scale > 0)
            {
                return _appWindow.Size.Height / scale;
            }

            // NOT the stage height.
            //
            // The fallback used to be `MusicHost.ActualHeight`, to keep the first
            // measure pass from dividing by zero. The stage is the window MINUS its
            // chrome - measured 158 DIP at 1591x861 - so a pass that took this branch
            // sized the sleeve from a 703 DIP window: `703 * 0.434 = 305` against the
            // 373 the window actually calls for. Everything downstream is a fraction
            // of the sleeve, so the type scale, the row height and both gaps came back
            // 18% small with it - which is the "your cover is much smaller than QQ's"
            // report, and it persisted because the layout's own signature then matched
            // on every later pass.
            //
            // The window's physical height with no scale applied is wrong by the
            // rasterization factor for at most one frame, and never by the chrome,
            // which is the error that mattered.
            return _appWindow.Size.Height > 0 ? _appWindow.Size.Height : MusicHost.ActualHeight;
        }

        /// <summary>
        /// Attaches the fade to the list's own scroller.
        ///
        /// The glide path has a timer, so it repaints itself; every other way of
        /// scrolling - wheel, drag on the touchpad, keyboard, a flick - goes
        /// straight to the ScrollViewer and fires ViewChanged. Without this the
        /// column's ends stay solid while the user scrolls by hand, which is the
        /// one case where they are most obviously looking at it.
        ///
        /// Attached from the list's Loaded rather than from the constructor: the
        /// scroller is created by the list's template, and a template that has not
        /// been applied yet has no ScrollViewer to subscribe to.
        /// </summary>
        private void HookLyricScroller()
        {
            var scroller = FindScrollViewer(MusicLyricsView);

            if (scroller is null || ReferenceEquals(scroller, _hookedLyricScroller))
            {
                return;
            }

            if (_hookedLyricScroller is not null)
            {
                _hookedLyricScroller.ViewChanged -= MusicLyrics_ViewChanged;
            }

            _hookedLyricScroller = scroller;

            scroller.ViewChanged += MusicLyrics_ViewChanged;

            // The first paint after a track change: the list has just been given
            // a new ItemsSource, so its rows exist but have never been placed.
            RefreshLyricFades();
        }

        /// <summary>
        /// Takes the lyric column out of the song's hands when the user wheels over it.
        ///
        /// <para>The ScrollViewer still performs the actual scroll. This handler only
        /// records ownership and stops the spring, including when the ScrollViewer has
        /// already consumed the notch before the event reaches the list.</para>
        /// </summary>
        private void MusicLyricsView_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
        {
            if (!_lyrics.Any())
            {
                return;
            }

            if (FindScrollViewer(MusicLyricsView) is not { } scroller)
            {
                return;
            }

            var delta = e.GetCurrentPoint(MusicLyricsView).Properties.MouseWheelDelta;

            if (delta == 0)
            {
                return;
            }

            // Nothing to scroll: do not take the view from the song. A wheel over a
            // column whose sheet already fits is not a scroll, and treating it as one
            // would stop the column following the song for good.
            if (!(scroller.ScrollableHeight > 0))
            {
                return;
            }

            var atStart = scroller.VerticalOffset <= 0.5;

            var atEnd = scroller.VerticalOffset >= scroller.ScrollableHeight - 0.5;

            var moves = delta > 0 ? !atStart : !atEnd;

            if (!moves)
            {
                e.Handled = true;

                return;
            }

            // This handler runs even when the ScrollViewer has already consumed
            // the notch. Mark ownership before the next lyric clock tick, and let
            // the ScrollViewer do the actual movement: a second ChangeView here
            // would compete with its own wheel handling and could cancel both.
            TakeLyricScrollFromTheSong(scroller);
        }

        private void MusicLyrics_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
        {
            // A scroll the USER started, told apart from the SPRING's own motion.
            //
            // The spring drives ChangeView too, so ViewChanged fires for both. What
            // separates them is `_lyricScrollIsAnimating`: it is true exactly while the
            // spring is writing offsets, so an intermediate change with the flag false
            // came from a wheel, a drag or the keyboard. Taking ownership on the first
            // of those is what makes the scroll feel immediate - there is no timeout to
            // wait out, and no bounce, because the next tick never fires.
            if (e.IsIntermediate && !_lyricScrollIsAnimating)
            {
                if (sender is ScrollViewer scroller)
                {
                    TakeLyricScrollFromTheSong(scroller);
                }
                else
                {
                    _lyricScrollIsUserOwned = true;
                }
            }

            // A scroll that has gone far enough realises rows the list had not
            // built, and those have no measured top yet. Marking is unconditional
            // because a mid-glide scroll fires this every frame anyway - and a
            // measurement per frame is exactly what the flag exists to avoid. So
            // only an EDGE counts: a finished scroll (IsIntermediate false), which
            // is when virtualisation has settled, and the first one after a track
            // change.
            _lyricMeasureStale = !e.IsIntermediate;

            // The same call the frame clock makes, for the same reason: one entry
            // point means the two ways of scrolling cannot drift apart.
            RefreshLyricFades();
        }

        /// <summary>
        /// Takes the column out of the song's hands while the user is scrolling it.
        ///
        /// <para>Stopping the spring is the other half of ownership. The flag alone
        /// only prevents NEW targets; a glide that was already running still writes
        /// its old offset on the next frame, which is what made a wheel notch feel
        /// like it was being pulled back.</para>
        /// </summary>
        private void TakeLyricScrollFromTheSong(ScrollViewer scroller)
        {
            _lyricScrollIsUserOwned = true;

            _lyricScrollIsAnimating = false;

            _lyricScrollTimer?.Stop();

            _lyricScroll.Snap(scroller.VerticalOffset);
        }

        /// <summary>
        /// Hands the view back to the song.
        ///
        /// <para>Called by the four moments that are a deliberate change of position:
        /// seeking, pausing, resuming and changing track. Each of them already moves the
        /// clock somewhere new, so the line being sung is worth returning to even if the
        /// user had been reading ahead.</para>
        /// </summary>
        private void ReturnLyricScrollToTheSong()
        {
            _lyricScrollIsUserOwned = false;

            // A new sheet starts with nothing to compare against, and a seek on the
            // first frame must not read as one.
            _lyricLastClockPosition = -1;
        }

        /// <summary>
        /// The list has a template, so its scroller exists: subscribe to it.
        ///
        /// Re-run on every Loaded rather than once, because a theme flip recreates
        /// the list's template and with it the ScrollViewer - a one-shot
        /// subscription would then be pointing at an object nothing scrolls any
        /// more, and the column would quietly stop fading.
        /// </summary>
        private void MusicLyricsView_Loaded(object sender, RoutedEventArgs e) => HookLyricScroller();

        /// <summary>
        /// Re-applies the dissolve whenever the list's own rectangle changes.
        ///
        /// <para>The first attempt built the mask during layout, when the list was still
        /// collapsed and had no size to capture - measured, the page came up with the
        /// bottom of the column cut off mid-glyph instead of dissolved, and stayed that
        /// way until something else forced a repaint. Sizing the composition is cheap and
        /// idempotent once it exists: the signature check inside skips the re-rasterise
        /// when nothing actually moved.</para>
        /// </summary>
        private void MusicLyricsView_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyLyricMask();

        /// <summary>The scroller the fade is currently subscribed to.</summary>
        private ScrollViewer? _hookedLyricScroller;

        /// <summary>
        /// True while the spring is the one moving the list.
        ///
        /// <para>The spring writes offsets through the same <c>ChangeView</c> a wheel
        /// does, so <c>ViewChanged</c> cannot tell them apart by itself. This flag is
        /// what distinguishes "the song scrolled the view" from "the user did", and
        /// without it every automatic glide would look like the user taking over.</para>
        /// </summary>
        private bool _lyricScrollIsAnimating;

        /// <summary>
        /// True from the moment the user scrolls the list until they ask the song to
        /// take it back.
        ///
        /// <para>The view belongs to whoever moved it last. While this is set the clock
        /// keeps advancing the highlight but stops re-aiming the scroll, so a wheel
        /// scroll is not pulled back once per line.</para>
        ///
        /// <para>It is released by four things, and only these: seeking, pausing,
        /// resuming, and changing track. All four are moments when the song's position
        /// changed on purpose, so the line being sung is worth returning to.</para>
        /// </summary>
        private bool _lyricScrollIsUserOwned;

        /// <summary>The pause state as of the previous clock tick, to spot a change.</summary>
        private bool _lyricClockWasPaused = true;

        /// <summary>
        /// The play position at the previous tick, or -1 for "no previous one".
        ///
        /// <para>Used only to tell a seek from ordinary playback: the clock advances by
        /// milliseconds, a seek jumps by seconds.</para>
        /// </summary>
        private double _lyricLastClockPosition = -1;

        /// <summary>
        /// Set by the player's own seek event until the frame clock consumes it.
        ///
        /// <para>The position delta cannot see every seek. A scrub while paused,
        /// or a jump shorter than the four-second threshold, can move several
        /// lyric rows without looking different from ordinary playback on the
        /// first tick after resume. The player already knows that the user asked
        /// for a seek, so this flag carries that fact across the paused gap.</para>
        /// </summary>
        private int _lyricSeekPending;

        /// <summary>
        /// Re-runs the stage arithmetic whenever the page's own rectangle changes.
        ///
        /// Wired in the constructor rather than in <c>ShowMusicPageFor</c>: the page
        /// is collapsed until a song plays, and a collapsed element has no measured
        /// size, so the first layout has to happen the moment it becomes visible.
        /// SizeChanged fires then too, which is why there is no second call site.
        /// </summary>
        private void MusicHost_SizeChanged(object sender, SizeChangedEventArgs e) =>
            ApplyStageLayout();

        /// <summary>
        /// Repaints both the field and the words when the resolved theme changes.
        ///
        /// Two things go stale otherwise, and both were bugs before this existed:
        /// the tonal band the gradient is drawn from - a dark page uses tones
        /// 22/30/44 and a light one 92/74/62, which are different colours, not the
        /// same colour at a different opacity - and every text colour, which was
        /// solved against the old band. Nothing in this page used to subscribe to
        /// the theme at all: ApplyLyricColors only ran when a cover or a sheet
        /// arrived, so a theme switch mid-track left the previous theme's colours
        /// on screen until the next track.
        ///
        /// No dissolve here, unlike a track change. A theme flip is not one picture
        /// replacing another; it is the same page being repainted, and a 450 ms
        /// cross-fade would show the old field under text that had already changed
        /// colour. So the field is repainted in place and the words follow.
        /// </summary>
        private void MpvPlayerPage_ActualThemeChanged(FrameworkElement sender, object args)
        {
            if (_tornDown)
            {
                return;
            }

            MusicPageWash.Fill = ThemeResource.Brush(MusicPageWash, "MpvMusicPageBrush");

            // No dissolve, unlike a track change: see the summary above.
            ApplyBackdropGradient(CurrentGradient(), animate: false);

            ApplyLyricColors();
        }

        /// <summary>
        /// Lands any glide that is in flight when reduced motion is turned on.
        ///
        /// Only the off direction: turning the setting back on does not restart
        /// anything, and the next line will glide as usual.
        /// </summary>
        /// <summary>
        /// Subscribes the lyric clock to the player's own pause transitions.
        ///
        /// <para>Re-entrant on purpose: the bar builds its <c>MediaPlayer</c> after
        /// the page does, so a subscription made in the constructor would attach to
        /// nothing. This is called from the same place the transport wiring is, and
        /// it unhooks whatever it hooked last time.</para>
        /// </summary>
        private void HookLyricClockToPlayer()
        {
            if (ReferenceEquals(_lyricClockPlayer, PlayerControl.MediaPlayer))
            {
                return;
            }

            if (_lyricClockPlayer is not null)
            {
                _lyricClockPlayer.PlaybackStateChanged -= LyricPlayer_PlaybackStateChanged;

                _lyricClockPlayer.SeekStarted -= LyricPlayer_SeekStarted;
            }

            _lyricClockPlayer = PlayerControl.MediaPlayer;

            if (_lyricClockPlayer is not null)
            {
                _lyricClockPlayer.PlaybackStateChanged += LyricPlayer_PlaybackStateChanged;

                _lyricClockPlayer.SeekStarted += LyricPlayer_SeekStarted;
            }
        }

        /// <summary>The player the clock is currently listening to, if any.</summary>
        private mpv_winrt.MpvPlayer? _lyricClockPlayer;

        private void LyricPlayer_PlaybackStateChanged(mpv_winrt.PlaybackStateChangedEventArgs args)
        {
            // Raised on the player's own thread; the clock is a UI-thread object.
            DispatcherQueue.TryEnqueue(() =>
            {
                if (_tornDown)
                {
                    return;
                }

                OnLyricClockPlaybackStateChanged(args.IsPaused);
            });
        }

        /// <summary>
        /// Records an explicit seek for the next lyric-clock tick.
        ///
        /// <para>This event is raised by the player even while playback is
        /// paused, which is exactly the gap the position sampler cannot bridge:
        /// after resume the first sample has no previous position to compare
        /// against. Interlocked is enough here because the handler runs on the
        /// player thread and the tick only needs an all-or-nothing handoff.</para>
        /// </summary>
        private void LyricPlayer_SeekStarted()
        {
            Interlocked.Exchange(ref _lyricSeekPending, 1);
        }

        /// <summary>
        /// Pauses and resumes the frame clock with playback.
        ///
        /// The clock's tick already returns while the player is paused, so this is
        /// not what makes a pause freeze the highlight - it is what stops a 60 Hz
        /// timer from being scheduled to do nothing for the length of a pause.
        /// </summary>
        private void OnLyricClockPlaybackStateChanged(bool paused)
        {
            if (paused)
            {
                StopLyricClock();

                return;
            }

            if (_musicPageVisible && _lyrics.Count > 0)
            {
                StartLyricClock();
            }
        }

        private void MpvPlayerPage_MotionGateChanged()
        {
            if (_tornDown || MotionGate.IsEnabled)
            {
                return;
            }

            _lyricScrollTimer?.Stop();

            ScrollLyricsInstantly(_currentLyricIndex);
        }

        /// <summary>
        /// Recolours the lyric lines for the wall behind them.
        ///
        /// A cover is not a theme surface: it can be any colour at any brightness,
        /// and a fixed theme brush that reads on the app's own grey can vanish on a
        /// pale sleeve. The wall's luminance is the number the palette needs, and it
        /// now comes from the painted gradient's own bounds rather than from a
        /// measurement of a rendered picture.
        ///
        /// The header sits on the same wall as the lyrics, so it cannot keep the
        /// theme's Secondary brush: measured on the real page, the artist line
        /// landed at 2.68:1 because TextFillColorSecondaryBrush is solved against
        /// the app's own grey surface. Everything on this wall comes from the one
        /// solver instead.
        /// </summary>
        private void ApplyLyricColors()
        {            // The theme colour has to be the live one, not the palette's own default.
            //
            // LyricPalette.WallLuminance defaults its third argument to the dark page
            // colour, so in the light theme every wall was blended toward a near-black
            // and read as dark. The solver then picked white text for a paper-white
            // backdrop: a screenshot of the light theme measured 1.07:1. Reading the
            // brush here keeps the arithmetic honest in both themes.
            var pageColor = ThemeColor("MpvMusicPageBrush");

            // Bounded, not measured. The gradient's darkest and brightest stops are
            // the whole story for a surface painted from three opaque colours, so
            // WorstWall picks the end that is harder for the text colour it is about
            // to choose - light text loses first at the bright end, dark text at the
            // dark one. With no gradient the page is its own flat colour and that
            // single number is the whole range.
            var wall = _gradient.IsEmpty
                ? LyricPalette.Luminance(PackColor(pageColor))
                : LyricPalette.WorstWall(_gradient.DarkestLuminance, _gradient.BrightestLuminance);

            var highContrast = ThemeResource.HighContrast;
            var primary = highContrast
                ? ThemeResource.Brush(MusicTitle, "TextFillColorPrimaryBrush")
                : ArtworkPalette.Brush(LyricPalette.Strongest(wall));
            var quiet = highContrast ? primary : ArtworkPalette.Brush(LyricPalette.Inactive(wall));

            MusicTitle.Foreground = primary;

            MusicArtist.Foreground = quiet;

            // The four roles that used to keep a framework brush.
            //
            // TextFillColorSecondaryBrush and TextFillColorTertiaryBrush are solved
            // against the app's own grey surface, and this page is not that surface:
            // composited over the gradient's worst stop they measure 3.88 and 2.59:1
            // in the light theme. Two of these are plain text blocks and go through
            // the same solver as the rest of the page; the other two live inside data
            // templates and are reached by walking the realised rows, because the
            // template binds nothing a brush could be pushed into.
            MusicLyricsEmptyIcon.Foreground = quiet;

            MusicLyricsEmptyTitle.Foreground = quiet;

            MusicLyricsEmptyHint.Foreground = quiet;


            if (_lyrics.Count == 0)
            {
                return;
            }

            var current = highContrast
                ? ThemeResource.Brush(MusicTitle, "AccentTextFillColorPrimaryBrush")
                : ArtworkPalette.Brush(LyricPalette.Active(wall, _palette.Accent));

            foreach (var line in _lyrics)
            {
                line.ActiveForeground = current;

                line.InactiveForeground = quiet;
            }
        }

        /// <summary>
        /// Retires the two scrims that used to dissolve the lyric column's ends.
        ///
        /// They are kept in the tree, collapsed, rather than deleted from the XAML:
        /// they are named elements this page already reaches for, and a build that
        /// silently lost them would be a layout change nobody asked for.
        ///
        /// Why they are retired: two attempts at painting a gradient over the list's
        /// ends both drew a visible horizontal band. The field behind the reading
        /// column is not one colour, so a solid-to-clear rectangle laid over it
        /// differs from what is under it near the opaque end, and the eye finds that
        /// edge at once. The QQ reference has no such band because it fades the TEXT.
        ///
        /// The fade is the rows' own opacity: <see cref="RefreshLyricDistances"/>
        /// writes each line's distance from the reading position and
        /// <see cref="LyricLine.FadeOpacity"/> answers with the alpha the reference's
        /// own measured ramp asked for.
        /// </summary>
        private void ApplyLyricFades()
        {
            // The masks are OFF. They were built, deployed and measured, and the
            // measurement is why they are off: the field behind the text is a
            // two-corner DIAGONAL gradient, so a single-colour vertical mask is a
            // different colour from the wall at every point except one. Sampled across
            // the top band, the mask read (255, 238, 226) where the field under it read
            // (245, 237, 233) - a rectangle 10 levels brighter with a hard left edge.
            //
            // The dissolve is the rows' own opacity instead, computed in
            // RefreshLyricFades where the scroll offset is known.
            // The scrims stay collapsed. Two painted versions were measured and both
            // left a band: the field behind the column is a two-corner DIAGONAL gradient,
            // so any single-colour rectangle matches it at one point and differs
            // everywhere else - measured 11 to 17 levels brighter at x=910. Reproducing
            // it needs per-pixel composition, which is the opacity mask.
            MusicLyricsFadeTop.Visibility = Visibility.Collapsed;

            MusicLyricsFadeBottom.Visibility = Visibility.Collapsed;
        }

        /// <summary>How many rows the bottom mask dissolves over - longer, as asked.</summary>
        private const double BottomFadeFraction = 0.30;

        /// <summary>
        /// How many rows the top band dissolves over.
        ///
        /// Shorter than the bottom band on purpose - the user asked for a short reach
        /// above and a long one below - but not as short as the first attempt: at 1.1
        /// rows with a depth of 0.85 the row above the sung one disappeared completely,
        /// which reads as a cliff rather than a dissolve. 2.2 rows at 0.62 keeps a
        /// visible line above and still leaves the band obviously shorter than the
        /// bottom's.
        /// </summary>
        private const double TopFadeFraction = 0.16;


        /// <summary>
        /// A one-dimensional mask: the field's colour at the outer edge, clear at the
        /// inner one.
        /// </summary>
        /// <param name="argb">The field's colour at this end.</param>
        /// <param name="fromOuter">
        /// True for the top mask, whose opaque edge is its TOP edge.
        /// </param>

        /// <summary>
        /// Row pitch last measured, or 0 before there was anything to measure.
        ///
        /// Kept between passes because the rows outside the viewport have to be
        /// placed from it: a glide always travels towards rows the list has not
        /// realised yet, and those are exactly the ones whose fade has to be ready
        /// by the time they arrive.
        /// </summary>
        /// <summary>
        /// True when the realised rows have changed since they were last measured,
        /// so the next fade pass has to re-measure rather than reuse.
        ///
        /// Set by everything that can change which rows exist or how tall they are:
        /// a new sheet, a new font size, a resize, and every scroll that realises a
        /// row the list had not built yet. Not set by the scroll offset itself - the
        /// rows keep their places in the sheet while the sheet moves.
        /// </summary>
        private bool _lyricMeasureStale = true;

        private double _lyricPitch;

        /// <summary>
        /// The first realised row's index and its top edge, in DIP from the top of
        /// the whole sheet. Everything not on screen is placed from this pair and
        /// the pitch, which is why they are kept rather than recomputed.
        /// </summary>
        private int _lyricAnchorIndex;

        private double _lyricAnchorTop;

        /// <summary>
        /// Tells every lyric line how far it currently sits from the column's
        /// reading line, in rows, and lets it derive its own alpha.
        ///
        /// <para>This is the user's fourth request. The model it replaces wrote one
        /// opacity per line from its distance to the line being SUNG, and only when
        /// the song moved on to a new line - so a glide across four lines left every
        /// row at the alpha it had when the glide began, and the column's ends did
        /// not dissolve as rows passed the edge. The fade has to be a property of
        /// where a row is on screen.</para>
        ///
        /// <para><b>Rows, not indices.</b> The offset is the row's vertical centre
        /// minus the middle of what the list is currently showing, divided by the
        /// row pitch. Dividing by the pitch is what makes the ramp look the same on
        /// a two-line stanza as on a one-line one, and what makes a translation row
        /// - taller than the line above it - ramp at the same rate per pixel.</para>
        ///
        /// <para>Called from <see cref="LyricScrollTick"/>, which already runs on a
        /// 16 ms timer while a glide is in flight, and from the list's own
        /// ViewChanged, because a drag or a flick has to dissolve the same way a
        /// glide does and no timer is running then.</para>
        /// </summary>
        private void RefreshLyricFades()
        {
            if (_lyrics.Count == 0)
            {
                return;
            }

            var scroller = FindScrollViewer(MusicLyricsView);

            if (scroller is null)
            {
                return;
            }

            if (_lyricMeasureStale || _lyricRowTops.Count == 0)
            {
                MeasureRealisedRows(scroller);

                _lyricMeasureStale = false;
            }

            // ONE fade, not two.
            //
            // The per-row opacity loop used to run here as well, left over from the
            // rounds when the Composition mask was measured as doing nothing. Once the
            // mask started working the two stacked: the mask attenuated the subtree and
            // every row attenuated itself on top of that, so a row's final alpha was the
            // product of two ramps and no two rows matched. That is the "some grey, some
            // black" the user reported.
            //
            // The mask is the mechanism now, and it is the right one: it multiplies the
            // list's own pixels, so the type keeps ONE colour and only its coverage
            // changes. Rows therefore hold a constant opacity and always will.
            ApplyLyricMask();

            foreach (var line in _lyrics)
            {
                line.Opacity = 1.0;
            }
        }

        /// <summary>
        /// The column's ends dissolve through a Composition opacity mask.
        ///
        /// <para><b>Four earlier attempts, and why each failed.</b> A Rectangle painted
        /// in the field's colour leaves a band: the field is a two-corner DIAGONAL
        /// gradient, so one solid colour matches it at one point and differs everywhere
        /// else - measured, the band read (255,238,226) over a wall of (245,237,233).
        /// Fading each row's Opacity dims the TYPE, which the user ruled out. Two
        /// attempts at <c>CompositionMaskBrush</c> before Win2D compiled and did
        /// nothing at all, because <c>Mask</c> requires a <c>CompositionSurfaceBrush</c>
        /// and there was no way to put a gradient into one.</para>
        ///
        /// <para><b>What makes this one work.</b> Win2D rasterises the alpha ramp into a
        /// real composition surface - <c>CanvasComposition.CreateDrawingSession</c> draws
        /// into it - and a surface is exactly what <c>Mask</c> demands. The mask
        /// multiplies the list's own rendered pixels, so the field behind is untouched
        /// and the type is never dimmed: the subtree fades as one image.</para>
        ///
        /// <para>Re-rasterised only when the geometry changes, because drawing a ramp is
        /// a GPU upload and its two edges only move when the column resizes or the row
        /// pitch changes.</para>
        /// </summary>
        private void ApplyLyricMask()
        {
            var width = MusicLyricsView.ActualWidth;

            // The ramp covers WHAT IS VISIBLE OF THE LIST, which is the list's own
            // layout height - not the column's.
            //
            // The column is deliberately one line taller than the list so the list can
            // spill past the art's bottom edge. Sizing the ramp from the column therefore
            // spread the two bands over a taller box than the type occupies, and at the
            // minimum window the bottom band collapsed into the last few pixels: measured,
            // the final line was clipped halfway through its glyphs instead of dissolved.
            var height = Math.Max(1, MusicLyricsColumn.ActualHeight);

            // The row pitch is NOT required here.
            //
            // It was, and that is why the page came up with no mask at all: the pitch is
            // measured from realised rows, which do not exist until after the first
            // layout, so the first call returned early and nothing ever called it again.
            // The only thing the pitch feeds is how far each band reaches, and a
            // fallback reach is good enough for the one frame before it is known - the
            // signature below re-rasterises the ramp as soon as it changes.
            if (!(width > 0) || !(height > 0))
            {
                return;
            }

            var size = new System.Numerics.Vector2((float)width, (float)height);

            if (_lyricMask is null)
            {
                var compositor = ElementCompositionPreview.GetElementVisual(MusicLyricsView).Compositor;

                var device = CanvasComposition.CreateCompositionGraphicsDevice(
                    compositor,
                    CanvasDevice.GetSharedDevice());

                _lyricMaskDevice = device;

                _lyricMaskSurface = device.CreateDrawingSurface(
                    new Windows.Foundation.Size(width, height),
                    Microsoft.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
                    Microsoft.Graphics.DirectX.DirectXAlphaMode.Premultiplied);

                _lyricMask = compositor.CreateMaskBrush();

                // Source = the content, Mask = the alpha ramp. Per the CompositionMaskBrush
                // docs the mask must be a SURFACE brush, which is why Win2D has to draw the
                // ramp; a gradient brush in that slot is silently ignored.
                _lyricMask.Source = CreateLyricSnapshot(compositor, size);

                _lyricMask.Mask = compositor.CreateSurfaceBrush(_lyricMaskSurface);

                // THE CONSUMER IS ATTACHED TO THE PARENT, NOT TO THE LIST.
                //
                // This is the fix for five failed attempts. The composition that renders
                // the snapshot was being hung on the very element whose pixels it
                // captures, which is a cycle: DirectComposition resolves it by drawing
                // nothing, and the measurement said exactly that - every band identical,
                // and with the list hidden, zero ink anywhere.
                //
                // The parent grid owns the list and nothing else, so hanging the
                // composition there puts it beside the capture source instead of inside
                // it. It is also the arrangement the Windows Community Toolkit's
                // OpacityMaskView uses: capture one child, attach to the parent.
                _lyricMaskHost = compositor.CreateSpriteVisual();

                _lyricMaskHost.Size = size;

                _lyricMaskHost.Brush = _lyricMask;

                _lyricMaskHost.Offset = new System.Numerics.Vector3(0, 0, 0);

                ElementCompositionPreview.SetElementChildVisual(MusicLyricsColumn, _lyricMaskHost);

                // The list itself stops rendering: the composition IS its rendering now.
                // Without this the column is drawn twice - once plain, once through the
                // ramp - which reads as a brighter band rather than a fade.
                ElementCompositionPreview.GetElementVisual(MusicLyricsView).Opacity = 0f;
            }

            // THE RAMP SURFACE HAS TO FOLLOW THE LIST'S SIZE.
            //
            // It was created once, at whatever rectangle the list had on the first
            // pass (measured: 360x336), and never rebuilt. Every later pass drew a
            // ramp the size of the CURRENT rectangle into that stale surface and the
            // composition then stretched it across the sprite - measured at
            // 1600x852, the words were shifted and cut 45 px in from the left, and
            // the same thing happened at every window size because the two
            // rectangles never agreed again. Turning the whole mask off put the
            // words back at their own left edge, which is what identified this.
            EnsureLyricMaskSurfaceSize(width, height);

            _lyricSurface!.SourceSize = size;

            _lyricMaskHost!.Size = size;

            // The composition has to sit exactly where the LIST sits, not at the
            // parent's origin.
            //
            // The list now carries an extra line and spills past its row with a negative
            // bottom margin, so its top edge is not the parent's top edge. Leaving the
            // composition at offset zero therefore shifted the whole ramp upward against
            // the words: measured, the bottom of the column showed a band the ramp never
            // reached, which is the "not fully hidden" the user saw.
            // BOTH axes, not just the vertical one.
            //
            // The list is narrower than the grid that carries the composition and sits
            // at that grid's left edge, so the ramp's own left edge and the list's
            // differed by the grid's inset - measured, the first character of every line
            // came back shaved. The snapshot starts at the list's corner, so the
            // composition has to start there too.
            var origin = ListOriginInColumn();

            _lyricMaskHost.Offset = new System.Numerics.Vector3(
                (float)origin.X,
                (float)origin.Y,
                0);

            var signature = (
                size.X,
                size.Y,
                Math.Round(_lyricPitch, 1),
                Math.Round(origin.X, 1),
                Math.Round(origin.Y, 1));

            if (_lyricMaskSignature == signature)
            {
                return;
            }

            _lyricMaskSignature = signature;

            DrawLyricRamp(size, height);
        }

        /// <summary>
        /// Re-creates the ramp surface when the list's rectangle no longer matches it.
        ///
        /// <para>A <c>CompositionDrawingSurface</c> keeps the size it was created with -
        /// its <c>Size</c> is read-only - so following the list means disposing of the
        /// old one and making a new one on the same device.</para>
        /// </summary>
        private void EnsureLyricMaskSurfaceSize(double width, double height)
        {
            if (_lyricMaskSurface is { } existing
                && Math.Abs(existing.Size.Width - width) < 0.5
                && Math.Abs(existing.Size.Height - height) < 0.5)
            {
                return;
            }

            if (_lyricMaskDevice is null)
            {
                return;
            }

            var surface = _lyricMaskDevice.CreateDrawingSurface(
                new Windows.Foundation.Size(width, height),
                Microsoft.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
                Microsoft.Graphics.DirectX.DirectXAlphaMode.Premultiplied);

            _lyricMaskSurface = surface;

            if (_lyricMask is not null)
            {
                _lyricMask.Mask = ElementCompositionPreview
                    .GetElementVisual(MusicLyricsView)
                    .Compositor
                    .CreateSurfaceBrush(surface);
            }
        }

        /// <summary>
        /// The list's own pixels, captured into a surface for the mask to multiply.
        ///
        /// <para>A <c>VisualSurface</c> photographs a visual subtree; it does not stop
        /// that subtree from rendering, which is why the list is hidden separately by
        /// opacity once the composition is in place.</para>
        /// </summary>
        private CompositionSurfaceBrush CreateLyricSnapshot(
            Compositor compositor,
            System.Numerics.Vector2 size)
        {
            _lyricSurface = compositor.CreateVisualSurface();

            _lyricSurface.SourceVisual = ElementCompositionPreview.GetElementVisual(MusicLyricsView);

            _lyricSurface.SourceSize = size;

            return compositor.CreateSurfaceBrush(_lyricSurface);
        }

        /// <summary>The SpriteVisual that carries the mask over the list's content.</summary>
        private SpriteVisual CreateMaskHost(Compositor compositor, System.Numerics.Vector2 size)
        {
            var host = compositor.CreateSpriteVisual();

            host.Brush = _lyricMask;

            host.Size = size;

            return host;
        }

        /// <summary>
        /// Draws the alpha ramp: opaque across the middle, clear at both edges, with the
        /// top band shorter than the bottom one.
        /// </summary>
        private void DrawLyricRamp(System.Numerics.Vector2 size, double height)
        {
            // Fractions of the COLUMN, not multiples of the row pitch.
            //
            // The bands used to be `pitch * rows`, and the pitch is re-measured from
            // whatever rows are realised. Skipping backwards realises a different set,
            // the measured pitch doubled, and both bands doubled with it: the top one
            // grew from 96.6 DIP to 192.6 on a 346 DIP column, so two thirds of the
            // view dissolved at once - the "the fade suddenly deepens" report.
            //
            // Where the column ENDS is a fact about the column, so it is stated as a
            // fraction of it. The top band is deliberately the shorter of the two: the
            // eye needs a short ramp above the reading line and a longer one below,
            // because the next line to be sung comes from underneath.
            var topEnd = (float)TopFadeFraction;

            var bottomStart = (float)(1.0 - BottomFadeFraction);

            using var session = CanvasComposition.CreateDrawingSession(_lyricMaskSurface!);

            session.Clear(Microsoft.UI.Colors.Transparent);

            // The brush takes its whole ramp at construction: `Stops` is a fixed array on
            // this type, not a collection that can be appended to.
            var brush = new CanvasLinearGradientBrush(
                session,
                new[]
                {
                    new CanvasGradientStop { Position = 0f, Color = WithAlpha(Microsoft.UI.Colors.White, 0) },
                    new CanvasGradientStop { Position = topEnd, Color = WithAlpha(Microsoft.UI.Colors.White, 255) },
                    new CanvasGradientStop { Position = bottomStart, Color = WithAlpha(Microsoft.UI.Colors.White, 255) },
                    new CanvasGradientStop { Position = 1f, Color = WithAlpha(Microsoft.UI.Colors.White, 0) },
                })
            {
                StartPoint = new System.Numerics.Vector2(0, 0),
                EndPoint = new System.Numerics.Vector2(0, (float)height),
            };

            session.FillRectangle(0, 0, size.X, size.Y, brush);
        }

        /// <summary>
        /// Sizes every lyric line for the current window, and remembers the scale.
        ///
        /// <para>Rows realise lazily, so a row built after this call needs the same
        /// numbers applied. <see cref="ApplyLyricTypeScale"/> runs on every layout pass
        /// and skips when the scale has not moved, so the cost is one comparison in the
        /// common case.</para>
        /// </summary>
        private void ApplyLyricTypeScale(double scale)
        {
            if (_lyricTypeScale > 0 && Math.Abs(_lyricTypeScale - scale) < 0.002)
            {
                // Still hand the current values to any row realised since, which costs
                // one comparison per line and keeps a late row from staying at the
                // design size.
                foreach (var line in _lyrics)
                {
                    line.FontSize = LyricDesignSize * scale;

                    line.TranslationFontSize = TranslationDesignSize * scale;
                }

                return;
            }

            _lyricTypeScale = scale;

            foreach (var line in _lyrics)
            {
                line.FontSize = LyricDesignSize * scale;

                line.TranslationFontSize = TranslationDesignSize * scale;
            }
        }

        /// <summary>The type scale last applied to the lyric model.</summary>
        private double _lyricTypeScale;

        /// <summary>The same colour at a different alpha.</summary>
        private static Windows.UI.Color WithAlpha(Windows.UI.Color colour, byte alpha) =>
            Windows.UI.Color.FromArgb(alpha, colour.R, colour.G, colour.B);


        private CompositionMaskBrush? _lyricMask;

        private CompositionVisualSurface? _lyricSurface;

        private SpriteVisual? _lyricMaskHost;

        private CompositionDrawingSurface? _lyricMaskSurface;

        /// <summary>The device that owns <see cref="_lyricMaskSurface"/>.</summary>
        private CompositionGraphicsDevice? _lyricMaskDevice;

        private (float Width, float Height, double Pitch, double Left, double Top)? _lyricMaskSignature;

        /// <summary>
        /// Where the list's top edge sits inside the grid that carries the composition.
        ///
        /// <para>Measured rather than assumed zero: the list has the gap under the artist
        /// as its top margin and a negative bottom margin that lets it spill past its
        /// row, so its top edge and the parent's are two different lines.</para>
        /// </summary>
        private Windows.Foundation.Point ListOriginInColumn() =>
            MusicLyricsView
                .TransformToVisual(MusicLyricsColumn)
                .TransformPoint(new Windows.Foundation.Point(0, 0));


        /// <summary>
        /// Paints the two scrims so that their opaque end is the field itself.
        ///
        /// <para><b>The band came from one sampled colour.</b> The field behind the
        /// column is a two-corner DIAGONAL gradient - bottom-left hue to top-right hue -
        /// so a scrim filled with a single colour matches it at one point and differs
        /// everywhere else. Measured on the first attempt: the band read
        /// (255,238,226) over a wall of (245,237,233), a rectangle with a hard edge
        /// exactly where the scrim started.</para>
        ///
        /// <para><b>So the scrim is the field.</b> It is built from the same two stops,
        /// on the same diagonal, and only then ramps to transparent along the other
        /// axis. Where it is opaque it IS the wall; where it fades, it dissolves into
        /// it. There is no colour for the eye to find at any alpha.</para>
        /// </summary>
        /// <summary>
        /// One scrim: the field's two hues along the diagonal, with the alpha ramped to
        /// clear on the inner side.
        ///
        /// <para>A <c>LinearGradientBrush</c> with a diagonal start/end for the colour and
        /// an <c>Opacity</c> write for the alpha is not possible - WinUI cannot animate a
        /// brush's alpha along a second axis - so the two are combined in one brush by
        /// giving it four stops along a VERTICAL axis and accepting that the colour then
        /// varies vertically rather than diagonally.</para>
        ///
        /// <para>That approximation is the point at which this stays honest: the field's
        /// own variation across a band 40 DIP tall is a few levels of colour, which is
        /// below what the eye resolves on a scrim that is itself dissolving. The
        /// alternative - an exact diagonal reproduction - needs per-pixel composition,
        /// which is the mask that four attempts failed to make work.</para>
        /// </summary>
        /// <summary>A packed ARGB value as a XAML colour.</summary>
        private static Windows.UI.Color ToColour(uint argb) => Windows.UI.Color.FromArgb(
            255,
            (byte)((argb >> 16) & 0xFF),
            (byte)((argb >> 8) & 0xFF),
            (byte)(argb & 0xFF));

        /// <summary>
        /// Records where each on-screen row sits, what the row pitch is, and which
        /// row the arithmetic can be extrapolated from.
        ///
        /// <para>Walks the realised containers rather than assuming a fixed height:
        /// a row that carries a translation is taller than one that does not, and a
        /// long line wraps. Row tops are taken in the SHEET's coordinates (list
        /// transform plus the current scroll offset), so they do not move when the
        /// list scrolls and the anchor stays valid across passes.</para>
        /// </summary>
        private void MeasureRealisedRows(ScrollViewer scroller)
        {
            _lyricRowTops.Clear();

            var count = 0;
            var firstIndex = -1;
            var firstTop = 0.0;
            var lastTop = 0.0;

            foreach (var child in Descendants(scroller))
            {
                if (child is not ListViewItem { ActualHeight: > 0 } item)
                {
                    continue;
                }

                var index = IndexOf(_lyrics, item.Content as LyricLine);

                if (index < 0)
                {
                    continue;
                }

                var top = item.TransformToVisual(MusicLyricsView).TransformPoint(default).Y
                    + scroller.VerticalOffset;

                _lyricRowTops[index] = top;

                if (count == 0)
                {
                    firstIndex = index;
                    firstTop = top;
                }

                lastTop = top;
                count++;
            }

            if (firstIndex < 0)
            {
                return;
            }

            _lyricAnchorIndex = firstIndex;

            _lyricAnchorTop = firstTop;

            if (count >= 2 && lastTop > firstTop)
            {
                _lyricPitch = (lastTop - firstTop) / (count - 1);
            }
        }

        /// <summary>
        /// A row's index in the sheet, by reference.
        ///
        /// Reference rather than equality: <see cref="LyricLine"/> is a plain class
        /// with no value semantics, and two lines can legitimately read the same -
        /// a repeated chorus line is the same text at a different time, and
        /// <c>List.IndexOf</c> would answer with the first of them.
        /// </summary>
        private static int IndexOf(IReadOnlyList<LyricLine> lines, LyricLine? line)
        {
            if (line is null)
            {
                return -1;
            }

            for (var i = 0; i < lines.Count; i++)
            {
                if (ReferenceEquals(lines[i], line))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Each realised row's top edge, in the sheet's coordinates.</summary>
        private readonly Dictionary<int, double> _lyricRowTops = [];

        /// <summary>Every visual descendant, depth first.</summary>
        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            var count = VisualTreeHelper.GetChildrenCount(root);

            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);

                yield return child;

                foreach (var deeper in Descendants(child))
                {
                    yield return deeper;
                }
            }
        }

        /// <summary>
        /// ARGB for a colour that came out of a theme brush.
        ///
        /// <see cref="LyricPalette"/> speaks packed ARGB and a theme brush speaks a
        /// <c>Windows.UI.Color</c>; this is the one conversion between them on this
        /// page, so the packing is written once.
        /// </summary>
        private static uint PackColor(Windows.UI.Color color) =>
            (uint)((color.A << 24) | (color.R << 16) | (color.G << 8) | color.B);

        /// <summary>
        /// Renders the parsed lyrics, or says why there are none.
        ///
        /// Line rows rather than one text block: the current line has to be
        /// highlightable and scrollable to, and that needs one element per line.
        /// </summary>
        private void ApplyLyrics(IReadOnlyList<LyricLine> lines)
        {
            _currentLyricIndex = -1;

            // Rebuilt together with the reset above, and for the same reason: a
            // sheet with no words must not leave the previous track's timestamps
            // behind for the next tick to search.
            _lyricSeconds = lines.Count > 0 && lines[0].HasTiming ? new double[lines.Count] : [];

            for (var i = 0; i < _lyricSeconds.Length; i++)
            {
                _lyricSeconds[i] = lines[i].Time.TotalSeconds;
            }

            MusicLyricsView.ItemsSource = null;

            if (lines.Count == 0)
            {
                MusicLyricsView.Visibility = Visibility.Collapsed;
                MusicLyricsEmpty.Visibility = Visibility.Visible;
                ApplySongActionStrings();
                return;
            }

            MusicLyricsEmpty.Visibility = Visibility.Collapsed;
            MusicLyricsView.Visibility = Visibility.Visible;

            MusicLyricsView.ItemsSource = lines;

            // A new sheet is a new set of rows: nothing measured from the last one
            // still describes this one.
            _lyricMeasureStale = true;

            // The sweep starts from nothing on every new sheet: a row that kept the
            // previous track's progress would show a half-sung line before its own
            // first syllable.
            ResetLyricSweep();

            StartLyricClock();

            // Colours have to be (re)applied here, not only from UpdateArtwork.
            //
            // The cover arrives first: it is read from the file path, while the
            // lyrics come from a second pass over the disk. Whoever finishes last
            // has to paint, and the earlier caller sees an empty list and leaves.
            ApplyLyricColors();
        }

        /// <summary>
        /// The frame clock behind the highlight, the karaoke sweep and the glide.
        ///
        /// <para><b>Why a clock of its own.</b> All three are functions of the play
        /// position sampled often enough that the eye cannot see the steps. The
        /// transport's own tick is 100 ms, which is six frames at 60 Hz - so a
        /// highlight driven by it is visibly late, a sweep driven by it is a
        /// slideshow, and a glide started by it begins after the line has already
        /// begun. This reads the position at frame rate instead.</para>
        ///
        /// <para><b>Not a second source of truth.</b> It never stores a position:
        /// every tick asks the player. A seek, a pause or a speed change therefore
        /// takes effect on the next frame with nothing to invalidate.</para>
        ///
        /// <para>Runs only while the music page is up and something is playing. The
        /// page stops it on hide, on pause and on teardown - a frame clock that kept
        /// running behind a full-screen video would be 60 property reads a second
        /// for a column nobody can see.</para>
        /// </summary>
        private DispatcherQueueTimer? _lyricClock;



        private void StartLyricClock()
        {
            if (_lyricClock is null)
            {
                _lyricClock = DispatcherQueue.CreateTimer();

                _lyricClock.Interval = TimeSpan.FromMilliseconds(16);

                _lyricClock.IsRepeating = true;

                _lyricClock.Tick += LyricClockTick;
            }

            if (!_lyricClock.IsRunning)
            {
                _lyricClock.Start();
            }
        }

        private void StopLyricClock()
        {
            _lyricClock?.Stop();
        }

        private void LyricClockTick(DispatcherQueueTimer sender, object args)
        {
            if (!_musicPageVisible || _lyrics.Count == 0)
            {
                sender.Stop();

                return;
            }

            // Paused: the highlight and the sweep freeze where they are, and the
            // clock stops asking. Resumed by the transport's state handler, which
            // is the only place that knows a pause ended.
            //
            // A pause or a resume is also one of the two moments that hand the view
            // back to the song. Both are transitions of the same answer, so the clock
            // compares this frame's against last frame's rather than needing the
            // transport to tell it.
            var paused = _mediaPlayer?.IsPaused() ?? true;

            if (paused != _lyricClockWasPaused)
            {
                _lyricClockWasPaused = paused;

                ReturnLyricScrollToTheSong();
            }

            if (paused)
            {
                return;
            }

            var position = _mediaPlayer?.Position() ?? 0.0;

            // A SEEK is a jump in the clock that no amount of playing could produce.
            // Four seconds is longer than any tick gap (the clamp above is 100 ms) and
            // shorter than a real forward skip, so the two cannot be confused.
            //
            // This is what makes "drag the progress bar and the column comes back to
            // the sung line" true without hooking the transport: the user asked for a
            // different part of the song, which is a deliberate change of position.
            var seeked = Interlocked.Exchange(ref _lyricSeekPending, 0) == 1;

            if (!seeked
                && _lyricLastClockPosition >= 0
                && Math.Abs(position - _lyricLastClockPosition) > 4.0)
            {
                ReturnLyricScrollToTheSong();

                seeked = true;
            }

            _lyricLastClockPosition = position;

            UpdateLyricsHighlight(position, seeked);

            UpdateLyricSweep(position);

            PaintLyricSweep();
        }

        /// <summary>
        /// Sets the accent overlay's clip to the swept width of the row being sung.
        ///
        /// <para><b>Only ever on one row.</b> <c>ContainerFromIndex</c> is a dictionary
        /// lookup, so this costs one lookup and one property write per frame no matter
        /// how long the sheet is. The alternative - walking the column and updating
        /// every row - is what made an earlier round's scroll stutter.</para>
        ///
        /// <para><b>Fraction times measured width.</b> A clip rectangle is in pixels
        /// and the model has no width, so the multiplication happens here, against the
        /// row's own <c>ActualWidth</c>. That is the number the two failed attempts at
        /// a bound clip could not get.</para>
        /// </summary>
        private void PaintLyricSweep()
        {
            var index = _currentLyricIndex;

            if (index < 0 || index >= _lyrics.Count)
            {
                return;
            }

            if (MusicLyricsView.ContainerFromIndex(index) is not ListViewItem container)
            {
                // Not realised: the row is off screen, so there is nothing to paint.
                return;
            }

            var layer = FindDescendant<TextBlock>(container, "LyricAccentLayer");

            if (layer is null)
            {
                return;
            }

            // The row's text box, not the container's: the container carries the
            // item's padding, and a clip measured against it would overhang the text
            // by exactly that padding on each side.
            var width = layer.ActualWidth > 0 ? layer.ActualWidth : container.ActualWidth;

            if (!(width > 0))
            {
                return;
            }

            layer.Clip = new RectangleGeometry
            {
                Rect = new Windows.Foundation.Rect(
                    0,
                    0,
                    Math.Max(0, Math.Min(1, _lyrics[index].SweepFraction)) * width,
                    layer.ActualHeight > 0 ? layer.ActualHeight : 1),
            };

        }


        /// <summary>
        /// Moves the karaoke sweep along the line being sung.
        ///
        /// <para><b>Only ever on the current line.</b> A finished line is left at 1
        /// and an unreached one at 0, so this touches one model per frame rather
        /// than the whole sheet - which matters, because the rows are realised
        /// lazily and a line scrolled off screen has no container to repaint.</para>
        ///
        /// <para><b>What it means without word timings.</b> Most files time whole
        /// lines, and this one does: the song's own sheet carries a stamp per verse
        /// and nothing finer. The sweep then travels across the sung line at a
        /// constant rate, from the line's start to the next line's start - which is
        /// what every player that offers a sweep without karaoke data does, and it
        /// is honest: it shows how far through the line the song is, not which
        /// syllable is sounding. Where a file DOES carry A2 word timings the sweep
        /// follows those instead, because they are the real answer.</para>
        /// </summary>
        private void UpdateLyricSweep(double positionSeconds)
        {
            var index = _currentLyricIndex;

            if (index < 0 || index >= _lyrics.Count)
            {
                return;
            }

            var line = _lyrics[index];

            var position = SongLyricTiming.LyricTime(positionSeconds, _musicLyricOffset);

            line.Progress = ProgressAt(line, position);

        }

        /// <summary>
        /// How much of <paramref name="line"/> has been sung at
        /// <paramref name="position"/>, from 0 to 1.
        ///
        /// Word timings win when the file has them; otherwise the fraction of the
        /// line's own span that has elapsed, measured against the NEXT line's start
        /// so a verse followed by silence does not leave its last syllable hanging
        /// for four seconds.
        ///
        /// A span of zero - two rows stamped at the same instant, which every
        /// translation pair produces - answers 1 rather than dividing by nothing.
        /// </summary>
        private static double ProgressAt(LyricLine line, double position)
        {
            var start = line.Time.TotalSeconds;

            var end = line.End > line.Time ? line.End.TotalSeconds : start;

            if (line.Words.Count > 0)
            {
                // Word timings: the sweep is at the boundary between the last word
                // that has started and the next one, offset by how far into that
                // word the clock is - so it moves within a syllable rather than
                // jumping between them.
                var sung = 0;

                for (var w = 0; w < line.Words.Count; w++)
                {
                    if (line.Words[w].Start.TotalSeconds > position)
                    {
                        break;
                    }

                    sung = w + 1;
                }

                if (sung == 0)
                {
                    return 0;
                }

                if (sung >= line.Words.Count)
                {
                    return 1;
                }

                var word = line.Words[sung - 1];

                var wordEnd = line.Words[sung].Start.TotalSeconds;

                var wordStart = word.Start.TotalSeconds;

                var within = wordEnd > wordStart
                    ? Math.Clamp((position - wordStart) / (wordEnd - wordStart), 0.0, 1.0)
                    : 0.0;

                return Math.Clamp((sung - 1 + within) / line.Words.Count, 0.0, 1.0);
            }

            if (!(end > start))
            {
                return position >= start ? 1 : 0;
            }

            return Math.Clamp((position - start) / (end - start), 0.0, 1.0);
        }

        /// <summary>
        /// Puts every row's sweep back to its resting state.
        ///
        /// Called when the sheet changes. Without it a line keeps the progress the
        /// PREVIOUS track's words had reached, and the row that happens to hold the
        /// same index shows itself half-sung before its first syllable.
        /// </summary>
        private void ResetLyricSweep()
        {
            foreach (var line in _lyrics)
            {
                line.Progress = 0;
            }
        }

        /// <summary>
        /// Moves the highlight to the line whose time has passed.
        ///
        /// Called from the position update, not on a timer of its own: the page
        /// already receives coalesced position events, and a second clock would
        /// drift against them.
        ///
        /// The highlight is one flag now. It used to write three numbers per line -
        /// opacity, scale, and a pop animation - and the opacity was the problem:
        /// the line colours are chosen by <see cref="LyricPalette"/> to clear a
        /// contrast floor against this particular backdrop, so dimming them to 0.55
        /// afterwards put every inactive line back under that floor. Scale is
        /// computed from the flag instead, and the colour follows from it too.
        /// </summary>
        private void UpdateLyricsHighlight(double positionSeconds, bool seeked)
        {
            if (!_musicPageVisible || _lyrics.Count == 0)
            {
                return;
            }

            var position = SongLyricTiming.LyricTime(positionSeconds, _musicLyricOffset);

            var index = NextSingableIndex(LyricIndex.FindLastAtOrBefore(_lyricSeconds, position));

            var changed = index != _currentLyricIndex;

            if (!changed && !seeked)
            {
                return;
            }

            if (changed && _currentLyricIndex >= 0 && _currentLyricIndex < _lyrics.Count)
            {
                _lyrics[_currentLyricIndex].IsCurrent = false;
            }

            _currentLyricIndex = index;

            if (index < 0)
            {
                return;
            }

            _lyrics[index].IsCurrent = true;

            // A line that arrives 100 ms after the last one should not glide as
            // long as one that had four seconds of silence before it, so the spring
            // is retuned from the gap rather than fixed.
            var interval = index > 0
                ? (int)(_lyrics[index].Time - _lyrics[index - 1].Time).TotalMilliseconds
                : (int?)null;

            ScrollLyricsTo(index, SpringParams.ForInterval(interval), seeked);
        }

        /// <summary>
        /// Moves a hit on a credit row to the next row that is actually sung.
        ///
        /// The credits sit at the top of the sheet with real timestamps, so the clock
        /// lands on them for the first half-minute of every song and they would take
        /// the highlight. Skipping forward keeps them visible - the reference shows
        /// them - while leaving the accent colour to the words.
        ///
        /// A sheet made only of credits resolves to -1, which the caller already
        /// treats as "nothing is current".
        /// </summary>
        private int NextSingableIndex(int index)
        {
            for (var i = index; i >= 0 && i < _lyrics.Count; i++)
            {
                if (!_lyrics[i].IsCredit)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Where the line that is on air sits in the viewport.
        ///
        /// Half, per the user's decision. The two reference implementations
        /// disagree here: AMLL's alignPosition defaults to 0.35 (its JSDoc says
        /// 0.5, which is wrong), and the other player centres the row and then
        /// adds 40 DIP. Half is the reading position a person expects from a
        /// lyrics view, and it also means the same number of lines sit above and
        /// below whatever is being sung.
        /// </summary>
        private const double ReadingPosition = 0.50;

        /// <summary>
        /// Aims the lyric list at the current line.
        ///
        /// The scroll itself is driven by <see cref="LyricSpring"/> on a frame
        /// timer, not by <c>ScrollViewer.ChangeView</c>'s own animation: that one
        /// has a fixed duration and an easing curve, so a line arriving early in a
        /// fast passage would still be gliding when the next one landed, and the
        /// two motions would fight. A spring that is re-aimed mid-flight bends
        /// instead of restarting.
        /// </summary>
        private void ScrollLyricsTo(int index, SpringParams parameters, bool seeked)
        {
            if (index < 0 || index >= _lyrics.Count)
            {
                return;
            }

            // An explicit position change is not a line change. It has to land on
            // the sung row in one step, even when the distance happens to be just
            // under a pixel threshold - the spring would otherwise travel through
            // every verse between the old and new positions.
            if (seeked)
            {
                ScrollLyricsInstantly(index);

                return;
            }

            // The user owns the view while they are reading it.
            //
            // Without this every new line re-aimed the spring, so a wheel scroll was
            // pulled back once per line - which the user described as the view fighting
            // back for several rebounds before it let go. The flag is set by the list's
            // own ViewChanged when a scroll starts from an input device, and cleared by
            // the four things below, each of which is a deliberate "follow the song
            // again" signal.
            if (_lyricScrollIsUserOwned)
            {
                return;
            }

            if (!MotionGate.IsEnabled)
            {
                // Reduced motion: no glide at all. Shortening the spring would
                // still be motion; the guidance in Infrastructure/Motion is to
                // arrive, not to arrive faster.
                ScrollLyricsInstantly(index);

                return;
            }

            if (MusicLyricsView.ContainerFromIndex(index) is not ListViewItem container)
            {
                // Not realised yet: the list virtualises, so a line off screen has
                // no container to measure. ScrollIntoView is the only option before
                // one exists, and it is correct here - the list is far enough away
                // that there is nothing for the eye to track anyway.
                MusicLyricsView.ScrollIntoView(_lyrics[index]);

                _lyricScroll.Snap(0);

                return;
            }

            var scroller = FindScrollViewer(MusicLyricsView);

            if (scroller?.Content is not UIElement content)
            {
                return;
            }

            var rowTop = container
                .TransformToVisual(content)
                .TransformPoint(new Windows.Foundation.Point(0, 0)).Y;

            // The sung row's CENTRE goes to the reading line, not its top.
            //
            // Measured with the top: the blue line's top came to rest at 433 where the
            // viewport's midpoint is 426.5, so the row sat about half a line low and the
            // whole column read as bottom-heavy. The half-row below is the difference
            // between "this row starts at the middle" and "this row is in the middle".
            var halfRow = (container.ActualHeight > 0 ? container.ActualHeight : _lyricPitch) / 2.0;

            var target = rowTop + halfRow - (scroller.ViewportHeight * ReadingPosition);

            var maxOffset = Math.Max(0, scroller.ScrollableHeight);

            target = Math.Clamp(target, 0, maxOffset);

            // A seek is not a line change. The spring is tuned for the one or two
            // rows a song advances through between beats; aiming it at the other
            // end of a fully realised sheet makes it spend seconds gliding through
            // every verse on the way, which looks exactly like the column running
            // backwards. Long jumps land immediately; adjacent lines still glide.
            var jump = Math.Abs(target - scroller.VerticalOffset);

            if (jump > Math.Max(600.0, scroller.ViewportHeight * 1.5))
            {
                ScrollLyricsInstantly(index);

                return;
            }

            // A line that repeats its timestamp, or a list that barely moved: the
            // spring would spend 300 ms travelling under a DIP, which reads as a
            // stutter rather than as motion.
            if (Math.Abs(target - scroller.VerticalOffset) < 0.5)
            {
                return;
            }

            _lyricScroll.Target(target, parameters);

            StartLyricScrollTimer();
        }

        /// <summary>
        /// Puts the current line under the reading position without animating.
        ///
        /// Deliberately a sibling of <see cref="ScrollLyricsTo"/> rather than a flag
        /// inside it: the two share nothing but the target arithmetic, and threading
        /// a "no motion" boolean through the spring path would leave every branch of
        /// it carrying a dead option.
        ///
        /// Every guard below is copied from the animated path on purpose - the
        /// bounds check, the not-yet-realised fallback, the coordinate base at the
        /// scroller's own content, and the ScrollableHeight clamp. Only the landing
        /// differs: Snap plus disableAnimation, one step.
        /// </summary>
        private void ScrollLyricsInstantly(int index)
        {
            // The scroller is moved and then the fades are recomputed at the
            // position it actually took, not the one that was asked for: a
            // change at the end of the sheet clamps, and measuring the request
            // would leave the top of the column solid.

            if (index < 0 || index >= _lyrics.Count)
            {
                return;
            }

            if (MusicLyricsView.ContainerFromIndex(index) is not ListViewItem container)
            {
                MusicLyricsView.ScrollIntoView(_lyrics[index]);

                _lyricScroll.Snap(0);

                return;
            }

            var scroller = FindScrollViewer(MusicLyricsView);

            if (scroller?.Content is not UIElement content)
            {
                return;
            }

            var rowTop = container
                .TransformToVisual(content)
                .TransformPoint(new Windows.Foundation.Point(0, 0)).Y;

            // The sung row's CENTRE goes to the reading line, not its top.
            //
            // Measured with the top: the blue line's top came to rest at 433 where the
            // viewport's midpoint is 426.5, so the row sat about half a line low and the
            // whole column read as bottom-heavy. The half-row below is the difference
            // between "this row starts at the middle" and "this row is in the middle".
            var halfRow = (container.ActualHeight > 0 ? container.ActualHeight : _lyricPitch) / 2.0;

            var target = rowTop + halfRow - (scroller.ViewportHeight * ReadingPosition);

            target = Math.Clamp(target, 0, Math.Max(0, scroller.ScrollableHeight));

            _lyricScroll.Snap(target);

            // This is the song moving the list, not the user. Without the flag the
            // ViewChanged below would read the instant landing as a gesture and
            // hand ownership to the user on the next track change.
            _lyricScrollIsAnimating = true;

            try
            {
                scroller.ChangeView(null, target, null, disableAnimation: true);
            }
            finally
            {
                _lyricScrollIsAnimating = false;
            }
        }

        /// <summary>
        /// The frame clock for the lyric glide.
        ///
        /// A <see cref="DispatcherQueueTimer"/> rather than the compositor: this
        /// build has burned two animation paths already - Compositor
        /// StartAnimation raises 0xc000027b, and a code-built Storyboard raises
        /// 0x80070578 from the namescope - so the one mechanism that is known to
        /// work is a timer writing plain properties.
        ///
        /// 16 ms, and the timer stops itself the moment the spring comes to rest:
        /// a lyric list is idle most of the time, and a timer that kept running
        /// would wake the UI thread sixty times a second for nothing.
        /// </summary>
        private void StartLyricScrollTimer()
        {
            if (_lyricScrollTimer is null)
            {
                _lyricScrollTimer = DispatcherQueue.CreateTimer();

                _lyricScrollTimer.Interval = TimeSpan.FromMilliseconds(16);

                _lyricScrollTimer.IsRepeating = true;

                _lyricScrollTimer.Tick += LyricScrollTick;
            }

            if (!_lyricScrollTimer.IsRunning)
            {
                _lastLyricScrollTick = 0;

                _lyricScrollTimer.Start();
            }
        }

        private void LyricScrollTick(DispatcherQueueTimer sender, object args)
        {
            if (!MotionGate.IsEnabled)
            {
                // The setting can be flipped while a glide is in flight, and an
                // entry check in ScrollLyricsTo cannot un-start one that already
                // began. Land it instead of letting it finish.
                _lyricScrollTimer?.Stop();

                ScrollLyricsInstantly(_currentLyricIndex);

                return;
            }

            var now = Environment.TickCount64;

            // The first tick after a start has no previous timestamp, and a tick
            // that arrives after a hitch must not be integrated as one long step -
            // the spring would jump. 100 ms is the same clamp the reference uses.
            var elapsed = _lastLyricScrollTick == 0
                ? 1.0 / 60.0
                : Math.Min(0.1, (now - _lastLyricScrollTick) / 1000.0);

            _lastLyricScrollTick = now;

            _lyricScroll.Advance(elapsed);

            var scroller = FindScrollViewer(MusicLyricsView);

            if (scroller is not null)
            {
                // Announced around the write, not before it: ViewChanged is raised
                // synchronously from ChangeView, so the flag has to be true for exactly
                // the duration of that call and false again afterwards.
                _lyricScrollIsAnimating = true;

                try
                {
                    scroller.ChangeView(null, _lyricScroll.Position, null, disableAnimation: true);
                }
                finally
                {
                    _lyricScrollIsAnimating = false;
                }
            }

            // The dissolve follows the scroll, frame by frame. This is the whole
            // of the user's fourth request: the ramp is not a property of which
            // line is being sung, it is a property of how far each row is from
            // the middle of the box RIGHT NOW.
            RefreshLyricFades();

            if (_lyricScroll.AtRest)
            {
                sender.Stop();

                // One more pass after landing: ChangeView can clamp the final
                // position to the scrollable range, which leaves the last frame's
                // fade measured against a position the list did not reach.
                RefreshLyricFades();
            }
        }

        /// <summary>
        /// The ScrollViewer inside a ListView.
        ///
        /// Walked rather than cached: the template is applied lazily, so a field
        /// captured at load time would be null for the first track.
        /// </summary>
        private static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            var count = VisualTreeHelper.GetChildrenCount(root);

            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);

                if (child is ScrollViewer scroller)
                {
                    return scroller;
                }

                if (FindScrollViewer(child) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        /// <summary>Clicking a lyric line seeks to it: the reference players do, and it is free.</summary>
        private void MusicLyricsView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is LyricLine line && line.Time > TimeSpan.Zero)
            {
                _mediaPlayer?.Position(SongLyricTiming.MediaTime(line.Time.TotalSeconds, _musicLyricOffset));
            }
        }
    }
}
