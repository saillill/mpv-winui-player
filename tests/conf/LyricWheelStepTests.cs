using System;
using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The lyric column's wheel step.
///
/// The scroll itself cannot be driven from a test - it needs a pointer over the
/// list - but the arithmetic that turns a wheel delta into an offset can be, and
/// that is where a finer step is actually decided.
/// </summary>
[TestFixture]
public class LyricWheelStepTests
{
    /// <summary>One notch, as Windows reports it.</summary>
    private const double Notch = 120;

    [Test]
    public void OneNotchMovesLessThanARow()
    {
        // A lyric row at this type size is 22 * 1.55 plus its translation: about 72
        // DIP. The step has to be clearly under that, or a single notch still jumps
        // past the line being read - the complaint this replaces.
        const double rowHeight = 72;

        Assert.That(MusicStageLayout.LyricWheelStep, Is.LessThan(rowHeight),
            $"a notch moves {MusicStageLayout.LyricWheelStep} DIP against a "
            + $"{rowHeight} DIP row, so it skips a line");

        Assert.That(MusicStageLayout.LyricWheelStep, Is.GreaterThan(rowHeight / 3),
            "the step is so small that reaching the next verse would take a dozen "
            + "notches, which reads as a stuck list rather than as fine scrolling");
    }

    [Test]
    public void TheStepScalesWithTheReportedDelta()
    {
        // Precision wheels report fractions of a notch and accelerated ones report
        // multiples; ignoring the delta would make every one of them move the same.
        var one = MusicStageLayout.WheelOffsetForDelta((int)Notch);

        var half = MusicStageLayout.WheelOffsetForDelta((int)(Notch / 2));

        var triple = MusicStageLayout.WheelOffsetForDelta((int)(Notch * 3));

        Assert.That(half, Is.EqualTo(one / 2).Within(0.01),
            "half a notch did not move half as far");

        Assert.That(triple, Is.EqualTo(one * 3).Within(0.01),
            "three notches did not move three times as far");
    }

    [Test]
    public void ANotchAwayFromTheUserScrollsTowardsEarlierLines()
    {
        // The convention, stated so it cannot be guessed at again: WM_MOUSEWHEEL
        // reports +120 for a wheel rolled AWAY from the user, and every scrolling
        // surface shows that as "up" - towards the start of the content.
        //
        // VerticalOffset therefore DECREASES for +120 and INCREASES for -120.
        Assert.That(MusicStageLayout.WheelOffsetForDelta((int)Notch), Is.LessThan(0),
            "a notch away from the user must decrease the offset (earlier lines)");

        Assert.That(MusicStageLayout.WheelOffsetForDelta((int)-Notch), Is.GreaterThan(0),
            "a notch towards the user must increase the offset (later lines)");

        // And the magnitude is one step, not zero and not three rows.
        Assert.That(Math.Abs(MusicStageLayout.WheelOffsetForDelta((int)Notch)),
            Is.EqualTo(MusicStageLayout.LyricWheelStep).Within(0.01));
    }
}
