using mpv_winui.Domains.Playback;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// One syllable of a line, when the file carries word timings.
    /// </summary>
    /// <remarks>
    /// Absolute start and end, not start and duration: every format that carries
    /// word timing writes the pair, and a duration only has to be turned back into
    /// an end time before it can be drawn anyway.
    ///
    /// Nothing reads this yet. It exists because the parsers below already produce
    /// it, and a lyric model without word timings would have to be reshaped the day
    /// the highlight starts sweeping instead of stepping.
    /// </remarks>
    public readonly record struct LyricWord(string Text, TimeSpan Start, TimeSpan End);

    /// <summary>
    /// One line of lyrics, as the music page renders it.
    /// </summary>
    /// <remarks>
    /// A plain model rather than a record: the ListView binds Foreground and Scale
    /// through x:Bind in OneWay mode so the "current line" highlight can move
    /// without rebuilding the list, and x:Bind OneWay needs INotifyPropertyChanged.
    ///
    /// There is no Opacity here on purpose. The colours come from
    /// <see cref="Audio.LyricPalette"/>, which picks them to sit just above a
    /// contrast floor against the blurred wall; multiplying them by 0.55 afterwards
    /// would put the inactive lines straight back under that floor, which is the
    /// defect this page had. The second cue is size, not brightness.
    /// </remarks>
    public sealed class LyricLine : System.ComponentModel.INotifyPropertyChanged
    {
        private Microsoft.UI.Xaml.Media.Brush? _activeForeground;

        private Microsoft.UI.Xaml.Media.Brush? _inactiveForeground;

        private bool _isCurrent;

        public LyricLine(string text, TimeSpan time, TimeSpan end = default, string? translation = null)
        {
            Text = text;
            Time = time;
            End = end < time ? time : end;
            Translation = translation;
            Words = [];
        }

        /// <summary>The line's own text.</summary>
        public string Text { get; }

        /// <summary>When this line starts. <see cref="TimeSpan.Zero"/> for an untimed file.</summary>
        public TimeSpan Time { get; }
        internal bool HasTiming { get; init; } = true;

        /// <summary>
        /// When the line stops being sung: the next line's start when the file does
        /// not say, so a highlight sweep always has a finite span to cross.
        /// </summary>
        public TimeSpan End { get; internal set; }

        /// <summary>
        /// The translated line, when the file pairs one with the original.
        ///
        /// Empty rather than null so a binding to it costs nothing when unused, and
        /// so "no translation" is one comparison instead of two.
        /// </summary>
        public string? Translation { get; internal set; }

        /// <summary>Word timings for this line; empty when the file is line-timed.</summary>
        public IReadOnlyList<LyricWord> Words { get; internal set; }

        /// <summary>
        /// True for a credit row - "词：…", "曲：…" - which is shown but never
        /// highlighted.
        ///
        /// The page's highlight follows the clock, so without this the opening of a
        /// song lights up "作曲：米津玄師" in the accent colour while the first verse
        /// sits dimmed around it. A credit is metadata that happens to have a
        /// timestamp; it is not a line to sing.
        /// </summary>
        public bool IsCredit { get; internal init; }

        /// <summary>
        /// Whether this line carries a translation, as something a template can
        /// bind to.
        ///
        /// Bound OneTime on purpose: a translation is set by the parser before the
        /// line ever reaches the list, so there is nothing to notify.
        /// </summary>
        public Microsoft.UI.Xaml.Visibility TranslationVisibility =>
            string.IsNullOrEmpty(Translation)
                ? Microsoft.UI.Xaml.Visibility.Collapsed
                : Microsoft.UI.Xaml.Visibility.Visible;

        /// <summary>
        /// The colour of the line being sung, resolved from the page's own backdrop
        /// rather than from a theme brush. See <see cref="Audio.LyricPalette"/>.
        ///
        /// A Brush rather than a Color because the template binds Foreground, and one
        /// brush shared by every line is one object rather than a converter call per
        /// frame.
        /// </summary>
        public Microsoft.UI.Xaml.Media.Brush? ActiveForeground
        {
            get => _activeForeground;
            set
            {
                if (ReferenceEquals(_activeForeground, value))
                {
                    return;
                }

                _activeForeground = value;

                // Only the current line reads this one, so a repaint is only owed
                // when this line is the current one. The sweep reads it too: the
                // sung portion of the playing line is drawn in this same accent.
                if (_isCurrent)
                {
                    Raise(nameof(Foreground));

                    Raise(nameof(AccentForeground));
                }
            }
        }

        /// <summary>The colour of every line that is not being sung.</summary>
        public Microsoft.UI.Xaml.Media.Brush? InactiveForeground
        {
            get => _inactiveForeground;
            set
            {
                if (ReferenceEquals(_inactiveForeground, value))
                {
                    return;
                }

                _inactiveForeground = value;

                if (!_isCurrent)
                {
                    Raise(nameof(Foreground));

                    Raise(nameof(TranslationForeground));
                }
            }
        }

        /// <summary>
        /// What the template actually binds. A computed value rather than two
        /// competing templates: the list is one item template, and swapping
        /// templates on every line change would rebuild the row.
        /// </summary>
        public Microsoft.UI.Xaml.Media.Brush? Foreground => _inactiveForeground;

        /// <summary>
        /// Why <see cref="Foreground"/> ignores the sung flag.
        ///
        /// It used to answer the accent colour on the current line, so the not-yet-sung
        /// text was ALREADY blue and the accent overlay then painted blue over blue. The
        /// clip was advancing the whole time - logged at 1.0 to 121.7 DIP over two
        /// seconds - and the screen did not change, because the layer underneath was
        /// already the colour being drawn on top of it. That is the whole of "the
        /// per-character colour never works, except once".
        ///
        /// The base is now the quiet colour everywhere, and the accent appears only
        /// where the overlay has been unclipped.
        /// </summary>

        /// <summary>
        /// How visible this row is where it sits in the column, 1 being untouched.
        ///
        /// <para>The dissolve at the column's ends is a fade of the row, not a colour
        /// over it. Two painted masks were built and measured and both were rejected:
        /// the field behind the text is a two-corner DIAGONAL gradient, so a
        /// single-colour vertical mask differs from the wall at every point except one
        /// and shows as a band with a hard edge. Sampled: the top band read
        /// (255, 238, 226) where the field under it read (245, 237, 233).</para>
        ///
        /// <para>A row nearer the middle than either band stays 1.0 and is never
        /// touched, so the line being read is never dimmed.</para>
        /// </summary>
        public double Opacity
        {
            get => _opacity;
            set
            {
                var clamped = value < 0.0 ? 0.0 : value > 1.0 ? 1.0 : value;

                // A quarter of a percent is below the eye's threshold on a text edge,
                // so the notification is skipped rather than spent every frame.
                if (Math.Abs(_opacity - clamped) < 0.004)
                {
                    return;
                }

                _opacity = clamped;

                Raise(nameof(Opacity));
            }
        }

        private double _opacity = 1.0;

        /// <summary>
        /// True on the line whose time has passed. The one flag the highlight
        /// writes; the colour follows from it.
        /// </summary>
        /// <summary>
        /// What the translation line is drawn in: the quiet colour, always.
        ///
        /// <para><b>Never the accent.</b> The highlight says which line is being sung,
        /// and the translation is not sung - it is there to be read alongside the line
        /// that is. Colouring it too doubles the highlighted block and makes the pair
        /// read as two sung lines. The user's rule, and it is the one that stands:
        /// the Chinese line is not colour-changed.</para>
        ///
        /// <para>It was briefly made to follow the accent, on the reading that "the
        /// translation and the lyric should match colours" meant "turn blue together".
        /// That reading was wrong. What they match is the NON-accent colour, which is
        /// what <see cref="_inactiveForeground"/> already is on every row.</para>
        /// </summary>
        public Microsoft.UI.Xaml.Media.Brush? TranslationForeground => _inactiveForeground;

        public bool IsCurrent
        {
            get => _isCurrent;
            set
            {
                if (_isCurrent == value)
                {
                    return;
                }

                _isCurrent = value;
                Raise(nameof(CurrentStatus));

                // Foreground does not depend on this flag any more - the base colour is
                // the quiet one on every line - so what is announced is the overlay,
                // which is the only thing that differs.
                Raise(nameof(AccentForeground));

                // Weight carries the sung cue too, so it changes with this flag -
                // and the translation follows it.
                Raise(nameof(Weight));

                Raise(nameof(TranslationWeight));

                Raise(nameof(SweepFraction));

                Raise(nameof(AccentVisibility));
            }
        }

        public string CurrentStatus => _isCurrent ? AppContext.AppLang.MusicLyricCurrent : string.Empty;

        /// <summary>
        /// How much of this line has been sung, from 0 to 1, for the karaoke sweep.
        ///
        /// <para><b>Written by the clock, not by the row.</b> The page sets it every
        /// frame from the play position and this line's own span, and only ever on
        /// the line being sung: a line already finished is 1, a line not yet reached
        /// is 0, and neither needs touching again.</para>
        ///
        /// <para>A number in the model rather than a converter, because the XAML side
        /// needs it as a WIDTH and a width is a function of the rendered text - which
        /// lives in the template and is not measurable from here.</para>
        /// </summary>
        public double Progress
        {
            get => _progress;
            internal set
            {
                var clamped = value < 0 ? 0 : value > 1 ? 1 : value;

                // A thousandth of a line is below one pixel on any line, so the
                // notification is skipped rather than spent.
                if (Math.Abs(_progress - clamped) < 0.0005)
                {
                    return;
                }

                _progress = clamped;

                Raise(nameof(SweepFraction));

                Raise(nameof(AccentVisibility));
            }
        }

        /// <summary>
        /// The width the "already sung" layer is clipped to, in the row's own
        /// coordinates.
        ///
        /// <para>Generous at the ends: nothing sung yet is 0, a finished line is
        /// <see cref="Unclipped"/> so the accent covers all of it. The clip box in
        /// the template is the row's own rectangle, so an over-wide number is capped
        /// by the layout rather than by this property.</para>
        ///
        /// <para>Deliberately not bound to the row's measured width: a clipping box
        /// that is also a layout participant creates a measure cycle, and the sweep
        /// only ever needs "at least as wide as the text".</para>
        /// </summary>
        /// <summary>
        /// The clip rectangle for the swept layer: full height, and as wide as the
        /// sung fraction asks for.
        ///
        /// <para>A <c>Rect</c> rather than a bare number because
        /// <c>RectangleGeometry.Rect</c> is what the template binds, and a Rect is
        /// one notification instead of two. Width only - the height stays
        /// <see cref="Unclipped"/> so the clip never cuts a wrapped line's descenders
        /// or its second row.</para>
        ///
        /// <para>An over-wide clip is harmless: the clip is applied inside the row,
        /// so it can never paint outside the row's own rectangle. That is why this
        /// does not need to know the row's measured width.</para>
        /// </summary>


        private double _progress;

        /// <summary>
        /// The line's text, unchanged, for a single Run.
        ///
        /// <para><b>Why the line is no longer split.</b> The karaoke sweep used to cut
        /// the text into a sung half and an unsung half and bind them to two Runs. The
        /// WHITESPACE BETWEEN those two Run elements in the XAML is itself text, so the
        /// layout grew a space at the boundary - measured on screen, a Japanese line
        /// opened a gap in the middle of a word as the sweep passed through it. Two
        /// strings cannot be concatenated without deciding what belongs between them,
        /// so the text stays whole and the sweep is drawn over it instead.</para>
        /// </summary>
        public string LineText => Text;

        /// <summary>
        /// Whether the accent overlay is drawn on this row at all.
        ///
        /// <para>Only the line being sung has one, and only while it is part-sung: a
        /// finished line would be covered by the accent exactly, and every other line
        /// is grey with nothing over it. So most rows in the column are one TextBlock
        /// and one collapsed sibling.</para>
        /// </summary>
        public Microsoft.UI.Xaml.Visibility AccentVisibility =>
            _isCurrent && _progress > 0.0
                ? Microsoft.UI.Xaml.Visibility.Visible
                : Microsoft.UI.Xaml.Visibility.Collapsed;

        /// <summary>
        /// How much of the line the accent has covered, 0 to 1.
        ///
        /// <para>Read by the page, not by a binding: the overlay's clip is an
        /// absolute-pixel rectangle and its width is <c>this × the row's own
        /// width</c>, which only the page can measure. See
        /// <c>PaintLyricSweep</c>, which does it on the ONE realised row that is
        /// being sung - one lookup per frame, not a walk of the column.</para>
        /// </summary>
        public double SweepFraction => _isCurrent ? _progress : 0.0;

        /// <summary>The accent the sung part of the line takes.</summary>
        public Microsoft.UI.Xaml.Media.Brush? AccentForeground => _activeForeground;

        /// <summary>
        /// The row's weight: Normal on every row, sung or not.
        ///
        /// <para><b>It does not change.</b> Weight was tried as a second cue for the
        /// sung line, on the observation that four of the seven reference players mark
        /// the playing line with weight. On this page it read as the FOCUSED row
        /// bolding, because the sung line is the row the reading position sits on - so
        /// scrolling to a line made it look like focus had thickened it. The user asked
        /// for it to stop, and the accent colour already marks the sung line.</para>
        ///
        /// <para>Checked for other bold sources, since "focus bolds" has to be true of
        /// nothing: the row's own ControlTemplate is a bare ContentPresenter with no
        /// VisualStates; WinUI's ListViewItem template sets background, foreground and
        /// a reveal border per state but never a FontWeight; and no other FontWeight is
        /// set anywhere on the lyric path. This property and
        /// <see cref="TranslationWeight"/> are the only two inputs to the type's weight,
        /// and both are constant.</para>
        /// </summary>
        public Windows.UI.Text.FontWeight Weight => Microsoft.UI.Text.FontWeights.Normal;

        /// <summary>
        /// The translation's weight: always the same as the line it translates, which
        /// is now a constant.
        ///
        /// <para>It had NO weight binding at all, so it fell back to Regular while the
        /// Japanese line beside it took Light - and because the translation is the
        /// Chinese line, the report was "the Chinese font is still bold". The two are
        /// one sentence in two languages and must not differ in density.</para>
        /// </summary>
        public Windows.UI.Text.FontWeight TranslationWeight => Weight;

        /// <summary>
        /// Point size for this row, set from the page when the window's type scale
        /// changes.
        ///
        /// <para>A model property rather than a <c>{StaticResource}</c> in the template:
        /// a static resource resolves once, when the row is realised, so a resize would
        /// leave every built row at its old size. Bound OneWay, this re-renders.</para>
        /// </summary>
        public double FontSize
        {
            get => _fontSize;
            internal set
            {
                if (Math.Abs(_fontSize - value) < 0.01)
                {
                    return;
                }

                _fontSize = value;

                Raise(nameof(FontSize));
            }
        }

        /// <summary>
        /// Point size for the translation, which carries its own so the two can differ.
        /// </summary>
        public double TranslationFontSize
        {
            get => _translationFontSize;
            internal set
            {
                if (Math.Abs(_translationFontSize - value) < 0.01)
                {
                    return;
                }

                _translationFontSize = value;

                Raise(nameof(TranslationFontSize));
            }
        }

        private double _fontSize = 22;

        private double _translationFontSize = 22;

        public const double CurrentScale = 1.0;

        /// <summary>
        /// What the template binds for scale. 1.06 on the current line, 1.0 on the
        /// ones around it - a small lift, because the colour already marks the line
        /// and a large scale on a proportional list reflows every row.
        /// </summary>
        public double Scale => CurrentScale;

        /// <summary>
        /// How visible this line is where it currently sits in the column.
        ///
        /// <para><b>This is a function of POSITION, not of musical distance.</b>
        /// It used to be written by the highlight - one opacity per line, recomputed
        /// when the song moved to another line - which meant the column's ends did
        /// not dissolve while the sheet scrolled, only when a line changed. The user
        /// asked for the opposite in as many words: "the fade must change
        /// continuously with the scroll position, not only when the playing line
        /// changes".</para>
        ///
        /// <para>So the page measures each row's offset from the column's own
        /// middle - the line the reader is looking at is wherever the list has
        /// scrolled to, which is not the same thing as which line is being sung -
        /// and writes an alpha from that. The scroll timer already runs every 16 ms
        /// during a glide, which is where it is written from.</para>
        ///
        /// <para>The value is 1.0 when nothing has measured this line yet, so a row
        /// that has just been realised draws solid for one frame instead of
        /// blinking in from zero.</para>
        /// </summary>
        public double FadeOpacity => _fade;



        /// <summary>
        /// Smoothstep: eases in and out of the ramp so neither end has a visible
        /// crease where the values begin or stop changing.
        /// </summary>
        private static double Smooth(double value)
        {
            var t = Math.Clamp(value, 0.0, 1.0);

            return t * t * (3.0 - (2.0 * t));
        }

        /// <summary>How much of a row's opacity the top ramp may take away.</summary>
        /// <remarks>0.82 rather than 1.0: a line at zero cannot be seen to scroll
        /// to, and the reference keeps its faintest row faintly visible. Lowered from
        /// 0.88 because the top ramp now starts at the column's own edge, where a row
        /// is close enough to read.</remarks>
        private const double SharpTopDepth = 0.82;

        /// <summary>How much of a row's opacity the bottom ramp may take away.</summary>
        /// <remarks>0.55, so the bottom of the column settles at 0.45 rather than
        /// disappearing. "Softer than the top" is the whole request, and the bottom of
        /// a lyric column is where the next line is about to arrive.</remarks>
        private const double SoftBottomDepth = 0.55;

        /// <summary>
        /// How far from each edge the ramp reaches, as a fraction of the box.
        ///
        /// <para>0.22 at the top means the top fifth of the column is dissolving, and
        /// 0.34 at the bottom means the bottom third is - a longer, softer shoulder,
        /// which is the asymmetry the reference has.</para>
        ///
        /// <para>Fractions rather than rows: a column four rows tall and one fourteen
        /// rows tall then dissolve over the same part of their own height, instead of
        /// the short one dissolving over its whole self.</para>
        /// </summary>
        private const double TopReach = 0.22;

        private const double BottomReach = 0.34;

        /// <summary>
        /// Sets the opacity from where the row sits in the column, 0 at the top edge
        /// and 1 at the bottom.
        ///
        /// <para>The ramps start at the edges rather than at a reading line in the
        /// middle: the middle of the box is where the eye is, so a ramp that began
        /// there would dissolve the row being read.</para>
        ///
        /// <para>Called every frame from the glide, and once at rest, so the dissolve
        /// follows the scroll continuously rather than stepping when the sung line
        /// changes - which is the fourth thing the user asked for.</para>
        /// </summary>
        public void SetFadeAtFraction(double at)
        {
            if (double.IsNaN(at))
            {
                return;
            }

            // Above the box the top ramp is already at full depth; below it, the
            // bottom one. Both clamps are what make a row scrolled out of view stay
            // at its end value rather than coming back.
            var fromTop = Math.Clamp(at / TopReach, 0.0, 1.0);

            var fromBottom = Math.Clamp((1.0 - at) / BottomReach, 0.0, 1.0);

            // Whichever edge is nearer decides: a row in the top fifth is dissolved by
            // the top ramp, one in the bottom third by the bottom ramp, and a row
            // between them is fully opaque because both ramps are still at 1.
            var top = 1.0 - (SharpTopDepth * (1.0 - Smooth(fromTop)));

            var bottom = 1.0 - (SoftBottomDepth * (1.0 - Smooth(fromBottom)));

            var fade = Math.Min(top, bottom);

            if (Math.Abs(fade - _fade) < 0.002)
            {
                return;
            }

            _fade = fade;

            Raise(nameof(FadeOpacity));
        }

        /// <summary>What this row's opacity currently is.</summary>
        private double _fade = 1.0;



        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        private void Raise(string property) =>
            PropertyChanged?.Invoke(this, new(property));

        /// <summary>
        /// Re-announces every brush and number the template binds, after the page
        /// has re-solved them for this track.
        ///
        /// A method rather than a list of Raise calls at the call site: the karaoke
        /// sweep added a brush and a width to the set, and the two callers that set
        /// colours predate both. One list, in the class that owns the properties.
        /// </summary>
        internal void RaiseAll()
        {
            Raise(nameof(Foreground));
            Raise(nameof(TranslationForeground));
            Raise(nameof(AccentForeground));
            Raise(nameof(SweepFraction));
            Raise(nameof(AccentVisibility));
            Raise(nameof(Weight));
            Raise(nameof(FadeOpacity));
        }
    }

    /// <summary>
    /// Where a sheet of lyrics came from.
    /// </summary>
    public enum LyricSourceKind
    {
        None,
        SidecarFile,
        EmbeddedTag,
        Manual,
        Online,
    }

    /// <summary>
    /// One sheet of lyrics and where it came from.
    /// </summary>
    public sealed class LyricSheet
    {
        public static readonly LyricSheet Empty = new([], LyricSourceKind.None, null, false);

        public LyricSheet(
            IReadOnlyList<LyricLine> lines,
            LyricSourceKind source,
            string? origin,
            bool hasWordTimings,
            string? embeddedOrOnlineText = null)
        {
            Lines = lines;
            Source = source;
            Origin = origin;
            HasWordTimings = hasWordTimings;
            EmbeddedOrOnlineText = embeddedOrOnlineText;
        }

        public IReadOnlyList<LyricLine> Lines { get; }

        public LyricSourceKind Source { get; }

        internal string? EmbeddedOrOnlineText { get; }

        /// <summary>Path or URL the sheet was read from; null when there was none.</summary>
        public string? Origin { get; }

        /// <summary>True when at least one line carries per-word timings.</summary>
        public bool HasWordTimings { get; }
    }

    /// <summary>
    /// Where a lyric sheet for a track can come from.
    /// </summary>
    /// <remarks>
    /// The seam exists so the page never learns whether the words came from a file
    /// beside the track or from a service. Nothing implements anything but the
    /// sidecar source today; the interface is here so adding a second one is a
    /// registration rather than a rewrite of the page.
    /// </remarks>
    public interface ILyricSource
    {
        /// <summary>Human-readable name, for a settings list that does not exist yet.</summary>
        string Name { get; }

        /// <summary>Lower runs first.</summary>
        int Order { get; }

        /// <summary>
        /// Fetches a sheet, or null when this source has nothing for the track.
        /// </summary>
        Task<LyricSheet?> TryLoadAsync(string? mediaPath, string? mediaTitle, string? artist, string? album);
    }

    /// <summary>
    /// Finds and parses a lyrics file for the current track.
    ///
    /// mpv already auto-loads subtitle files next to the media (sub-auto=fuzzy,
    /// and the extension list includes lrc), so a .lrc is usually attached to the
    /// track as a subtitle. That is not enough for a music page: a subtitle track
    /// renders into the video frame, which an audio file with no picture does not
    /// have. So the file is parsed here instead and rendered as rows.
    ///
    /// Lookup order matches what players conventionally do:
    ///   1. same folder, same base name           song.lrc
    ///   2. same folder, same base name + artist  song - Artist.lrc
    ///   3. nearest .lrc in the same folder       (a single-file album rip)
    ///
    /// Sidecar discovery expects timed LRC. A sheet explicitly chosen by the
    /// user may contain plain text, which is displayed without highlighting.
    /// </summary>
    internal static class LyricsLoader
    {
        /// <summary>
        /// The sources consulted, in order. One entry today.
        /// </summary>
        /// <remarks>
        /// A list rather than a direct call so a second source - a folder the user
        /// picked, an online service with an API key - is appended here and nowhere
        /// else. See <see cref="ILyricSource"/>.
        /// </remarks>
        private static readonly ILyricSource[] Sources = [new SidecarLyricSource()];

        public static async Task<LyricSheet> LoadSheetAsync(
            string? mediaPath,
            string? mediaTitle,
            string? artist = null,
            string? album = null,
            string? preferredFile = null)
        {
            if (preferredFile is not null)
            {
                try
                {
                    if (await SidecarLyricSource.ReadAsync(preferredFile, allowPlain: true) is { } chosen)
                    {
                        return chosen;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // The selected version may have moved or become unreadable.
                }
            }

            foreach (var source in Sources.OrderBy(s => s.Order))
            {
                LyricSheet? sheet;

                try
                {
                    sheet = await source.TryLoadAsync(mediaPath, mediaTitle, artist, album);
                }
                catch (Exception)
                {
                    // A source that throws is a source that had nothing: the next one
                    // may still work, and a lyric file is not worth a dialog.
                    continue;
                }

                if (sheet is not null && sheet.Lines.Count > 0)
                {
                    return sheet;
                }
            }

            return LyricSheet.Empty;
        }

        /// <summary>
        /// The plain lines, for the callers that only need the text and the times.
        /// </summary>
        public static async Task<IReadOnlyList<LyricLine>> LoadAsync(string? mediaPath, string? mediaTitle)
        {
            var sheet = await LoadSheetAsync(mediaPath, mediaTitle);

            return sheet.Lines;
        }

        /// <summary>
        /// The candidate paths, in priority order. Public-within-assembly so the
        /// lookup rule can be tested without a file system round trip.
        /// </summary>
        internal static IEnumerable<string> Candidates(string mediaPath, string? mediaTitle)
        {
            string directory;

            try
            {
                directory = Path.GetDirectoryName(mediaPath) ?? string.Empty;
            }
            catch (ArgumentException)
            {
                yield break;
            }

            if (directory.Length == 0)
            {
                yield break;
            }

            var baseName = Path.GetFileNameWithoutExtension(mediaPath);

            yield return Path.Combine(directory, baseName + ".lrc");

            if (!string.IsNullOrWhiteSpace(mediaTitle) && mediaTitle != baseName
                && mediaTitle.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
            {
                yield return Path.Combine(directory, mediaTitle + ".lrc");
            }

            // Last resort: one .lrc in the folder, and only when the folder holds
            // nothing else to be confused about.
            //
            // **This rule is what put the wrong words under a song.** It used to be
            // `if (singles.Length == 1)` with no other condition, so playing
            // "03. Cinderella step.flac" from an album that had exactly one lyric
            // file matched that file - the lyrics of the album's first track, or of
            // whatever single sheet happened to be there. The user reported it as
            // "it keeps matching other songs' lyrics", and they were right: a folder
            // with three tracks and one sheet is the exact shape that produces a
            // confident wrong answer.
            //
            // The rule survives for the case it was written for and can be trusted
            // in: a single-file rip, where the folder holds ONE media file and ONE
            // lyric file. There, "the only sheet here" cannot mean anything else.
            // As soon as there are two candidates on either side, the honest answer
            // is no sheet - the page then offers the online search, which is a
            // question the user answers.
            string[] singles;
            string[] media;

            try
            {
                singles = Directory.GetFiles(directory, "*.lrc");

                media = Directory.GetFiles(directory);
            }
            catch (Exception)
            {
                yield break;
            }

            if (singles.Length != 1)
            {
                yield break;
            }

            var mediaFiles = 0;

            foreach (var file in media)
            {
                if (LyricMediaExtensions.Contains(Path.GetExtension(file)))
                {
                    mediaFiles++;
                }
            }

            if (mediaFiles == 1)
            {
                yield return singles[0];
            }
        }

        /// <summary>
        /// The extensions that count as "a track" when deciding whether a folder is
        /// a single-file rip.
        ///
        /// Deliberately conservative: only formats this player opens as audio or
        /// video. A folder holding one song, its sheet and a .cue is still a
        /// single-file rip, so the list does not include sidecars or images.
        /// </summary>
        private static readonly HashSet<string> LyricMediaExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".flac", ".mp3", ".m4a", ".aac", ".ogg", ".opus", ".wav", ".wv", ".ape",
            ".mp4", ".mkv", ".webm", ".avi", ".mov", ".m4v", ".ts",
        };
        /// <summary>
        /// Parses a sheet into rows the page can render.
        ///
        /// The stamp arithmetic and the translation pairing live in
        /// <see cref="LyricsParser"/>, which is a pure function over a string and is
        /// therefore covered by tests; that split exists because a real file - QQ
        /// Music's six-digit <c>[000600]</c> stamps - used to parse into nothing at all.
        /// What stays here is the one part that needs this file's own types: the A2
        /// word timings, which become <see cref="LyricWord"/> values.
        /// </summary>
        internal static IReadOnlyList<LyricLine> Parse(string text, bool allowPlain = false)
        {
            var rows = LyricsParser.Parse(text);
            if (allowPlain && rows.Count == 0)
            {
                return LyricsParser.ParsePlain(text)
                    .Select(line => new LyricLine(line, TimeSpan.Zero) { HasTiming = false })
                    .ToArray();
            }

            var lines = new List<LyricLine>(rows.Count);

            foreach (var row in rows)
            {
                var content = row.Text;

                // A2 word timings are read from the body, which the pure parser
                // passes through untouched: it has no reason to know about them,
                // and stripping them there would make its output lossy.
                var words = TryReadWordTimings(ref content, offsetMs: 0);

                // The TRANSLATION needs the same stripping, and did not get it.
                //
                // Measured on the user's own sheet: a bilingual Enhanced-LRC file has
                // word stamps on the translation line too, and the translation arrives
                // here through LyricsRow.Translation - a field the code above never
                // touched. The page then drew "<00:25.00>如<00:25.57>今<00:26.14>我" as
                // the small line under every verse.
                //
                // The translation's own timings are discarded on purpose: a bilingual
                // sheet stamps both languages, and a sweep can only advance through one
                // of them. The original carries the sweep; the translation is a caption.
                var translation = row.Translation;

                if (!string.IsNullOrEmpty(translation) && translation.Contains('<'))
                {
                    LyricsParser.ParseWordTimings(translation, out translation);
                }

                lines.Add(new LyricLine(content, row.Time, default, translation)
                {
                    Words = words,
                    IsCredit = row.IsCredit,
                });
            }

            // A line ends where the next one STARTS LATER. Files almost never carry an
            // end time, and a karaoke sweep needs one, so it is derived here once
            // rather than recomputed by every reader.
            //
            // "Later", not "next": a translation pair is two rows on the same stamp,
            // and this sheet has them as separate rows - 13.00 for a blank and for
            // "曲：米津玄師", 25.00 for a Japanese verse and its Chinese translation.
            // Taking the very next row's time therefore gave that pair a span of
            // ZERO, and a sweep across zero width draws nothing: measured, every line
            // reported start == end, so no line ever lit up progress by syllables.
            //
            // Scanning forward past equal stamps fixes it for both shapes at once -
            // a credit block, a translation pair, and the repeated "夜に咲いた" lines
            // at 2:41 and 2:42, which are genuinely two rows one second apart and
            // should keep their own second.
            for (var i = 0; i < lines.Count; i++)
            {
                var end = lines[i].Time;

                for (var j = i + 1; j < lines.Count; j++)
                {
                    if (lines[j].Time > lines[i].Time)
                    {
                        end = lines[j].Time;

                        break;
                    }
                }

                lines[i].End = end;
            }

            return lines;
        }

        /// <summary>
        /// Reads A2 word timings out of the line body, leaving the plain text behind.
        ///
        /// <para>The parsing lives in <see cref="LyricsParser"/> because it is a pure
        /// string-to-data transform with a specification behind it, and because this
        /// class cannot be linked into the test project - it carries brushes and change
        /// notification. What stays here is the offset, which is a property of this
        /// playback rather than of the file.</para>
        /// </summary>
        private static IReadOnlyList<LyricWord> TryReadWordTimings(ref string content, int offsetMs)
        {
            var timings = LyricsParser.ParseWordTimings(content, out var plain);

            if (timings.Count == 0)
            {
                return [];
            }

            content = plain;

            var words = new List<LyricWord>(timings.Count);

            var shift = TimeSpan.FromMilliseconds(offsetMs);

            foreach (var timing in timings)
            {
                words.Add(new LyricWord(
                    timing.Text,
                    timing.Start + shift,
                    timing.End == TimeSpan.MaxValue ? timing.End : timing.End + shift));
            }

            return words;
        }

        /// <summary>
        /// Opens the file with the encoding it declares, falling back to UTF-8.
        ///
        /// Lyric files in the wild are UTF-8 with or without a BOM, or GBK when
        /// they came from a Chinese tagger. Reading GBK as UTF-8 produces
        /// replacement characters, so a file whose bytes are not valid UTF-8 is
        /// retried as GB18030 - the superset that covers GBK and GB2312.
        /// </summary>
        internal static Encoding DetectEncoding(string path)
        {
            try
            {
                var head = new byte[3];

                using var stream = File.OpenRead(path);

                var read = stream.Read(head, 0, 3);

                if (read == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF)
                {
                    return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                }

                // No BOM: guess. A pure-ASCII or valid UTF-8 file decodes the same
                // either way, so UTF-8 is the safe default and GB18030 rescues the
                // rest.
                return Utf8IsValid(path) ? new UTF8Encoding(false) : Encoding.GetEncoding("GB18030");
            }
            catch (Exception)
            {
                return new UTF8Encoding(false);
            }
        }

        private static bool Utf8IsValid(string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);

                // Strict decoding: throws on an invalid sequence, which is exactly
                // the signal needed here.
                _ = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Reads the .lrc beside the track.
    /// </summary>
    internal sealed class SidecarLyricSource : ILyricSource
    {
        public string Name => "Sidecar file";

        public int Order => 0;

        public async Task<LyricSheet?> TryLoadAsync(
            string? mediaPath,
            string? mediaTitle,
            string? artist,
            string? album)
        {
            if (string.IsNullOrWhiteSpace(mediaPath))
            {
                return null;
            }

            foreach (var candidate in LyricsLoader.Candidates(mediaPath, mediaTitle))
            {
                if (await ReadAsync(candidate) is { } sheet)
                {
                    return sheet;
                }
            }

            return null;
        }

        internal static async Task<LyricSheet?> ReadAsync(string path, bool allowPlain = false)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var text = await File.ReadAllTextAsync(path, LyricsLoader.DetectEncoding(path)).ConfigureAwait(false);
            var parsed = LyricsLoader.Parse(text, allowPlain);
            return parsed.Count == 0 ? null : new LyricSheet(
                parsed, LyricSourceKind.SidecarFile, path, parsed.Any(line => line.Words.Count > 0));
        }
    }
}
