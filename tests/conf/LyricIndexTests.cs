using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// Finding the line that is on air.
///
/// The page called this a linear scan, and with a few hundred lines at four
/// ticks a second that is fine - but the scan is also the thing that decides
/// which line is highlighted, so it has to agree with itself at the edges.
/// These are the edges.
/// </summary>
[TestFixture]
public class LyricIndexTests
{
    private static readonly double[] Lines = [1.0, 4.5, 4.5, 10.0, 61.25];

    [Test]
    public void AnEmptySheetHasNoCurrentLine()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore([], 12.0), Is.EqualTo(-1));
    }

    [Test]
    public void BeforeTheFirstLineNothingIsCurrent()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 0.9), Is.EqualTo(-1));
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, -3.0), Is.EqualTo(-1));
    }

    [Test]
    public void TheFirstLineBecomesCurrentExactlyOnItsTimestamp()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 1.0), Is.EqualTo(0));
    }

    [Test]
    public void BetweenTwoLinesTheEarlierOneIsCurrent()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 7.25), Is.EqualTo(2));
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 4.4999), Is.EqualTo(0));
    }

    [Test]
    public void TwoLinesOnTheSameTimestampResolveToTheLaterOne()
    {
        // Translation pairs share a timestamp; the second row is the one the
        // page scrolls to, so the search has to prefer it.
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 4.5), Is.EqualTo(2));
    }

    [Test]
    public void PastTheLastLineTheLastLineStaysCurrent()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 61.25), Is.EqualTo(4));
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 9_999.0), Is.EqualTo(4));
    }

    [Test]
    public void ASingleLineSheetBehavesLikeTheGeneralCase()
    {
        double[] one = [3.0];

        Assert.That(LyricIndex.FindLastAtOrBefore(one, 2.99), Is.EqualTo(-1));
        Assert.That(LyricIndex.FindLastAtOrBefore(one, 3.0), Is.EqualTo(0));
        Assert.That(LyricIndex.FindLastAtOrBefore(one, 4.0), Is.EqualTo(0));
    }

    [Test]
    public void ManyLinesStillLandOnTheRightOne()
    {
        var many = Enumerable.Range(0, 1_000).Select(i => i * 0.5).ToArray();

        for (var i = 0; i < many.Length; i++)
        {
            Assert.That(LyricIndex.FindLastAtOrBefore(many, many[i]), Is.EqualTo(i));
            Assert.That(LyricIndex.FindLastAtOrBefore(many, many[i] + 0.25), Is.EqualTo(i));
        }
    }
}
