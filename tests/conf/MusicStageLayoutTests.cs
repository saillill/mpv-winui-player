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
    public void TheGapBetweenTheBlocksStraddlesTheCentre()
    {
        // The page is centred on the MIDDLE OF THE GAP between the sleeve and the
        // lyric column, not on the middle of the pair.
        //
        // This test used to assert equal left and right margins - "centre the
        // group" - and it was wrong for the page it was describing: the sleeve is
        // 0.237 of the width while the column aims at 0.42, so centring the pair put
        // the gap's midpoint 114 DIP left of centre at 1200 wide. Measured on screen,
        // the gap sat at 486 against a page centre of 600, and the whole page read as
        // shifted left while the arithmetic insisted it was centred.
        //
        // The gap is the only empty space between the blocks, so its midpoint is what
        // the eye takes for the middle of the page. That is the invariant now.
        foreach (var (width, height) in new[]
        {
            (900.0, 620.0), (1100.0, 760.0), (1200.0, 618.0), (1591.4, 860.6), (2200.0, 1200.0),
        })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            var gapMiddle = layout.LeftMargin + layout.CoverSide + (layout.Gap / 2.0);

            Assert.That(gapMiddle, Is.EqualTo(width / 2.0).Within(0.5),
                $"at {width}x{height} the gap does not straddle the centre: "
                + $"gap middle {gapMiddle:F1}, page centre {width / 2.0:F1}");
        }
    }

    [Test]
    public void TheTwoBlocksAreTheSameWidth()
    {
        // The user's fifth rule: the lyric column is the sleeve's width.
        //
        // It is also what makes the two centring rules agree - with equal widths the
        // gap's midpoint IS the group's midpoint, so the page is centred under either
        // reading rather than looking shifted left under one of them.
        foreach (var (width, height) in new[]
        {
            (560.0, 420.0), (900.0, 620.0), (1200.0, 618.0), (1591.4, 860.6), (2200.0, 1200.0),
        })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            Assert.That(layout.ReadingWidth, Is.EqualTo(layout.CoverSide).Within(0.001),
                $"at {width}x{height} the column is {layout.ReadingWidth:F1} wide beside a "
                + $"{layout.CoverSide:F1} sleeve");

            Assert.That(layout.HeaderWidth, Is.EqualTo(layout.ReadingWidth).Within(0.001),
                $"at {width}x{height} the title box and the lyric box disagree about width");
        }
    }

    [Test]
    public void TheWholePageStaysOnScreen()
    {
        // The other half of the same property, and the reason the fit is not simply
        // "put the gap in the middle": at a narrow width the blocks have to give
        // ground, and a centred gap that pushes the column past the right edge would
        // trade a composed page for a broken one.
        foreach (var (width, height) in new[]
        {
            (560.0, 420.0), (720.0, 500.0), (900.0, 620.0), (1200.0, 618.0), (2200.0, 1200.0),
        })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            var right = layout.LeftMargin + layout.GroupWidth;

            Assert.That(layout.LeftMargin, Is.GreaterThanOrEqualTo(-0.5),
                $"at {width}x{height} the sleeve starts off the left edge");

            Assert.That(right, Is.LessThanOrEqualTo(width + 0.5),
                $"at {width}x{height} the column runs past the right edge: "
                + $"right {right:F1} of {width:F1}");
        }
    }

    [Test]
    public void APairThatFitsIsNotShrunk()
    {
        // The narrow-window case is handled by the fit; a window with room to spare
        // must not be treated as if it had none. This guards the branch that only
        // fires when the two blocks plus the gap overflow.
        foreach (var (width, height) in new[]
        {
            (1200.0, 618.0), (1591.4, 860.6), (1600.0, 852.0), (2200.0, 1200.0),
        })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            var wanted = Math.Min(width * 0.237, height * 0.434);

            Assert.That(layout.CoverSide, Is.EqualTo(Math.Clamp(wanted, 120, 420)).Within(0.5),
                $"at {width}x{height} the sleeve was shrunk to {layout.CoverSide:F1} "
                + $"although the pair fits");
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
    public void ASmallWindowKeepsTheTwoBlocksEqualAndOnScreen()
    {
        // There is no separate floor on the column any more: it is the sleeve's
        // width, so a narrow window shrinks both together rather than squeezing one.
        // What must still hold at every size is that they stay equal and that the
        // pair fits.
        foreach (var (width, height) in new[] { (560.0, 420.0), (760.0, 560.0), (900.0, 500.0), (900.0, 620.0) })
        {
            var layout = MusicStageLayout.Compute(width, height * 0.8, height);

            Assert.That(layout.ReadingWidth, Is.EqualTo(layout.CoverSide).Within(0.001),
                $"at {width}x{height} the blocks stopped being equal");

            var total = (layout.CoverSide * 2) + layout.Gap;

            Assert.That(total, Is.LessThanOrEqualTo(width + 0.5),
                $"at {width}x{height} the two blocks do not fit: {layout.CoverSide:F0}"
                + $" + {layout.Gap:F0} + {layout.ReadingWidth:F0} of {width:F0}");
        }
    }

    [Test]
    public void AShortWindowShrinksBothBlocksTogether()
    {
        // On a short wide window the height is what runs out, and the sleeve gives
        // ground. The column used to hold its own floor there, which is exactly the
        // asymmetry the equal-width rule removes: the two shrink together or the page
        // stops being a pair of equal columns.
        var shortWindow = MusicStageLayout.Compute(1600, 480 * 0.8, 480);
        var tallWindow = MusicStageLayout.Compute(1600, 900 * 0.8, 900);

        Assert.That(shortWindow.CoverSide, Is.LessThan(tallWindow.CoverSide),
            "a short window did not shrink the sleeve");

        Assert.That(shortWindow.ReadingWidth, Is.EqualTo(shortWindow.CoverSide).Within(0.001),
            "a short window pushed the column out of step with the sleeve");
    }

    /// <summary>
    /// The reading column is as tall as the sleeve it stands beside.
    ///
    /// This is the user's second request, as arithmetic: "the lyrics' top edge must
    /// not sit noticeably above the cover, and its bottom edge must finish level
    /// with the cover's bottom". Both follow from one relation - the column has the
    /// sleeve's height - because the title and artist occupy the top of that column
    /// and the lyric block takes the rest. The alternative, sizing the column from
    /// the stage and binding it separately, is what allowed the two blocks to start
    /// and finish on different lines in the first place.
    ///
    /// The header is deliberately NOT subtracted from the sleeve: measured at
    /// 1600x852 the sleeve is 369.8 and the stage is 688, so a 56-DIP header fits
    /// above the art with room to spare. Taking it out of the art would shrink the
    /// sleeve away from the reference for a constraint that does not exist.
    /// </summary>
    [Test]
    public void TheColumnOverhangsTheSleeveByExactlyTheHeader()
    {
        // The user's rule, and it replaced "the column is as tall as the sleeve".
        //
        // Whatever the column rises above the art's top edge must be exactly the
        // height of the title and the artist. So the column is sleeve + header, the
        // header sits in the overhang, and the lyrics get the sleeve's own height
        // underneath - which is also what makes the lyric block's top edge land on
        // the art's top edge.
        foreach (var (width, height) in new[]
        {
            (900.0, 620.0), (1100.0, 760.0), (1591.4, 860.6), (2200.0, 1200.0),
        })
        {
            foreach (var header in new[] { 47.0, 56.0, 72.0 })
            {
                var layout = MusicStageLayout.Compute(width, height * 0.8, height);

                var reading = MusicStageLayout.ReadingHeight(layout.CoverSide, header);

                Assert.That(reading - layout.CoverSide, Is.EqualTo(header).Within(0.001),
                    $"at {width}x{height} a {header:F0} header left an overhang of "
                    + $"{reading - layout.CoverSide:F1}");
            }
        }
    }

    /// <summary>No stage means no column height to speak of.</summary>
    [Test]
    public void AnEmptyStageHasNoReadingHeight()
    {
        Assert.That(MusicStageLayout.ReadingHeight(0, 56), Is.EqualTo(0.0));
        Assert.That(MusicStageLayout.ReadingHeight(-10, 56), Is.EqualTo(0.0));
    }

    /// <summary>
    /// The page's minimum height is the whole page: margins, sleeve and chrome.
    ///
    /// The user asked for a floor that includes the top and bottom margins, so the
    /// window stops rather than compressing the sleeve into a stamp. The header is
    /// not a term: it lives inside the column, which lives inside the sleeve's
    /// span.
    /// </summary>
    [Test]
    public void TheMinimumHeightContainsTheWholePage()
    {
        const double cover = 300;
        const double chrome = 170;
        const double margin = 24;

        var height = MusicStageLayout.MinimumHeight(cover, chrome);

        Assert.That(height, Is.EqualTo((margin * 2) + cover + chrome).Within(0.01));

        Assert.That(height, Is.GreaterThan(cover),
            "the minimum must be more than the sleeve: the margins and the chrome "
            + "are part of the page too");
    }

    /// <summary>A page with nothing to lay out needs no floor of its own.</summary>
    [Test]
    public void AnEmptyStageHasNoMinimumHeight()
    {
        Assert.That(MusicStageLayout.MinimumHeight(0, 170), Is.EqualTo(0.0));
        Assert.That(MusicStageLayout.MinimumHeight(double.NaN, 170), Is.EqualTo(0.0));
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
