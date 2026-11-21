using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// One timed row of a lyric file, before it becomes a <c>LyricLine</c>.
///
/// A plain record with no WinUI types, so the parser below can be linked into the
/// net10.0 test project and asserted without a window. <c>LyricLine</c> itself
/// carries brushes and change notification and cannot be.
/// </summary>
internal readonly record struct LyricRow(string Text, TimeSpan Time, string? Translation)
{
    /// <summary>
    /// True for a credit line - "词：…", "曲：…", "编曲：…" - rather than a sung one.
    ///
    /// Marked, not removed. These files carry the writing and composing credits as
    /// timed rows at the top, and the reference shows them; what they must not do is
    /// take the highlight. The page highlights the row the clock falls in, so without
    /// this the opening of every song displayed "作曲：米津玄師" in the accent colour
    /// while the actual first verse stayed dimmed.
    /// </summary>
    internal bool IsCredit
    {
        get
        {
            var text = Text.TrimStart();

            // The separators these files use between the role and the name. Kept to a
            // short list of two-character roles plus their English names, because a
            // lyric line can legitimately contain a colon.
            ReadOnlySpan<string> roles =
            [
                "词：", "詞：", "曲：", "编曲：", "編曲：", "作词：", "作詞：",
                "作曲：", "制作人：", "製作人：", "混音：", "母带：",
                "lyrics:", "lyric:", "composed by", "written by", "arranged by",
            ];

            foreach (var role in roles)
            {
                if (text.StartsWith(role, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>
/// Reads LRC text into timed rows.
///
/// Kept apart from <c>LyricsLoader</c> for the same reason <c>MusicStageLayout</c> is
/// kept apart from the page: the interesting behaviour is arithmetic over a string,
/// and a parser that can only be checked by playing a song is a parser whose edge
/// cases nobody checks.
///
/// **The shapes below are the ones files actually use**, taken from a real failure:
/// QQ Music writes <c>[000600]</c> - six digits, no separator - while the common
/// form is <c>[00:06.00]</c>. A parser that accepted only the second read an entire
/// purchased lyric file as having no timestamps at all, and the page showed "no
/// lyrics found" for a file that was sitting right beside the track.
/// </summary>
internal static class LyricsParser
{
    /// <summary>Parses a sheet. Never throws; garbage lines are skipped.</summary>
    internal static IReadOnlyList<LyricRow> Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var pending = new List<LyricRow>();

        var offsetMs = 0;

        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim(' ', '\t');

            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("[offset:", StringComparison.OrdinalIgnoreCase))
            {
                var value = line[8..].TrimEnd(']').Trim();

                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOffset))
                {
                    // LRC's offset is "shift the lyrics by this many ms", so a
                    // positive value means the words come EARLIER than the stamp.
                    offsetMs = -parsedOffset;
                }

                continue;
            }

            var stamps = new List<TimeSpan>();

            var rest = line;

            while (rest.StartsWith('['))
            {
                var close = rest.IndexOf(']');

                if (close < 0)
                {
                    break;
                }

                var inner = rest[1..close];

                if (TryParseStamp(inner, out var stamp))
                {
                    stamps.Add(stamp);
                }

                rest = rest[(close + 1)..];
            }

            if (stamps.Count == 0)
            {
                // Not a timed row: a metadata tag ([ti:], [ar:]), a blank separator,
                // or the download-site banner every one of these files starts with.
                continue;
            }

            var content = rest.Trim();

            foreach (var stamp in stamps)
            {
                var shifted = stamp + TimeSpan.FromMilliseconds(offsetMs);

                pending.Add(new LyricRow(
                    content,
                    shifted < TimeSpan.Zero ? TimeSpan.Zero : shifted,
                    null));
            }
        }

        pending.Sort((a, b) => a.Time.CompareTo(b.Time));

        // Banner first, pairing second. The other way round lets the script rule
        // above swap an advert into the Translation slot of its neighbour, and the
        // banner filter only ever looks at the main text - so the advert survives in
        // the small line instead of being removed.
        return CollapseTranslations(WithoutBanner(pending));
    }

    internal static IReadOnlyList<string> ParsePlain(string text)
    {
        var lines = new List<string>();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length > 0 && !(line.StartsWith('[') && line.EndsWith(']')))
            {
                lines.Add(line);
            }
        }
        return lines;
    }

    /// <summary>
    /// Parses one stamp. Handles both shapes LRC uses in the wild:
    ///
    ///   mm:ss.x      mm:ss.xx     mm:ss.xxx     (the common form)
    ///   mmssxx       MMMMMM                     (QQ Music's digit form)
    ///
    /// The digit form is six characters, read as mm ss xx with the last two as
    /// hundredths. It is told apart from the colon form by the absence of a colon;
    /// nothing else in LRC is a bare six-digit bracket.
    /// </summary>
    internal static bool TryParseStamp(string inner, out TimeSpan value)
    {
        value = default;

        if (inner.Length == 0)
        {
            return false;
        }

        var colon = inner.IndexOf(':');

        if (colon < 0)
        {
            return TryParseDigits(inner, out value);
        }

        if (colon == 0)
        {
            return false;
        }

        if (!int.TryParse(inner[..colon], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes))
        {
            return false;
        }

        var secondsPart = inner[(colon + 1)..];

        var fraction = 0.0;

        var dot = secondsPart.IndexOf('.');

        if (dot >= 0)
        {
            var fracText = secondsPart[(dot + 1)..];

            secondsPart = secondsPart[..dot];

            if (fracText.Length > 0
                && int.TryParse(fracText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var frac))
            {
                fraction = frac / Math.Pow(10, fracText.Length);
            }
        }

        if (!int.TryParse(secondsPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        value = TimeSpan.FromSeconds((minutes * 60) + seconds + fraction);

        return true;
    }

    /// <summary>
    /// The six-digit form: <c>[000600]</c> is 6.00 seconds, <c>[012500]</c> is
    /// 1:25.00, <c>[000250]</c> is 2.50 seconds.
    ///
    /// Exactly six digits, and no leading sign or decimal point - a looser rule would
    /// start claiming things like <c>[1234]</c>, which some files use as an index
    /// rather than a time.
    /// </summary>
    private static bool TryParseDigits(string inner, out TimeSpan value)
    {
        value = default;

        if (inner.Length != 6)
        {
            return false;
        }

        foreach (var c in inner)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        var minutes = int.Parse(inner[..2], CultureInfo.InvariantCulture);

        var seconds = int.Parse(inner[2..4], CultureInfo.InvariantCulture);

        var hundredths = int.Parse(inner[4..], CultureInfo.InvariantCulture);

        value = TimeSpan.FromSeconds((minutes * 60) + seconds + (hundredths / 100.0));

        return true;
    }

    /// <summary>One word of a line, with where it starts and where it stops being it.</summary>
    internal readonly record struct WordTiming(string Text, TimeSpan Start, TimeSpan End);

    /// <summary>
    /// Reads Enhanced LRC (A2) word timings out of a line's body.
    ///
    /// <para><b>The format, from the specification rather than invented.</b> A2 is
    /// the extension A2 Media Player added to LRC, and it puts an angle-bracketed
    /// stamp before each word inside the line:</para>
    ///
    /// <code>
    /// [00:15.32]&lt;00:15.32&gt;I &lt;00:15.55&gt;could &lt;00:15.82&gt;lie,
    /// </code>
    ///
    /// <para>The line stamp opens the line, each angle stamp marks where that word
    /// starts, and the LAST word ends with the line - no end stamps are written. The
    /// spaces between words sit outside the stamps, so stripping the stamps leaves
    /// text that reads normally, which is what makes the file still play in a
    /// line-timed player.</para>
    ///
    /// <para>Japanese and Chinese sheets stamp per CHARACTER rather than per word,
    /// because those languages have no spaces to break on. Both shapes parse here:
    /// this returns one timing per stamp, whatever the stamp is followed by.</para>
    ///
    /// <para>Anything that is not a stamp is left in place - a stray angle bracket in
    /// the lyric text stays as text rather than silently deleting the word after
    /// it.</para>
    /// </summary>
    /// <param name="body">The line after its own stamp has been removed.</param>
    /// <param name="plain">The line with every word stamp removed, for display.</param>
    internal static IReadOnlyList<WordTiming> ParseWordTimings(string body, out string plain)
    {
        if (body.IndexOf('<') < 0)
        {
            plain = body;

            return [];
        }

        var starts = new List<(int At, TimeSpan Start)>(8);

        var builder = new StringBuilder(body.Length);

        var index = 0;

        while (index < body.Length)
        {
            var open = body.IndexOf('<', index);

            if (open < 0)
            {
                builder.Append(body, index, body.Length - index);

                break;
            }

            var close = body.IndexOf('>', open + 1);

            if (close < 0)
            {
                builder.Append(body, index, body.Length - index);

                break;
            }

            if (!TryParseStamp(body[(open + 1)..close], out var stamp))
            {
                // Not a stamp: an angle bracket that belongs to the words.
                //
                // ONLY the '<' is emitted, not the whole bracketed span. Keeping the
                // span swallowed real stamps behind a stray bracket - measured with
                // "a < b <00:02.00>c", where the unpaired '<' paired with the first
                // '>' it could find and the genuine 00:02 stamp came out as text. A
                // '<' that is not a stamp is one character of lyric; everything after
                // it has to be read again from there.
                builder.Append(body, index, open - index);

                builder.Append('<');

                index = open + 1;

                continue;
            }

            builder.Append(body, index, open - index);

            starts.Add((builder.Length, stamp < TimeSpan.Zero ? TimeSpan.Zero : stamp));

            index = close + 1;
        }

        plain = builder.ToString();

        if (starts.Count == 0)
        {
            return [];
        }

        var words = new List<WordTiming>(starts.Count);

        for (var i = 0; i < starts.Count; i++)
        {
            var start = starts[i].At;

            var end = i + 1 < starts.Count ? starts[i + 1].At : plain.Length;

            // A stamp with no text between it and the next one is a pause marker
            // rather than a word, and carries nothing to draw.
            if (end <= start)
            {
                continue;
            }

            words.Add(new WordTiming(
                plain[start..end],
                starts[i].Start,
                i + 1 < starts.Count ? starts[i + 1].Start : TimeSpan.MaxValue));
        }

        return words;
    }

    /// <summary>
    /// Pairs each original with the translation that shares its stamp.
    ///
    /// The convention is two rows, identical timestamp. Which of the two is the
    /// original is NOT fixed, and assuming it was cost a round: the common case is
    /// original-then-translation, but a file the user supplied writes
    /// translation-then-original for every pair - so keying on order put the Chinese
    /// in the big row and the Japanese in the small one, upside down, for the whole
    /// song.
    ///
    /// So the order is decided by script, not by position:
    ///   * Japanese (kana present) against Chinese (no kana) - the kana one is the
    ///     original, because a Japanese lyric contains kana and its Chinese
    ///     translation cannot;
    ///   * otherwise keep file order, which is what every other exporter does.
    ///
    /// A blank row is discarded rather than paired. These files pad the sheet with
    /// them - <c>[000600]</c> with nothing after it is a deliberate gap before the
    /// singing starts - and pairing a gap with the credit under it produced a row
    /// whose "translation" was "词：米津玄師".
    /// </summary>
    private static List<LyricRow> CollapseTranslations(IReadOnlyList<LyricRow> pending)
    {
        var rows = new List<LyricRow>(pending.Count);

        for (var i = 0; i < pending.Count; i++)
        {
            var current = pending[i];

            if (current.Text.Length == 0)
            {
                // Keep the gap's time as a blank row so the spacing of the song
                // survives, but it has no text and therefore no translation.
                rows.Add(current);

                continue;
            }

            string? translation = null;

            if (i + 1 < pending.Count
                && pending[i + 1].Time == current.Time
                && pending[i + 1].Text.Length > 0)
            {
                var next = pending[i + 1].Text;

                // Which of the two leads. See the summary: a translation whose source
                // script is obvious should not be the big line.
                if (LooksChinese(current.Text) && LooksJapanese(next))
                {
                    rows.Add(current with { Text = next, Translation = current.Text });

                    i++;

                    continue;
                }

                translation = next;

                i++;
            }

            rows.Add(current with { Translation = translation });
        }

        return rows;
    }

    /// <summary>
    /// Whether a line is Japanese enough to be the original of a Chinese translation.
    ///
    /// Kana is the discriminator: a Japanese lyric contains hiragana or katakana, and
    /// a Chinese translation of it cannot - Chinese has neither. Kanji alone is not
    /// evidence either way, which is why this does not test for it.
    /// </summary>
    private static bool LooksJapanese(string text)
    {
        foreach (var c in text)
        {
            if (c >= '\u3040' && c <= '\u30FF')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a line is Chinese and has no kana, so it can be the translation of a
    /// Japanese one.
    /// </summary>
    private static bool LooksChinese(string text)
    {
        var hasHan = false;

        foreach (var c in text)
        {
            if (c >= '\u3040' && c <= '\u30FF')
            {
                return false;
            }

            if (c >= '\u4E00' && c <= '\u9FFF')
            {
                hasHan = true;
            }
        }

        return hasHan;
    }

    /// <summary>
    /// The rows a page should draw: the timed sheet with the exporter's own banner
    /// removed.
    ///
    /// Every one of these files opens with the site's advert stamped at
    /// <c>[00:00]</c> - "下载歌词请复制下面的内容保存为.lrc文件" and the track's
    /// marketing title. Rendered as lyrics they are the first thing the page shows,
    /// which is a worse first impression than an empty column.
    ///
    /// The rule is narrow on purpose: blank rows and rows before the first real
    /// line, but only those that sit at the very start and carry the vocabulary of
    /// an advert. Anything else stays, because a sheet's own opening lines are
    /// usually legitimate.
    /// </summary>
    internal static IReadOnlyList<LyricRow> WithoutBanner(IReadOnlyList<LyricRow> rows)
    {
        if (rows.Count == 0)
        {
            return rows;
        }

        var keep = 0;

        foreach (var row in rows)
        {
            // Two kinds of leading row go: the advert, and the track's marketing
            // title that always follows it. The second is harder to recognise from
            // vocabulary alone - it is a real song title with the film's name in
            // brackets - so it is recognised by position instead: a row at the
            // sheet's own start, before any singing, while the previous row was an
            // advert. That pair is the shape every one of these exporters emits.
            var advert = IsBanner(row.Text);

            var marketingTitle = keep > 0 && row.Time == TimeSpan.Zero;

            var blank = row.Text.Trim().Length == 0;

            if (advert || marketingTitle || blank)
            {
                keep++;

                continue;
            }

            break;
        }

        if (keep == 0)
        {
            return rows;
        }

        var kept = new List<LyricRow>(rows.Count - keep);

        for (var i = keep; i < rows.Count; i++)
        {
            kept.Add(rows[i]);
        }

        return kept;
    }

    /// <summary>
    /// Whether a leading line is the exporter talking rather than the song.
    ///
    /// Matched on the phrases these exporters actually print, in the languages they
    /// print them in, rather than on length or on the presence of a URL: a genuine
    /// first line can be long, and a song can name a website.
    /// </summary>
    private static bool IsBanner(string text)
    {
        var lowered = text.ToLowerInvariant();

        return lowered.Contains("lrc歌词")
            || lowered.Contains("下载歌词")
            || lowered.Contains("请复制")
            || lowered.Contains("歌词下载")
            || lowered.Contains(".lrc文件")
            || lowered.Contains("歌词文件")
            || lowered.Contains("lyrics provided by")
            || lowered.Contains("lyrics from");
    }
}
