using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Media.Animation;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Infrastructure.Motion;
using mpv_winui.Domains.Playback.Audio;
using System;
using System.Collections.Generic;
using System.Linq;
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
        /// <summary>True while the music page is the visible surface.</summary>
        private bool _musicPageVisible;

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

        /// <summary>How many rows each suggestion slice shows.</summary>
        private const int SuggestionCount = 4;

        /// <summary>
        /// Decides which page the current track belongs on and shows it.
        ///
        /// Called from the same place the video/library switch happens, so the
        /// three surfaces cannot disagree about what is up.
        /// </summary>
        private async void ShowMusicPageFor(string? path)
        {
            var isAudio = MediaKinds.IsAudio(path);

            if (!isAudio)
            {
                MusicHost.Visibility = Visibility.Collapsed;

                _musicPageVisible = false;

                PlayerControl.IsAudioOnly = false;

                return;
            }

            MusicHost.Visibility = Visibility.Visible;

            _musicPageVisible = true;

            // The bar keeps its whole control set: PiP and full screen act on the
            // window, not on a picture, so a song leaves them meaningful. What
            // this flag changes is which pages the panel offers, not which
            // buttons the bar draws.
            PlayerControl.IsAudioOnly = true;

            LibraryHost.Visibility = Visibility.Collapsed;

            // Kept because the artwork has to be asked for BY PATH.
            //
            // TryGetCoverArt reads mpv's own `path` property, and this method runs
            // from start-file - after the load was accepted but before mpv has
            // published the file. Asking by path is what the library grid already
            // does for exactly the same reason.
            _musicPath = path;

            ApplyMusicMetadata();

            _lyrics = await LyricsLoader.LoadAsync(path, MusicTitle.Text);

            ApplyLyrics(_lyrics);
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

            var title = TagOr(tags, "title", string.Empty);
            var artist = TagOr(tags, "artist", string.Empty);
            var album = TagOr(tags, "album", string.Empty);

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

            // Empty rather than the folder name: "track01.flac" is not an album,
            // and the line collapses when there is nothing to say.
            MusicAlbum.Text = album;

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

                if (native is null)
                {
                    return tags;
                }

                foreach (var pair in native)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Value))
                    {
                        tags[pair.Key] = pair.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "music: reading media tags failed");
            }

            return tags;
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
            MusicPageWash.Fill = (Brush)Application.Current.Resources["MpvMusicPageBrush"];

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
        private BackdropGradient CurrentGradient() =>
            MusicBackdropGradient.For(
                _palette.Accent,
                _palette.Second,
                LyricPalette.Luminance(PackColor(ThemeColor("MpvMusicPageBrush"))) < LyricPalette.NeutralCrossover);

        /// <summary>
        /// The colour of a theme brush by key.
        ///
        /// Falls back to transparent when the key is missing rather than throwing: a resource rename
        /// should make the wash neutral, not take the music page down.
        /// </summary>
        private static Windows.UI.Color ThemeColor(string key)
        {
            if (Application.Current.Resources.TryGetValue(key, out var value)
                && value is SolidColorBrush brush)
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

            MusicArtwork.Visibility = Visibility.Collapsed;

            MusicArtworkAlt.Visibility = Visibility.Collapsed;

            MusicArtwork.Source = null;

            MusicArtworkAlt.Source = null;

            MusicArtworkFallbackIcon.Visibility = Visibility.Visible;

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


                if (!got || stream is null)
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
                _palette = await ArtworkPalette.FromStreamAsync(stream);

                ApplyPalette();

                var bitmap = new BitmapImage();

                stream.Seek(0);

                await bitmap.SetSourceAsync(stream);

                var incoming = _artworkOnAlt ? MusicArtworkAlt : MusicArtwork;

                var outgoing = _artworkOnAlt ? MusicArtwork : MusicArtworkAlt;

                incoming.Source = bitmap;

                incoming.Visibility = Visibility.Visible;

                _artworkOnAlt = !_artworkOnAlt;

                MusicArtworkFallbackIcon.Visibility = Visibility.Collapsed;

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
            var layout = MusicStageLayout.Compute(width, height, WindowHeight());

            if (layout == StageLayout.Empty)
            {
                return;
            }

            MusicSleeve.Width = layout.CoverSide;

            MusicSleeve.Height = layout.CoverSide;

            MusicReading.Width = layout.ReadingWidth;

            MusicStage.ColumnSpacing = layout.Gap;

        }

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

            return MusicHost.ActualHeight;
        }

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

            MusicPageWash.Fill = (Brush)Application.Current.Resources["MpvMusicPageBrush"];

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

            var primary = ArtworkPalette.Brush(LyricPalette.Strongest(wall));

            var quiet = ArtworkPalette.Brush(LyricPalette.Inactive(wall));

            MusicTitle.Foreground = primary;

            MusicAlbum.Foreground = quiet;

            MusicArtist.Foreground = quiet;

            MusicUpNextHeading.Foreground = quiet;

            MusicAlbumMoreHeading.Foreground = quiet;

            // The four roles that used to keep a framework brush.
            //
            // TextFillColorSecondaryBrush and TextFillColorTertiaryBrush are solved
            // against the app's own grey surface, and this page is not that surface:
            // composited over the gradient's worst stop they measure 3.88 and 2.59:1
            // in the light theme. Two of these are plain text blocks and go through
            // the same solver as the rest of the page; the other two live inside data
            // templates and are reached by walking the realised rows, because the
            // template binds nothing a brush could be pushed into.
            MusicLyricsEmpty.Foreground = quiet;

            MusicUpNextEmpty.Foreground = quiet;

            ApplyTemplateCaptions(quiet);

            if (_lyrics.Count == 0)
            {
                return;
            }

            var current = ArtworkPalette.Brush(LyricPalette.Active(wall, _palette.Accent));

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
            MusicLyricsFadeTop.Visibility = Visibility.Collapsed;

            MusicLyricsFadeBottom.Visibility = Visibility.Collapsed;
        }

        /// <summary>
        /// Tells every lyric line how far it is from the reading position.
        ///
        /// O(n) once per line change - not per position tick, which is what the old
        /// linear scan cost. The whole sheet is rewritten rather than the two rows
        /// that changed, because a distance is relative to the current line: moving
        /// the highlight changes every row's value.
        ///
        /// Nothing current yet means -1 for all of them, which
        /// <see cref="LyricLine.FadeOpacity"/> reads as "no fade": before the first
        /// timestamp there is no reading position to be far from.
        /// </summary>
        private void RefreshLyricDistances(int current)
        {
            for (var i = 0; i < _lyrics.Count; i++)
            {
                _lyrics[i].SetDistanceFromCurrent(current < 0 ? -1 : Math.Abs(i - current));
            }
        }

        /// <summary>
        /// Paints the duration captions inside the two suggestion templates.
        ///
        /// These are the two text roles the solver could not reach by name: they are
        /// DataTemplate children, so there is no field to assign and no named element
        /// to look up. The container is walked instead, on the realised rows only -
        /// which is correct, because an unrealised row is not on screen to be read.
        ///
        /// Called from <see cref="ApplyLyricColors"/>, which runs on a cover change
        /// and on a theme change. A row that scrolls into view later would carry the
        /// template's own brush until the next of those; these lists are capped at
        /// 220 DIP and hold a handful of rows, so the window is small.
        /// </summary>
        private void ApplyTemplateCaptions(Brush brush)
        {
            PaintTemplateCaptions(MusicUpNextView, brush);

            PaintTemplateCaptions(MusicAlbumMoreView, brush);
        }

        private static void PaintTemplateCaptions(ListView list, Brush brush)
        {
            if (list.Visibility != Visibility.Visible)
            {
                return;
            }

            for (var i = 0; i < list.Items.Count; i++)
            {
                if (list.ContainerFromIndex(i) is not DependencyObject row)
                {
                    continue;
                }

                foreach (var text in Descendants(row).OfType<TextBlock>())
                {
                    // The title is the first column and keeps the page's own colour;
                    // only the trailing caption is dimmed. They are told apart by the
                    // grid column the template placed them in.
                    if (Grid.GetColumn(text) == 1)
                    {
                        text.Foreground = brush;
                    }
                }
            }
        }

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
            _lyricSeconds = new double[lines.Count];

            for (var i = 0; i < lines.Count; i++)
            {
                _lyricSeconds[i] = lines[i].Time.TotalSeconds;
            }

            MusicLyricsView.ItemsSource = null;

            if (lines.Count == 0)
            {
                MusicLyricsView.Visibility = Visibility.Collapsed;

                ShowMusicSuggestions();

                return;
            }

            MusicSuggestPanel.Visibility = Visibility.Collapsed;

            MusicLyricsEmpty.Visibility = Visibility.Collapsed;

            MusicLyricsView.Visibility = Visibility.Visible;

            MusicLyricsView.ItemsSource = lines;

            // Colours have to be (re)applied here, not only from UpdateArtwork.
            //
            // The cover arrives first: it is read from the file path, while the
            // lyrics come from a second pass over the disk. Whoever finishes last
            // has to paint, and the earlier caller sees an empty list and leaves.
            ApplyLyricColors();
        }

        /// <summary>
        /// Redraws the suggestion slices after the queue moved.
        ///
        /// Called from the playlist diff, which fires two to six times a second
        /// while a track is on air, so the two cheap cases leave immediately: the
        /// page is not up, or it is up showing lyrics, which own the column.
        /// </summary>
        private void RefreshMusicSuggestions()
        {
            if (!_musicPageVisible || _lyrics.Count > 0)
            {
                return;
            }

            ShowMusicSuggestions();
        }

        /// <summary>
        /// Fills the reading column when there is no lyric file to read.
        ///
        /// The reference players never leave that space empty, and the two things
        /// they put in it are the two things a listener asks at that moment: what
        /// plays next, and what else is on this record. Both slices are read from
        /// the same sources the rest of the page already trusts - the queue from
        /// mpv playlist, the album from the library filter the album page uses -
        /// so neither can drift from the surface that owns it.
        ///
        /// Called from ApplyLyrics (a track with no words) and from the playlist
        /// diff (the queue changed under us while the page is up).
        /// </summary>
        private void ShowMusicSuggestions()
        {
            var lang = AppContext.AppLang;

            var upNext = new List<PlaylistItem>();

            var currentIndex = -1;

            for (var i = 0; i < _allPlaylistItems.Count; i++)
            {
                if (_allPlaylistItems[i].IsCurrent)
                {
                    currentIndex = i;

                    break;
                }
            }

            // No current row means mpv has not told us yet; the head of the
            // list is then the honest answer rather than nothing at all.
            var start = currentIndex < 0 ? 0 : currentIndex + 1;

            for (var i = start; i < _allPlaylistItems.Count && upNext.Count < SuggestionCount; i++)
            {
                upNext.Add(_allPlaylistItems[i]);
            }

            var album = SameAlbumTracks();

            if (upNext.Count == 0 && album.Count == 0)
            {
                MusicSuggestPanel.Visibility = Visibility.Collapsed;

                MusicLyricsEmpty.Text = lang.MusicNoLyrics;

                MusicLyricsEmpty.Visibility = Visibility.Visible;

                return;
            }

            MusicLyricsEmpty.Visibility = Visibility.Collapsed;

            MusicUpNextHeading.Text = lang.MusicUpNext;

            MusicUpNextView.ItemsSource = upNext;

            // The heading stays even when the queue ended here: a caption with no
            // heading above it reads as a stray line, and "nothing queued" is an
            // answer to the question the heading asks.
            MusicUpNextEmpty.Text = lang.MusicUpNextEmpty;

            MusicUpNextEmpty.Visibility = upNext.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            MusicUpNextView.Visibility = upNext.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            MusicAlbumMoreHeading.Text = lang.MusicAlbumMore;

            MusicAlbumMoreView.ItemsSource = album;

            MusicAlbumMoreHeading.Visibility = album.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            MusicAlbumMoreView.Visibility = album.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            MusicSuggestPanel.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// The rest of the current track album, by the same key the album page
        /// groups on.
        ///
        /// An empty album tag is a REAL bucket in this app ("unknown album"), so
        /// the comparison uses the same substitution the grid and the album page
        /// use - a track with no tag must find its own kind, not nothing.
        /// </summary>
        /// <returns>The tracks, capped, never including the one on air.</returns>
        private List<LibraryEntry> SameAlbumTracks()
        {
            var lang = AppContext.AppLang;

            var path = _mediaPlayer?.GetCurrentPath();

            if (string.IsNullOrEmpty(path))
            {
                return [];
            }

            var current = _libraryAll.FirstOrDefault(
                entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));

            if (current is null)
            {
                return [];
            }

            var album = string.IsNullOrWhiteSpace(current.Album) ? lang.LibraryUnknownAlbum : current.Album;

            return _libraryAll
                .Where(entry => MediaKinds.IsAudio(entry.Path))
                .Where(entry => !string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase))
                .Where(entry => string.Equals(
                    string.IsNullOrWhiteSpace(entry.Album) ? lang.LibraryUnknownAlbum : entry.Album,
                    album,
                    StringComparison.CurrentCultureIgnoreCase))
                .OrderBy(entry => entry.Title, StringComparer.CurrentCultureIgnoreCase)
                .Take(SuggestionCount)
                .ToList();
        }

        /// <summary>Opens a queued track by its mpv playlist index, as the queue panel does.</summary>
        private void MusicUpNextView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is PlaylistItem item)
            {
                _mediaPlayer?.PlaylistPlayIndex(item.Index);
            }
        }

        /// <summary>Opens a same-album track through the one path a card click uses.</summary>
        private void MusicAlbumMoreView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is LibraryEntry entry)
            {
                PlayLibraryEntry(entry);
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
        private void UpdateLyricsHighlight(double positionSeconds)
        {
            if (!_musicPageVisible || _lyrics.Count == 0)
            {
                return;
            }

            // The sync slider is one number for two symptoms: mpv's position is
            // the file's own clock, so a positive audio delay makes the sound
            // arrive later while the words stay on their timestamps - which is
            // exactly a lyric offset of the same size, with the opposite sign.
            // Subtracting here makes the words wait with the audio.
            var position = positionSeconds - AppContext.AppSetting.AudioDelay;

            var index = NextSingableIndex(LyricIndex.FindLastAtOrBefore(_lyricSeconds, position));

            if (index == _currentLyricIndex)
            {
                return;
            }

            if (_currentLyricIndex >= 0 && _currentLyricIndex < _lyrics.Count)
            {
                _lyrics[_currentLyricIndex].IsCurrent = false;
            }

            _currentLyricIndex = index;

            RefreshLyricDistances(index);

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

            ScrollLyricsTo(index, SpringParams.ForInterval(interval));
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
        private void ScrollLyricsTo(int index, SpringParams parameters)
        {
            if (index < 0 || index >= _lyrics.Count)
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

            var target = rowTop - (scroller.ViewportHeight * ReadingPosition);

            var maxOffset = Math.Max(0, scroller.ScrollableHeight);

            target = Math.Clamp(target, 0, maxOffset);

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

            var target = rowTop - (scroller.ViewportHeight * ReadingPosition);

            target = Math.Clamp(target, 0, Math.Max(0, scroller.ScrollableHeight));

            _lyricScroll.Snap(target);

            scroller.ChangeView(null, target, null, disableAnimation: true);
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
                scroller.ChangeView(null, _lyricScroll.Position, null, disableAnimation: true);
            }

            if (_lyricScroll.AtRest)
            {
                sender.Stop();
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
                _mediaPlayer?.Position(line.Time.TotalSeconds);
            }
        }
    }
}
