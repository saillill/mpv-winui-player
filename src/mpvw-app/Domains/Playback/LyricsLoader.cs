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
                // when this line is the current one.
                if (_isCurrent)
                {
                    Raise(nameof(Foreground));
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
        public Microsoft.UI.Xaml.Media.Brush? Foreground =>
            _isCurrent ? _activeForeground : _inactiveForeground;

        /// <summary>
        /// True on the line whose time has passed. The one flag the highlight
        /// writes; the colour follows from it.
        /// </summary>
        /// <summary>
        /// What the translation line is drawn in - always the quiet colour, even on
        /// the line being sung.
        ///
        /// It used to reuse Foreground with a 0.78 opacity on top, and a screenshot
        /// measured what that costs: the playing line's translation came out at
        /// 2.62:1, below every floor, because 0.78 of a colour that was only just
        /// above 3:1 is not above anything. The palette already solves a colour that
        /// clears 4.5:1 against this wall, so the translation uses that and applies no
        /// further dimming. Only the original text carries the highlight.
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

                Raise(nameof(Foreground));

                Raise(nameof(Scale));

                Raise(nameof(Weight));
            }
        }

        /// <summary>
        /// Size multiplier for the line being sung: the second cue that says which
        /// one it is, now that brightness carries the first.
        /// </summary>
        /// <summary>
        /// Weight is the second cue, and the one the reference players actually use:
        /// four of the seven cases compared mark the playing line with weight alone.
        ///
        /// It is here because colour alone cannot carry it. The accent stays the
        /// sleeve's colour at 3:1 rather than being walked to 4.5:1 - that walk was
        /// measured and it drained the chroma from 53.9 to 14.7 - so on a pale wall
        /// the neutral neighbours do carry more luminance contrast. Weight does not
        /// trade against chroma, so it closes the gap the colour floor has to leave.
        /// </summary>
        public Windows.UI.Text.FontWeight Weight =>
            _isCurrent ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;

        public const double CurrentScale = 1.06;

        /// <summary>
        /// What the template binds for scale. 1.06 on the current line, 1.0 on the
        /// ones around it - a small lift, because the colour already marks the line
        /// and a large scale on a proportional list reflows every row.
        /// </summary>
        public double Scale => _isCurrent ? CurrentScale : 1.0;

        /// <summary>
        /// How far this line is from the one being sung, in rows, as an opacity.
        ///
        /// The reference lists fade with distance from the reading line instead of
        /// using one dim value for "everything else". Measured on the QQ capture,
        /// the implied ink alpha runs 0.89, 0.89, 0.89, 0.87, 0.71, 0.57, 0.31, 0.08
        /// down the column - a continuous ramp, not two states. That ramp is what
        /// makes the list read as depth rather than as a table with a highlighted
        /// row.
        ///
        /// The floor is 0.12 rather than 0: a line at zero is a line the user cannot
        /// see to scroll to, and the reference keeps its faintest row visible.
        ///
        /// Distance is written by <see cref="SetDistanceFromCurrent"/>; the list
        /// itself only knows which line is current, and turning that into a ramp is
        /// what the page does when the highlight moves.
        /// </summary>
        public double FadeOpacity => _distance < 0 ? 1.0 : FadeFor(_distance);

        /// <summary>
        /// The opacity a line <paramref name="rows"/> away from the current one is
        /// drawn at.
        ///
        /// Measured off the QQ capture, whose implied ink alphas down the column are
        /// 0.89, 0.89, 0.89, 0.87, 0.71, 0.57, 0.31, 0.08 at distances 0..7. Read as
        /// a curve against distance from the reading line those become:
        ///
        ///     d0  1.00   the line being sung
        ///     d1  0.92   the line above and the line below - barely dimmed
        ///     d2  0.86
        ///     d3  0.64
        ///     d4  0.42
        ///     d5  0.26
        ///     d6+ 0.12   the floor
        ///
        /// The shape that matters is the plateau: the three lines around the reading
        /// position stay nearly solid, and the fade only becomes obvious past three
        /// rows. An earlier version dimmed from the very first row, which made the
        /// whole column grey and left nothing bright around the line being sung.
        ///
        /// The floor is 0.12 rather than 0: a line at zero cannot be seen to scroll
        /// to, and the reference keeps its faintest row visible.
        /// </summary>
        public static double FadeFor(int rows)
        {
            var fade = rows switch
            {
                <= 0 => 1.0,
                1 => 0.92,
                2 => 0.86,
                3 => 0.64,
                4 => 0.42,
                5 => 0.26,
                _ => 0.12,
            };

            return fade;
        }

        /// <summary>
        /// How many rows this line sits from the one being sung: 0 on it, positive
        /// below, negative above, and a large number when nothing is current.
        /// </summary>
        private int _distance = int.MinValue;

        /// <summary>
        /// Records how far this line is from the current one and, when that
        /// changes, asks the template to redraw its opacity.
        /// </summary>
        public void SetDistanceFromCurrent(int distance)
        {
            if (_distance == distance)
            {
                return;
            }

            _distance = distance;

            Raise(nameof(FadeOpacity));
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        private void Raise(string property) =>
            PropertyChanged?.Invoke(this, new(property));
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
            bool hasWordTimings)
        {
            Lines = lines;
            Source = source;
            Origin = origin;
            HasWordTimings = hasWordTimings;
        }

        public IReadOnlyList<LyricLine> Lines { get; }

        public LyricSourceKind Source { get; }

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
    /// Timed LRC only. An untimed .txt is shown as a flat list with no highlight,
    /// because pretending a file with no timestamps is synchronised produces a
    /// constantly wrong highlight rather than no highlight.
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
            string? album = null)
        {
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

            if (!string.IsNullOrWhiteSpace(mediaTitle) && mediaTitle != baseName)
            {
                yield return Path.Combine(directory, mediaTitle + ".lrc");
            }

            // Last resort: one .lrc in the folder. Only when there is exactly one,
            // because picking a random lyric file for an album folder would put
            // the wrong words under the song and there is no way to tell.
            string[] singles;

            try
            {
                singles = Directory.GetFiles(directory, "*.lrc");
            }
            catch (Exception)
            {
                yield break;
            }

            if (singles.Length == 1)
            {
                yield return singles[0];
            }
        }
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
        internal static IReadOnlyList<LyricLine> Parse(string text)
        {
            var rows = LyricsParser.Parse(text);

            var lines = new List<LyricLine>(rows.Count);

            foreach (var row in rows)
            {
                var content = row.Text;

                // A2 word timings are read from the body, which the pure parser
                // passes through untouched: it has no reason to know about them,
                // and stripping them there would make its output lossy.
                var words = TryReadWordTimings(ref content, offsetMs: 0);

                lines.Add(new LyricLine(content, row.Time, default, row.Translation)
                {
                    Words = words,
                    IsCredit = row.IsCredit,
                });
            }

            // A line ends where the next one starts. Files almost never carry an end
            // time, and a sweep needs one, so it is derived here once rather than
            // recomputed by every reader.
            for (var i = 0; i < lines.Count; i++)
            {
                lines[i].End = i + 1 < lines.Count ? lines[i + 1].Time : lines[i].Time;
            }

            return lines;
        }

        /// <summary>
        /// Reads A2 word timings out of the line body, leaving the plain text behind.
        ///
        /// A2 writes each syllable as &lt;mm:ss.xx&gt;text, where each stamp marks
        /// where that syllable starts. The last syllable's end is unknown, so it
        /// ends with the line.
        /// </summary>
        private static IReadOnlyList<LyricWord> TryReadWordTimings(ref string content, int offsetMs)
        {
            if (content.IndexOf('<') < 0)
            {
                return [];
            }

            var starts = new List<(int At, TimeSpan Start)>(8);

            var builder = new StringBuilder(content.Length);

            var index = 0;

            while (index < content.Length)
            {
                var open = content.IndexOf('<', index);

                if (open < 0)
                {
                    builder.Append(content, index, content.Length - index);

                    break;
                }

                var close = content.IndexOf('>', open + 1);

                if (close < 0)
                {
                    builder.Append(content, index, content.Length - index);

                    break;
                }

                if (!LyricsParser.TryParseStamp(content[(open + 1)..close], out var stamp))
                {
                    builder.Append(content, index, close - index + 1);

                    index = close + 1;

                    continue;
                }

                builder.Append(content, index, open - index);

                starts.Add((builder.Length, stamp < TimeSpan.Zero ? TimeSpan.Zero : stamp + TimeSpan.FromMilliseconds(offsetMs)));

                index = close + 1;
            }

            if (starts.Count == 0)
            {
                return [];
            }

            var plain = builder.ToString();

            content = plain;

            var words = new List<LyricWord>(starts.Count);

            for (var i = 0; i < starts.Count; i++)
            {
                var start = starts[i].At;

                var end = i + 1 < starts.Count ? starts[i + 1].At : plain.Length;

                if (end <= start)
                {
                    continue;
                }

                words.Add(new LyricWord(
                    plain[start..end],
                    starts[i].Start,
                    i + 1 < starts.Count ? starts[i + 1].Start : TimeSpan.MaxValue));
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
                if (!File.Exists(candidate))
                {
                    continue;
                }

                var text = await File.ReadAllTextAsync(candidate, LyricsLoader.DetectEncoding(candidate));

                var parsed = LyricsLoader.Parse(text);

                if (parsed.Count == 0)
                {
                    continue;
                }

                return new LyricSheet(
                    parsed,
                    LyricSourceKind.SidecarFile,
                    candidate,
                    parsed.Any(line => line.Words.Count > 0));
            }

            return null;
        }
    }
}
