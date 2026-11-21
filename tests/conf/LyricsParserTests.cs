using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

/// <summary>
/// Reading a lyric file into timed lines.
///
/// This exists because a real file exposed a gap: QQ Music's exporter writes
/// <c>[000600]</c> - six digits, no colon - and the parser required <c>mm:ss</c>.
/// Every stamp in such a file failed to parse, the sheet came back with zero timed
/// lines, and the page showed the "no lyrics" suggestions instead. The file was
/// correct; the parser accepted one of the two shapes LRC uses in the wild.
///
/// So the shapes below are all taken from files rather than invented: the colon
/// form, the QQ digit form, several stamps on one line, a translation sharing its
/// original's stamp, and metadata tags that are not timestamps.
/// </summary>
[TestFixture]
public class LyricsParserTests
{
    [Test]
    public void TheColonFormParses()
    {
        var lines = LyricsParser.Parse("[00:06.00]夜明けまであと少し\n[00:12.00]言葉にできないまま\n");

        Assert.That(lines.Count, Is.EqualTo(2));
        Assert.That(lines[0].Text, Is.EqualTo("夜明けまであと少し"));
        Assert.That(lines[0].Time, Is.EqualTo(TimeSpan.FromSeconds(6)));
        Assert.That(lines[1].Time, Is.EqualTo(TimeSpan.FromSeconds(12)));
    }

    [Test]
    public void WinUiEditorCarriageReturnsSeparateLyricRows()
    {
        var lines = LyricsParser.Parse("[00:01.00]Early\r[00:04.00]Later");

        Assert.That(lines.Select(line => line.Text), Is.EqualTo(new[] { "Early", "Later" }));
    }

    [Test]
    public void PlainLyricsKeepLineOrderAndOmitEmptyLines()
    {
        var lines = LyricsParser.ParsePlain("[ar:Artist]\r\n First \r\n\r\nSecond\rThird");

        Assert.That(lines, Is.EqualTo(new[] { "First", "Second", "Third" }));
    }

    [Test]
    public void TheSixDigitFormParses()
    {
        // The shape QQ Music writes, and the one that used to yield nothing.
        // [000600] is 0 minutes, 06 seconds, 00 hundredths.
        var lines = LyricsParser.Parse("[000600]夜明けまであと少し\n[001200]言葉にできないまま\n");

        Assert.That(lines.Count, Is.EqualTo(2),
            "the QQ six-digit stamp produced no lines at all");

        Assert.That(lines[0].Time, Is.EqualTo(TimeSpan.FromSeconds(6)));
        Assert.That(lines[1].Time, Is.EqualTo(TimeSpan.FromSeconds(12)));
    }

    [Test]
    public void TheSixDigitFormHandlesMinutesAndFractions()
    {
        // [012500] is 1 minute 25 seconds; [000250] is 2.50 seconds. Written in
        // reverse order on purpose, because the parser sorts.
        var lines = LyricsParser.Parse("[012500]late\n[000250]early\n");

        Assert.That(lines.Count, Is.EqualTo(2));

        Assert.That(lines[0].Time, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
        Assert.That(lines[0].Text, Is.EqualTo("early"));

        Assert.That(lines[1].Time, Is.EqualTo(TimeSpan.FromSeconds(85)));
        Assert.That(lines[1].Text, Is.EqualTo("late"));
    }

    [Test]
    public void SeveralStampsOnOneLineAllBecomeLines()
    {
        // A chorus repeated later is written as two stamps sharing one lyric.
        var lines = LyricsParser.Parse("[00:10.00][01:30.00]同じ歌詞\n");

        Assert.That(lines.Count, Is.EqualTo(2));
        Assert.That(lines[0].Time, Is.EqualTo(TimeSpan.FromSeconds(10)));
        Assert.That(lines[1].Time, Is.EqualTo(TimeSpan.FromSeconds(90)));
        Assert.That(lines[0].Text, Is.EqualTo("同じ歌詞"));
        Assert.That(lines[1].Text, Is.EqualTo("同じ歌詞"));
    }

    [Test]
    public void MetadataTagsAreNotLines()
    {
        // [ti:] and [ar:] are not timestamps and must not become lyric rows.
        var lines = LyricsParser.Parse("[ti:打上花火]\n[ar:DAOKO]\n[00:06.00]歌詞\n");

        Assert.That(lines.Count, Is.EqualTo(1));
        Assert.That(lines[0].Text, Is.EqualTo("歌詞"));
    }

    [Test]
    public void TheOutputIsSortedByTime()
    {
        // LRC files are usually already sorted, but a translation appended after its
        // original is not: the pair shares a stamp and the rows must still come out
        // in a searchable order, because the page binary-searches this array.
        var lines = LyricsParser.Parse("[00:12.00]b\n[00:06.00]a\n[00:18.00]c\n");

        var times = lines.Select(l => l.Time).ToArray();

        Assert.That(times, Is.Ordered, "the parser must emit lines in time order");
    }

    [Test]
    public void AnEmptyFileIsNoLines()
    {
        Assert.That(LyricsParser.Parse(string.Empty).Count, Is.EqualTo(0));
        Assert.That(LyricsParser.Parse("\n\n\n").Count, Is.EqualTo(0));
    }

    [Test]
    public void TwoRowsOnOneStampBecomeOneRowWithATranslation()
    {
        // The convention every exporter of these files uses: original first,
        // translation second, identical stamp. Rendered as two separate rows they
        // read as two unrelated lyric lines, which is what the page did before.
        var rows = LyricsParser.Parse("[002500]今も思い出すんだ\n[002500]如今我仍在回想\n[002900]砂の上に刻んだ言葉\n[002900]刻写在沙滩上的文字\n");

        Assert.That(rows.Count, Is.EqualTo(2), "the pairs did not collapse");

        Assert.That(rows[0].Text, Is.EqualTo("今も思い出すんだ"));
        Assert.That(rows[0].Translation, Is.EqualTo("如今我仍在回想"));

        Assert.That(rows[1].Text, Is.EqualTo("砂の上に刻んだ言葉"));
        Assert.That(rows[1].Translation, Is.EqualTo("刻写在沙滩上的文字"));
    }

    [Test]
    public void TranslationFirstIsTurnedRightWayUp()
    {
        // The file the user supplied puts the Chinese BEFORE the Japanese for every
        // pair. Keying on order alone made the Chinese the big line and the Japanese
        // its small translation, upside down, for the whole song.
        var rows = LyricsParser.Parse("[010400]烟花映入眼帘\n[010400]きっとまだ終わらない夏が\n");

        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].Text, Is.EqualTo("きっとまだ終わらない夏が"),
            "the Japanese line should be the original, whatever order the file used");
        Assert.That(rows[0].Translation, Is.EqualTo("烟花映入眼帘"));
    }

    [Test]
    public void TwoJapaneseLinesAreLeftInFileOrder()
    {
        // No script signal to go on, so the file's own order wins.
        var rows = LyricsParser.Parse("[00:10.00]あの日\n[00:10.00]いまも\n");

        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].Text, Is.EqualTo("あの日"));
        Assert.That(rows[0].Translation, Is.EqualTo("いまも"));
    }

    [Test]
    public void TwoChineseLinesAreLeftInFileOrder()
    {
        var rows = LyricsParser.Parse("[00:10.00]第一行\n[00:10.00]第二行\n");

        Assert.That(rows.Count, Is.EqualTo(1));
        Assert.That(rows[0].Text, Is.EqualTo("第一行"));
        Assert.That(rows[0].Translation, Is.EqualTo("第二行"));
    }

    [Test]
    public void ABlankRowIsNotATranslation()
    {
        // The same files pad the sheet with bare stamps, and the row under a pad is
        // the next credit line - not a translation of nothing.
        var rows = LyricsParser.Parse("[000600]    \n[000600]词：米津玄師\n");

        var withCredit = rows.First(r => r.Text.Length > 0);

        Assert.That(withCredit.Text, Is.EqualTo("词：米津玄師"));
        Assert.That(withCredit.Translation, Is.Null, "a blank row was paired as a translation");
    }

    [Test]
    public void TheExportersBannerIsNotALyric()
    {
        // Verbatim from the file the user supplied: the download site's advert and
        // the track's marketing title, both stamped at [00:00]. They were the first
        // two things the page showed.
        const string File =
            "[000000] 打上花火 (Cover：DAOKO  米津玄师)的LRC歌词，下载歌词请复制下面的内容保存为.lrc文件\n"
            + "[000000] 打上花火 (《升空的焰火，从下面看还是从侧面看？》动画电影主题曲) - DAOKO (ダヲコ)米津玄師\n"
            + "[000600]    \n"
            + "[000600] 词：米津玄師\n"
            + "[002000] あの日見わたした渚を\n";

        var rows = LyricsParser.Parse(File);

        Assert.That(rows.Any(r => r.Text.Contains("下载歌词")), Is.False,
            "the exporter's advert survived as a lyric line");

        Assert.That(rows.Any(r => r.Text.Contains("动画电影主题曲")), Is.False,
            "the marketing title survived as a lyric line");

        Assert.That(rows.Any(r => r.Text.Contains("あの日見わたした渚を")), Is.True,
            "the banner filter ate the actual first line");

        Assert.That(rows.Any(r => r.Text.Contains("词：米津玄師")), Is.True,
            "the credit line is part of the sheet and was removed with the banner");
    }

    [Test]
    public void ASheetWithoutABannerIsUntouched()
    {
        // The filter must not fire on an ordinary file.
        var rows = LyricsParser.Parse("[00:01.00]first real line\n[00:05.00]second\n");

        Assert.That(rows.Count, Is.EqualTo(2));
        Assert.That(rows[0].Text, Is.EqualTo("first real line"));
    }

    [Test]
    public void TheCreditLinesAreNotSung()
    {
        // "词：米津玄師" and "曲：米津玄師" are credits, not lyrics. They carry real
        // timestamps, so they survive as rows - and the page highlights whichever row
        // the clock falls in, which meant a whole verse of the sheet sat dimmed while
        // the word "作曲" was lit up.
        //
        // They are marked, not removed: the reference shows them, at the top of the
        // column, and taking them out would lose information the file went to the
        // trouble of stating.
        var rows = LyricsParser.Parse(
            "[000600] 词：米津玄師\n[001300] 曲：米津玄師\n[002000] あの日見わたした渚を\n");

        Assert.That(rows.Count, Is.EqualTo(3));

        Assert.That(rows[0].IsCredit, Is.True, "词： should be marked as a credit");
        Assert.That(rows[1].IsCredit, Is.True, "曲： should be marked as a credit");
        Assert.That(rows[2].IsCredit, Is.False, "an actual lyric was marked as a credit");
    }

    [Test]
    public void AFileThatIsTheUsersOwnParsesIntoAUsableSheet()
    {
        // The exact first lines of the file the user supplied, verbatim, because the
        // defect was found by playing it: it has the six-digit form, the tags, and a
        // translation sharing its original's stamp - with the Chinese written FIRST,
        // so the script rule has to turn the pair the right way up.
        const string Head =
            "[000000] 打上花火 (Cover：DAOKO  米津玄师)的LRC歌词，下载歌词请复制下面的内容保存为.lrc文件\n"
            + "[000000] 打上花火 (《升空的焰火，从下面看还是从侧面看？》动画电影主题曲) - DAOKO (ダヲコ)米津玄師\n"
            + "[000600]    \n"
            + "[000600] 词：米津玄師\n"
            + "[001300] 曲：米津玄師\n"
            + "[002000] あの日見わたした渚を\n"
            + "[002500] 如今我仍在回想\n"
            + "[002500] 今も思い出すんだ\n";

        var lines = LyricsParser.Parse(Head);

        Assert.That(lines.Count, Is.GreaterThanOrEqualTo(3),
            "the user's own file produced too few lines to sing along to");

        var first = lines.First(l => l.Text.Contains("あの日見わたした渚を"));
        Assert.That(first.Translation, Is.Null, "the first lyric line has no translation");

        // The pair must be the right way up: Japanese original, Chinese translation.
        var second = lines.First(l => l.Text.Contains("今も思い出すんだ"));
        Assert.That(second.Translation, Is.EqualTo("如今我仍在回想"),
            "the translation was not attached to its Japanese original");
    }

    // -----------------------------------------------------------------------
    // Enhanced LRC (A2): word timings inside the line.
    //
    // The sheets below are the SHAPE the format specification describes -
    // [mm:ss.xx]<mm:ss.xx>word <mm:ss.xx>word - not a shape invented here. A2 is
    // the extension A2 Media Player added to LRC, and every exporter that offers
    // karaoke timing writes it this way: the line stamp opens the line, each angle
    // stamp marks where a word starts, and the last word ends with the line.
    //
    // The spaces sit BETWEEN the stamps, which is what makes the same file still
    // read correctly in a player that only understands line timing.
    // -----------------------------------------------------------------------

    [Test]
    public void A2WordStampsParseAndLeaveReadableText()
    {
        IReadOnlyList<LyricsParser.WordTiming> words =
            LyricsParser.ParseWordTimings("<00:15.32>I <00:15.55>could <00:15.82>lie,", out var plain);

        Assert.That(plain, Is.EqualTo("I could lie,"),
            "stripping the stamps must leave the line as it would read in a plain player");

        Assert.That(words.Count, Is.EqualTo(3));

        Assert.That(words[0].Text, Is.EqualTo("I "));
        Assert.That(words[0].Start, Is.EqualTo(TimeSpan.FromSeconds(15.32)).Within(TimeSpan.FromMilliseconds(5)));
        Assert.That(words[1].Text, Is.EqualTo("could "));
        Assert.That(words[2].Text, Is.EqualTo("lie,"));

        // The last word has no end stamp in the format, so it runs to the line.
        Assert.That(words[2].End, Is.EqualTo(TimeSpan.MaxValue));
    }

    [Test]
    public void A2StampsPerCharacterParseToo()
    {
        // Japanese and Chinese sheets stamp every character, because those languages
        // have no spaces to break on. The user's own sheet is this shape.
        IReadOnlyList<LyricsParser.WordTiming> words =
            LyricsParser.ParseWordTimings("<00:20.00>あ<00:20.50>の<00:21.00>日", out var plain);

        Assert.That(plain, Is.EqualTo("あの日"));

        Assert.That(words.Count, Is.EqualTo(3));

        Assert.That(words[0].Start, Is.EqualTo(TimeSpan.FromSeconds(20)));
        Assert.That(words[1].Start, Is.EqualTo(TimeSpan.FromSeconds(20.5)));
        Assert.That(words[2].Start, Is.EqualTo(TimeSpan.FromSeconds(21)));
    }

    [Test]
    public void ALineWithoutWordStampsHasNoTimings()
    {
        var words = LyricsParser.ParseWordTimings("あの日見わたした渚を", out var plain);

        Assert.That(words, Is.Empty);
        Assert.That(plain, Is.EqualTo("あの日見わたした渚を"));
    }

    [Test]
    public void AnAngleBracketThatIsNotAStampStaysInTheText()
    {
        // A stray bracket must not delete the word after it. The parser only consumes
        // what actually parses as a stamp.
        var words = LyricsParser.ParseWordTimings("<00:01.00>a < b <00:02.00>c", out var plain);

        Assert.That(plain, Is.EqualTo("a < b c"));

        Assert.That(words.Count, Is.EqualTo(2));

        Assert.That(words[0].Text, Is.EqualTo("a < b "));
    }

    [Test]
    public void TwoStampsWithNothingBetweenThemAreAPauseNotAWord()
    {
        // Karaoke sheets mark an interlude with a stamp on its own. It carries no
        // text, so it must not appear as an empty word to draw.
        var words = LyricsParser.ParseWordTimings("<00:01.00>a<00:02.00><00:03.00>b", out var plain);

        Assert.That(plain, Is.EqualTo("ab"));

        Assert.That(words.Count, Is.EqualTo(2));

        Assert.That(words.All(w => w.Text.Length > 0), Is.True);
    }

}
