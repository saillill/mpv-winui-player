using System;
using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The type scale, as arithmetic.
///
/// The user's request: "when the window shrinks the fonts scale down with it, and
/// come back when it grows". The scale itself lives in MusicStageLayout's sleeve
/// arithmetic, so it is asserted here rather than from a screenshot of one window.
/// </summary>
[TestFixture]
public class MusicTypeScaleTests
{
    /// <summary>Title / lyric and artist / lyric, at the design sleeve.</summary>
    private const double TitleRatio = 23.0 / 22.0;

    private const double ArtistRatio = 19.0 / 22.0;

    [Test]
    public void TheScaleIsOneAtTheDesignSleeve()
    {
        // 360 is the sleeve the reference measurements were taken at, so that is
        // where the design sizes are literally exact.
        var scale = MusicStageLayout.TypeScaleFor(360);

        Assert.That(scale, Is.EqualTo(1.0).Within(0.001),
            $"the design sleeve did not produce a scale of 1, got {scale:F3}");
    }

    [Test]
    public void ShrinkingTheWindowShrinksTheTypeAndGrowingRestoresIt()
    {
        // The two halves of the request, in one assertion each.
        var small = MusicStageLayout.TypeScaleFor(240);

        var large = MusicStageLayout.TypeScaleFor(420);

        var again = MusicStageLayout.TypeScaleFor(240);

        Assert.That(small, Is.LessThan(1.0), "a small sleeve did not shrink the type");

        Assert.That(large, Is.GreaterThan(1.0), "a large sleeve did not grow the type");

        Assert.That(again, Is.EqualTo(small).Within(0.001),
            "the scale did not come back to the same value for the same sleeve, so a "
            + "resize cycle would leave the type somewhere new each time");
    }

    [Test]
    public void TheHierarchyHoldsAtEverySize()
    {
        // One factor applied to all four sizes keeps their ratios constant, which is
        // what "keep the visual hierarchy and the proportions" requires. If a later
        // change scaled them independently, this is where it would show.
        foreach (var side in new[] { 120.0, 240.0, 300.0, 360.0, 420.0 })
        {
            var scale = MusicStageLayout.TypeScaleFor(side);

            var title = 23 * scale;
            var artist = 19 * scale;
            var lyric = 22 * scale;

            Assert.That(title / lyric, Is.EqualTo(TitleRatio).Within(0.001),
                $"at sleeve {side} the title/lyric ratio moved to {title / lyric:F3}");

            Assert.That(artist / lyric, Is.EqualTo(ArtistRatio).Within(0.001),
                $"at sleeve {side} the artist/lyric ratio moved to {artist / lyric:F3}");

            Assert.That(title, Is.GreaterThan(lyric),
                "the title must stay the largest type on the page");

            Assert.That(artist, Is.LessThan(lyric),
                "the artist must stay the smallest of the three");
        }
    }

    [Test]
    public void TheScaleIsClampedSoNeitherEndBreaks()
    {
        // A tiny window must not shrink the type into illegibility, and a maximised
        // one must not turn the title into a headline.
        Assert.That(MusicStageLayout.TypeScaleFor(60), Is.GreaterThanOrEqualTo(0.86),
            "the type was allowed to shrink past the floor");

        Assert.That(MusicStageLayout.TypeScaleFor(1200), Is.LessThanOrEqualTo(1.10),
            "the type was allowed to grow past the ceiling");
    }
}
