using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The music stage's proportions, by number.
///
/// The layout exists to answer one question at several window sizes: does the
/// pair of blocks still read as one centred group, and does the sleeve survive.
/// Those are arithmetic claims, so they are tested as arithmetic rather than by
/// looking at a screenshot of one window and hoping the others follow.
/// </summary>
[TestFixture]
public class MusicStageLayoutTests
{
    /// <summary>The older reference window the fractions were measured on, in DIP.</summary>
    private const double ReferenceWidth = 1591.4;
    private const double ReferenceHeight = 860.6;

    /// <summary>What the transport bar and the shell's title row take out of the window.</summary>
    private const double ChromeHeight = ReferenceHeight - 688.0;

    [Test]
    public void TheReferenceWindowReproducesTheMeasuredSleeve()
    {
        // The captured sleeve was 373.7 DIP square, in a 1591.4 x 860.6 window.
        // The height fraction is a fraction of the WINDOW, so the test has to hand
        // the window height in - passing the content height instead is the exact
        // mistake this signature exists to make impossible to repeat silently.
        var layout = MusicStageLayout.Compute(
            ReferenceWidth,
            ReferenceHeight - ChromeHeight,
            ReferenceHeight);

        Assert.That(layout.CoverSide, Is.EqualTo(373.7).Within(4.0),
            $"the sleeve should come back at the measured 373.7, got {layout.CoverSide:F1}");
    }

    [Test]
    public void TheSleeveIsMeasuredAgainstTheWindowNotTheContentArea()
    {
        // Regression guard for the defect this test was written to catch.
        //
        // 0.434 was measured as 373.7 / 861, where 861 is the WINDOW height. It was
        // then applied to the content area, which has already had ~170 DIP of chrome
        // taken out, so at 1600x852 the sleeve came back 299 where both reference
        // players show 377. The two calls below differ only in whether the window
        // height is supplied; the one that supplies it must be the larger.
        var withWindow = MusicStageLayout.Compute(1600, 688, 852);
        var withoutWindow = MusicStageLayout.Compute(1600, 688);

        Assert.That(withWindow.CoverSide, Is.GreaterThan(withoutWindow.CoverSide),
            "the window-aware call did not produce the larger sleeve, so the base was ignored");

        // 377 is the measured QQ sleeve at this window size.
        Assert.That(withWindow.CoverSide, Is.EqualTo(377).Within(8),
            $"at 1600x852 the sleeve should be about 377, got {withWindow.CoverSide:F0}");
    }

    [Test]
    public void TheTwoBlocksStayCentredAsAGroup()
    {
        // The reference does not centre the sleeve in the left half and the
        // lyrics in the right half. It centres the pair. Left and right margins
        // must therefore be equal, which is the property that makes the page
        // look composed rather than merely filled.
        foreach (var (width, height) in new[]
        {
            (900.0, 620.0), (1100.0, 760.0), (1591.4, 860.6), (2200.0, 1200.0),
        })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            var rightMargin = width - layout.LeftMargin - layout.GroupWidth;

            Assert.That(rightMargin, Is.EqualTo(layout.LeftMargin).Within(0.5),
                $"at {width}x{height} the group is off centre: "
                + $"left {layout.LeftMargin:F1}, right {rightMargin:F1}");
        }
    }

    [Test]
    public void TheTextColumnIsTheLargerOfTheTwoBlocks()
    {
        // QQ's text column measures 0.42 of the window width against a 0.236
        // sleeve, so the words get more room than the art. The older rule made the
        // two equal, which is why our lyric lines wrapped where the reference's did
        // not.
        foreach (var (width, height) in new[]
        {
            (1100.0, 760.0), (1591.4, 860.6), (1600.0, 852.0),
        })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            Assert.That(layout.ReadingWidth, Is.GreaterThan(layout.CoverSide),
                $"at {width}x{height} the lyrics ({layout.ReadingWidth:F0}) are not "
                + $"wider than the sleeve ({layout.CoverSide:F0})");
        }
    }

    [Test]
    public void TheSleeveNeverOutgrowsItsBounds()
    {
        // A maximised window on a large display must still show a page, not a
        // wall of artwork. The ceiling is a design decision, so it is asserted
        // as one.
        var huge = MusicStageLayout.Compute(3800, 1700, 2000);

        Assert.That(huge.CoverSide, Is.LessThanOrEqualTo(420),
            $"the sleeve grew to {huge.CoverSide:F0} on a full screen");
    }

    [Test]
    public void ASmallWindowStillHasAReadableLyricColumn()
    {
        // The reference's fractions were measured on a wide window. Applied
        // literally at 900 they leave the lyrics 211 wide, which wraps a verse
        // twice per line. The floor is what this test protects.
        foreach (var (width, height) in new[] { (900.0, 620.0), (900.0, 500.0), (760.0, 560.0) })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            Assert.That(layout.ReadingWidth, Is.GreaterThanOrEqualTo(260),
                $"at {width}x{height} the lyrics column fell to {layout.ReadingWidth:F0}");

            Assert.That(layout.CoverSide + layout.Gap + layout.ReadingWidth,
                Is.LessThanOrEqualTo(width),
                $"at {width}x{height} the two blocks do not fit: {layout.CoverSide:F0}"
                + $" + {layout.Gap:F0} + {layout.ReadingWidth:F0}");
        }
    }

    [Test]
    public void AShortWindowShrinksTheSleeveRatherThanTheLyrics()
    {
        // On a short wide window the height is what runs out. The sleeve is the
        // thing that can give ground without losing information; the lyrics
        // cannot, because they are what the user came to read.
        var shortWindow = MusicStageLayout.Compute(1600, 480 * 0.8, 480);
        var tallWindow = MusicStageLayout.Compute(1600, 900 * 0.8, 900);

        Assert.That(shortWindow.CoverSide, Is.LessThan(tallWindow.CoverSide),
            "a short window did not shrink the sleeve");

        Assert.That(shortWindow.ReadingWidth, Is.GreaterThanOrEqualTo(260),
            "a short window squeezed the lyrics instead of the sleeve");
    }

    [Test]
    public void NothingIsLaidOutBeforeTheFirstMeasure()
    {
        // The page is Collapsed until a track plays, so it gets measured at zero
        // size. Dividing by those numbers would produce infinities that survive
        // into the first real layout.
        foreach (var (width, height) in new[] { (0.0, 0.0), (-1.0, 10.0), (10.0, 0.0), (double.NaN, 10.0) })
        {
            var layout = MusicStageLayout.Compute(width, height);

            Assert.That(layout, Is.EqualTo(StageLayout.Empty),
                $"a stage of {width}x{height} should lay out to nothing");
        }
    }
}
