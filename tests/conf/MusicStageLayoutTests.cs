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
    /// <summary>The reference window the fractions were measured on, in DIP.</summary>
    private const double ReferenceWidth = 1591.4;
    private const double ReferenceHeight = 860.6;

    [Test]
    public void TheReferenceWindowReproducesTheMeasuredSleeve()
    {
        // The captured sleeve was 373.7 DIP square. The fractions in the file
        // exist to recreate that, so this is the test that keeps them honest: if
        // someone retunes the fractions, the reference must still land where the
        // ruler said it did.
        var layout = MusicStageLayout.Compute(ReferenceWidth, ReferenceHeight);

        Assert.That(layout.CoverSide, Is.EqualTo(373.7).Within(1.0),
            $"the sleeve should come back at the measured 373.7, got {layout.CoverSide:F1}");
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
            var layout = MusicStageLayout.Compute(width, height);

            var rightMargin = width - layout.LeftMargin - layout.GroupWidth;

            Assert.That(rightMargin, Is.EqualTo(layout.LeftMargin).Within(0.5),
                $"at {width}x{height} the group is off centre: "
                + $"left {layout.LeftMargin:F1}, right {rightMargin:F1}");
        }
    }

    [Test]
    public void TheSleeveNeverOutgrowsItsBounds()
    {
        // A maximised window on a large display must still show a page, not a
        // wall of artwork. The ceiling is a design decision, so it is asserted
        // as one.
        var huge = MusicStageLayout.Compute(3800, 2000);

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
            var layout = MusicStageLayout.Compute(width, height);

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
        var shortWindow = MusicStageLayout.Compute(1600, 480);
        var tallWindow = MusicStageLayout.Compute(1600, 900);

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
