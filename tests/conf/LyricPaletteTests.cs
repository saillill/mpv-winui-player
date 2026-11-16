using System;
using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The lyric text colours, by number.
///
/// Both colours are derived from the wall the words sit on, because that wall is a
/// blurred sleeve and can be anything from black to nearly white. The claims worth
/// testing are therefore invariants rather than hex values: every line clears its
/// floor on every wall, the accent survives as a colour instead of being greyed out,
/// and the two roles never collapse into the same value.
/// </summary>
[TestFixture]
public class LyricPaletteTests
{
    /// <summary>The accent a measured sleeve yielded: #FF0499DD, a mid blue.</summary>
    private const uint SleeveAccent = 0xFF0499DDu;

    /// <summary>
    /// The WCAG figures the palette is written against: 3:1 for the playing line,
    /// which is large text, and 4.5:1 for the rest. The small shortfall from the
    /// nominal figures absorbs 8-bit rounding.
    /// </summary>
    private const double ActiveFloor = 2.99;
    private const double OtherFloor = 4.49;

    /// <summary>Accents that between them cover bright, dark, and grey.</summary>
    private static readonly uint[] Accents =
    {
        0u, SleeveAccent, 0xFFFFD232u, 0xFF1A1A5Eu, 0xFFE8F0FFu, 0xFF808080u, 0xFF000A40u,
    };

    /// <summary>The wall as the palette sees it: a grey of the given luminance.</summary>
    private static uint Wall(double luminance)
    {
        var channel = (byte)Math.Round(SrgbFromLinear(luminance) * 255.0);

        return 0xFF000000u | ((uint)channel << 16) | ((uint)channel << 8) | channel;
    }

    private static double SrgbFromLinear(double value) =>
        value <= 0.0031308 ? value * 12.92 : (1.055 * Math.Pow(value, 1.0 / 2.4)) - 0.055;

    [Test]
    public void EveryLineClearsItsFloorOnEveryWall()
    {
        // The wall spans black to nearly white; the floors have to hold across all
        // of it, not just on the one sleeve that happened to be measured.
        for (var i = 0; i <= 400; i++)
        {
            var wall = i / 400.0;
            var surface = Wall(wall);

            foreach (var accent in Accents)
            {
                var colors = LyricPalette.For(wall, accent);

                Assert.That(
                    LyricPalette.Contrast(colors.Current, surface),
                    Is.GreaterThanOrEqualTo(ActiveFloor),
                    $"active line on a wall of {wall:0.000} with accent {accent:X8}");

                Assert.That(
                    LyricPalette.Contrast(colors.Other, surface),
                    Is.GreaterThanOrEqualTo(OtherFloor),
                    $"inactive line on a wall of {wall:0.000}");
            }
        }
    }

    [Test]
    public void TheMeasuredSleeveKeepsItsOwnAccent()
    {
        // The one sleeve that was actually measured leaves a wall around 0.056. Its
        // accent already reads there, so it has to come back untouched rather than
        // being walked to some paler tone.
        var colors = LyricPalette.For(0.056, SleeveAccent);

        Assert.That(colors.Current, Is.EqualTo(SleeveAccent));
    }

    [Test]
    public void ThePlayingLineKeepsItsChromaEvenWhenItCannotOutReadTheGreys()
    {
        // The floor on the playing line is deliberately the large-text 3:1 and not
        // the neighbours' 4.5:1. Raising it was tried, measured, and reverted: on a
        // mid wall the accent walked to HCT tone 94 and its chroma collapsed from
        // 53.9 to 14.7, so the line cleared every contrast check and stopped looking
        // like the sleeve. Saturation and luminance contrast pull against each other;
        // the page keeps the colour and accepts that a pale wall's grey neighbours can
        // carry more luminance contrast than a saturated line does. The second cue is
        // weight, not brightness.
        var colors = LyricPalette.For(0.147, SleeveAccent);
        var active = MaterialColorUtilities.ColorAppearance.Hct.FromInt(colors.Current);
        var source = MaterialColorUtilities.ColorAppearance.Hct.FromInt(SleeveAccent);

        Assert.That(active.Hue, Is.EqualTo(source.Hue).Within(2.0), "still the sleeve's blue");
        Assert.That(active.Chroma, Is.GreaterThan(30.0), "the line has to stay a colour");
    }

    [Test]
    public void AnAccentThatCannotReadIsMovedAlongItsOwnHue()
    {
        // A navy accent on a near-black wall cannot be used as-is. It has to come
        // back lighter, at the same hue and chroma - not as a grey, and not as some
        // other colour that merely happens to have enough contrast.
        const uint accent = 0xFF000A40u;
        var moved = LyricPalette.Active(0.005, accent);

        var before = MaterialColorUtilities.ColorAppearance.Hct.FromInt(accent);
        var after = MaterialColorUtilities.ColorAppearance.Hct.FromInt(moved);

        Assert.That(after.Tone, Is.GreaterThan(before.Tone), "the line should move away from a dark wall");
        Assert.That(after.Hue, Is.EqualTo(before.Hue).Within(1.0), "hue is what makes it the sleeve's colour");
        Assert.That(after.Chroma, Is.EqualTo(before.Chroma).Within(1.5));
        Assert.That(LyricPalette.Contrast(moved, Wall(0.005)), Is.GreaterThanOrEqualTo(ActiveFloor));
    }

    [Test]
    public void AGreyAccentIsNotUsedAsAColour()
    {
        // A sleeve whose accent is a near-neutral grey would otherwise paint the
        // playing line the same colour as its neighbours, leaving no cue at all.
        var withGrey = LyricPalette.For(0.056, 0xFF808080u);
        var without = LyricPalette.For(0.056, 0u);

        Assert.That(withGrey.Current, Is.EqualTo(without.Current));
    }

    [Test]
    public void TheTwoRolesNeverCollapse()
    {
        // If the playing line and the other lines ever came out the same colour the
        // list would lose its only cue for which line is playing.
        for (var i = 0; i <= 200; i++)
        {
            var wall = i / 200.0;

            foreach (var accent in Accents)
            {
                var colors = LyricPalette.For(wall, accent);

                Assert.That(colors.Other, Is.Not.EqualTo(colors.Current), $"wall {wall:0.000}, accent {accent:X8}");
            }
        }
    }

    [Test]
    public void TheInactiveGreySitsOnTheSameSideAsTheText()
    {
        // On a light wall the inactive grey must be darker than nothing but lighter
        // than the wall; on a dark wall the reverse. Getting this backwards inverts
        // the hierarchy: the quiet lines would read louder than the playing one.
        var bright = LyricPalette.For(0.70, SleeveAccent);
        Assert.That(LyricPalette.Luminance(bright.Other), Is.LessThan(0.70), "inactive grey should be darker than a bright wall");
        Assert.That(LyricPalette.Luminance(bright.Current), Is.LessThan(0.70), "active line should be darker than a bright wall");

        var dark = LyricPalette.For(0.02, SleeveAccent);
        Assert.That(LyricPalette.Luminance(dark.Other), Is.GreaterThan(0.02), "inactive grey should be lighter than a dark wall");
        Assert.That(LyricPalette.Luminance(dark.Current), Is.GreaterThan(0.02), "active line should be lighter than a dark wall");
    }

    [Test]
    public void WithoutAnAccentTheLinesStillWork()
    {
        // A sleeve that yielded no colour still gets a readable page: white on a
        // dark wall, black on a bright one, and a dimmer grey alongside each.
        var dark = LyricPalette.For(0.02, 0u);
        var bright = LyricPalette.For(0.70, 0u);

        Assert.That(dark.Current, Is.EqualTo(0xFFFFFFFFu));
        Assert.That(bright.Current, Is.EqualTo(0xFF000000u));
        Assert.That(dark.Other, Is.Not.EqualTo(dark.Current));
        Assert.That(bright.Other, Is.Not.EqualTo(bright.Current));
    }

    [Test]
    public void AnUnmeasurableWallFallsBackInsteadOfThrowing()
    {
        // The wall luminance comes from a bitmap analysis that divides by the pixel
        // count. A NaN must not become a NaN colour, and an out-of-range value must
        // not escape the [0,1] the formulas assume.
        foreach (var wall in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -5.0, 7.0 })
        {
            var colors = LyricPalette.For(wall, SleeveAccent);

            Assert.That(colors.Current >> 24, Is.EqualTo(0xFFu), $"alpha for wall {wall}");
            Assert.That(colors.Other >> 24, Is.EqualTo(0xFFu), $"alpha for wall {wall}");
        }
    }
}
