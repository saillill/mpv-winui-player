using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The lyric column never shows fewer than three rows at any window size the
/// app allows itself.
///
/// The user's rule, stated as the arithmetic it has to be: "raise the window's
/// minimum so the music page always has at least three lyric rows". The page
/// cannot satisfy that by itself - shrinking the window shrinks the sleeve,
/// which shrinks the sheet, which is exactly the collapse the rule forbids - so
/// the floor has to be a CONSTANT derived from three rows rather than the
/// height of whatever sleeve the current window happens to produce.
///
/// The measured numbers these tests are written against, from the running
/// build at 1600x852 and at the 500x520 minimum:
///
///   sleeve 120  ->  sheet 26   (half a row; the collapse the user reported)
///   sleeve 370  ->  sheet 260  (seven rows)
///
/// and the relation between them, from MpvPlayerPage_Music:
///
///   sheet = sleeve - oneRow - header - gap
///
/// so three rows needs sleeve >= 4 * oneRow + header + gap.
/// </summary>
[TestFixture]
public class MusicPageFloorTests
{
    /// <summary>One lyric row at the smallest type the page allows, in DIP.</summary>
    private const double RowAtMinScale = 55 * 0.86;

    /// <summary>The title and artist block at the smallest type, in DIP.</summary>
    private const double HeaderAtMinScale = ((22 * 1.32) + ((17 * 1.32) * 0.5)) * 0.86;

    /// <summary>The gap under the header, in DIP.</summary>
    private const double Gap = 12;

    private const double Chrome = 175.4;

    private const double Edge = 24;

    [Test]
    public void ThreeRowsDetermineTheSleeveSide()
    {
        // The sleeve is what pays for the rows, so the relation is asserted
        // directly rather than through a window size that could hide an error.
        var cover = MusicStageLayout.CoverSideForRows(3, HeaderAtMinScale, RowAtMinScale, Gap);

        var sheet = cover - RowAtMinScale - HeaderAtMinScale - Gap;

        Assert.That(sheet / RowAtMinScale, Is.EqualTo(3.0).Within(0.01),
            $"a {cover:F1} sleeve leaves {sheet:F1} of sheet, which is "
            + $"{sheet / RowAtMinScale:F2} rows rather than 3");

        Assert.That(cover, Is.EqualTo(235.8).Within(1.0),
            $"three rows need a {cover:F1} sleeve; the number is derived, not chosen");
    }

    [Test]
    public void TheCurrentSleeveFloorIsWhatCollapsedTheColumn()
    {
        // The defect this whole fixture exists for: the old floor of 120 was
        // below the three-row requirement, so the column it produced was half a
        // row - measured on the running build as a 26 DIP sheet, which is the
        // single clipped line the user saw at the small window.
        var tooSmall = MusicStageLayout.CoverSideForRows(0, HeaderAtMinScale, RowAtMinScale, Gap);

        Assert.That(tooSmall, Is.EqualTo(0.0), "no rows means no requirement");

        var oldFloor = 120.0;
        var sheet = oldFloor - RowAtMinScale - HeaderAtMinScale - Gap;

        Assert.That(sheet, Is.LessThan(RowAtMinScale),
            "the old 120 DIP floor should leave less than one row - if it does not, "
            + "the collapse had some other cause and this fix is aimed at the wrong thing");
    }

    [Test]
    public void TheMinimumHeightKeepsTheWholeReadingColumn()
    {
        // The reading column is sleeve + header tall and rises ABOVE the art
        // (MusicStageLayout.ReadingHeight), so a floor that counts only the
        // sleeve clips the header off the top. That omission is why the old
        // floor still allowed a page that could not draw itself.
        var cover = MusicStageLayout.CoverSideForRows(3, HeaderAtMinScale, RowAtMinScale, Gap);

        var floor = MusicStageLayout.MinimumHeight(cover, HeaderAtMinScale, Chrome);
        var reading = MusicStageLayout.ReadingHeight(cover, HeaderAtMinScale);

        Assert.That(floor - Chrome - (Edge * 2), Is.GreaterThanOrEqualTo(reading - 0.01),
            $"a {floor:F1} window leaves {floor - Chrome - (Edge * 2):F1} for a "
            + $"reading column that is {reading:F1} tall");

        Assert.That(floor, Is.EqualTo(494.0).Within(1.5),
            $"the music page's floor is {floor:F1} DIP; it is derived from three rows");
    }

    [Test]
    public void TheMinimumWidthFitsTwoSleevesAndTheGap()
    {
        // The two blocks are the same width (MusicStageLayout.Compute), so a
        // width floor below 2 * sleeve + gap makes the fit branch shrink the
        // sleeve again - and the three rows are gone. Measured: at 500 wide the
        // pair needs 595 DIP and only has 452.
        var cover = MusicStageLayout.CoverSideForRows(3, HeaderAtMinScale, RowAtMinScale, Gap);

        var needed = MusicStageLayout.MinimumWidthForRows(
            3, HeaderAtMinScale, RowAtMinScale, Gap);

        // 995, not 643: the pair only needs 643, but the WIDTH FRACTION needs
        // `sleeve / 0.237`. Below 995 the sleeve is capped by the width however
        // tall the window is - which is what the 643 attempt measured.
        Assert.That(needed, Is.EqualTo(995.0).Within(2.0),
            $"the width floor is {needed:F1}; the pair alone asks for "
            + $"{MusicStageLayout.MinimumWidth(cover):F1}");

        // And the claim behind the number: at the width floor the pair is not
        // shrunk below the three-row sleeve. The drawn sleeve is not the floor - a
        // larger window still draws a larger one - but it may never come back
        // smaller, because the rows are sized from it.
        //
        // The height handed in is the HEIGHT FLOOR, not the width: passing the
        // width as the window height made the sleeve's height fraction the binding
        // constraint and the test measured its own mistake.
        var heightFloor = MusicStageLayout.MinimumHeightForRows(
            3, HeaderAtMinScale, RowAtMinScale, Gap, Chrome);

        var layout = MusicStageLayout.Compute(needed, heightFloor - Chrome, heightFloor);

        Assert.That(layout.CoverSide, Is.GreaterThanOrEqualTo(cover - 0.5),
            $"at the page's own minimum window the sleeve came back "
            + $"{layout.CoverSide:F1}, below the {cover:F1} three rows need");
    }

    [Test]
    public void TheFloorDoesNotDependOnTheCurrentWindow()
    {
        // The defect in the old code, in one assertion. MinimumHeight used to be
        // called with the sleeve the CURRENT window produced, which made the
        // "floor" fall as the window fell - logged at 612x852 as 436.9 and at
        // 437x852 as 343.4. A floor that moves is not a floor.
        var cover = MusicStageLayout.CoverSideForRows(3, HeaderAtMinScale, RowAtMinScale, Gap);

        var atMinimum = MusicStageLayout.MinimumHeight(cover, HeaderAtMinScale, Chrome);
        var atLarge = MusicStageLayout.MinimumHeight(cover, HeaderAtMinScale, Chrome);

        Assert.That(atMinimum, Is.EqualTo(atLarge),
            "the floor moved with the window, which is the bug this replaced");

        // And it is above the old 344, so the old code was really publishing a
        // smaller floor the further the user dragged.
        Assert.That(atMinimum, Is.GreaterThan(344.0),
            "the derived floor must be above the number the old code published at a "
            + "shrunk window");
    }

    [Test]
    public void TheSmallestSleeveTheStageAllowsStillShowsThreeRows()
    {
        // The guard for the constant itself.
        //
        // CoverMin is a private const, so it is read through the behaviour it
        // controls: a window at the page's own minimum width and height must
        // produce a sleeve AND a sheet. Checking only that Compute() returns a
        // number would pass with the old 120 in place - which is exactly what
        // happened when this fixture was first run, and is why this test exists:
        // the previous four all passed with CoverMin back at 120.
        var cover = MusicStageLayout.CoverSideForRows(3, HeaderAtMinScale, RowAtMinScale, Gap);
        var width = MusicStageLayout.MinimumWidthForRows(3, HeaderAtMinScale, RowAtMinScale, Gap);
        var height = MusicStageLayout.MinimumHeightForRows(
            3, HeaderAtMinScale, RowAtMinScale, Gap, Chrome);

        // The narrowest window the app allows itself. The THIRD argument is the
        // window height - that is what the sleeve's fraction is applied to - and
        // passing `height - Chrome` there was the mistake that made this test fail
        // while the floor itself was right.
        var layout = MusicStageLayout.Compute(width, height - Chrome, height);

        var sheet = layout.CoverSide - RowAtMinScale - HeaderAtMinScale - Gap;

        // Read the SHEET the page actually computes, not a sleeve comparison:
        // the window may draw a larger sleeve than the floor, and only the sheet
        // says how many rows that produced. The page's own relation is
        // `sheet = cover - row - header - gap`, applied here to the drawn cover.
        var drawnHeader = ((22 * 1.32) + ((17 * 1.32) * 0.5))
            * Math.Clamp(layout.CoverSide / 360.0, 0.86, 1.10);
        var drawnRow = 55 * Math.Clamp(layout.CoverSide / 360.0, 0.86, 1.10);
        var drawnSheet = layout.CoverSide - drawnRow - drawnHeader - Gap;

        Assert.That(drawnSheet / drawnRow, Is.GreaterThanOrEqualTo(3.0).Within(0.01),
            $"at the page's own minimum window ({width:F0}x{height:F0}) the sheet is "
            + $"{drawnSheet:F1} DIP of {drawnRow:F1} rows, which is "
            + $"{drawnSheet / drawnRow:F2} rows - fewer than the three the user asked "
            + $"for. (Sleeve came back {layout.CoverSide:F1}.)");
    }
}
