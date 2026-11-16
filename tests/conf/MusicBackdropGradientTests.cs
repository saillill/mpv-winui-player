using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The backdrop gradient, by number.
///
/// The page used to show a blurred copy of the cover, and every text colour
/// decision had to be taken after measuring that picture - which is how the
/// page ended up with a wall whose brightest column was 0.1944 and whose
/// darkest was 0.0213, a spread no single text colour clears 4.5:1 across.
/// A generated gradient removes the measurement: HCT tone is CIE L star, so
/// the luminance of every stop is known before a single pixel is drawn. These
/// tests hold that promise, not the implementation.
/// </summary>
[TestFixture]
public class MusicBackdropGradientTests
{
    private const uint Blue = 0xFF0B92D6u;
    private const uint Red = 0xFFDC1E1Eu;
    private const uint Green = 0xFF00A86Bu;
    private const uint Orange = 0xFFED7525u;
    private const uint Grey = 0xFF808080u;

    private static readonly uint[] Accents = [Blue, Red, Green, Orange];

    /// <summary>AA for normal-size text, the floor the lyric column already uses.</summary>
    private const double Floor = 4.5;

    [Test]
    public void EveryDarkStopCarriesWhiteTextAtAaOrBetter(
        [ValueSource(nameof(Accents))] uint accent)
    {
        var gradient = MusicBackdropGradient.For(accent, darkTheme: true);

        Assert.That(gradient.IsEmpty, Is.False);

        foreach (var stop in gradient.Stops)
        {
            Assert.That(
                LyricPalette.Contrast(0xFFFFFFFFu, stop.Argb),
                Is.GreaterThanOrEqualTo(Floor),
                $"stop at {stop.Offset} ({stop.Argb:X8})");
        }
    }

    [Test]
    public void EveryLightStopCarriesBlackTextAtAaOrBetter(
        [ValueSource(nameof(Accents))] uint accent)
    {
        var gradient = MusicBackdropGradient.For(accent, darkTheme: false);

        Assert.That(gradient.IsEmpty, Is.False);

        foreach (var stop in gradient.Stops)
        {
            Assert.That(
                LyricPalette.Contrast(0xFF000000u, stop.Argb),
                Is.GreaterThanOrEqualTo(Floor),
                $"stop at {stop.Offset} ({stop.Argb:X8})");
        }
    }

    [Test]
    public void TheReportedBoundsAreTheActualBoundsOfTheStops(
        [ValueSource(nameof(Accents))] uint accent)
    {
        foreach (var dark in new[] { true, false })
        {
            var gradient = MusicBackdropGradient.For(accent, dark);
            var lum = gradient.Stops.Select(s => LyricPalette.Luminance(s.Argb)).ToArray();

            Assert.That(gradient.DarkestLuminance, Is.EqualTo(lum.Min()).Within(1e-12));
            Assert.That(gradient.BrightestLuminance, Is.EqualTo(lum.Max()).Within(1e-12));
        }
    }

    /// <summary>
    /// The stops are three dots; the page is the whole surface between them.
    /// This samples the segments and asks the same question of every sample.
    ///
    /// Sampling in sRGB is the pessimistic case, and deliberately so. Relative
    /// luminance is a convex function of the sRGB channels, so an sRGB
    /// interpolation is at most a weighted average of the endpoints' luminances,
    /// which never rises above the brighter of the two. The brush itself
    /// interpolates in scRGB linear, which keeps luminance exactly between the
    /// two stops. So if the hard case passes, the painted case passes.
    /// </summary>
    [Test]
    public void EveryInterpolatedPixelCarriesThePagesOwnTextAtAaOrBetter(
        [ValueSource(nameof(Accents))] uint accent)
    {
        foreach (var dark in new[] { true, false })
        {
            var gradient = MusicBackdropGradient.For(accent, dark);
            var text = dark ? 0xFFFFFFFFu : 0xFF000000u;

            for (var i = 0; i + 1 < gradient.Stops.Count; i++)
            {
                var a = gradient.Stops[i];
                var b = gradient.Stops[i + 1];

                for (var step = 0; step <= 64; step++)
                {
                    var t = step / 64.0;
                    var contrast = LyricPalette.Contrast(text, Mix(a.Argb, b.Argb, t));

                    Assert.That(
                        contrast,
                        Is.GreaterThanOrEqualTo(Floor),
                        $"dark={dark} segment {i} at t={t:F3}: {contrast:F2}:1");
                }
            }
        }
    }

    [Test]
    public void ACoverWithNoUsableHueProducesNoGradient()
    {
        // Same rule the accent extraction already follows: a grey sleeve has
        // no hue to tint from, and three greys at three tones is just a
        // dirtier version of the page colour.
        Assert.That(MusicBackdropGradient.For(Grey, darkTheme: true).IsEmpty, Is.True);
        Assert.That(MusicBackdropGradient.For(Grey, darkTheme: false).IsEmpty, Is.True);
        Assert.That(MusicBackdropGradient.For(0x00000000u, darkTheme: true).IsEmpty, Is.True);
    }

    [Test]
    public void TheStopsAreOpaqueAndInOrder(
        [ValueSource(nameof(Accents))] uint accent)
    {
        var gradient = MusicBackdropGradient.For(accent, darkTheme: true);

        Assert.That(gradient.Stops.Count, Is.GreaterThanOrEqualTo(2));

        for (var i = 0; i < gradient.Stops.Count; i++)
        {
            Assert.That((gradient.Stops[i].Argb >> 24) & 0xFFu, Is.EqualTo(0xFFu));
            Assert.That(gradient.Stops[i].Offset, Is.InRange(0.0, 1.0));

            if (i > 0)
            {
                Assert.That(
                    gradient.Stops[i].Offset,
                    Is.GreaterThan(gradient.Stops[i - 1].Offset));
            }
        }

        Assert.That(gradient.Stops[0].Offset, Is.EqualTo(0.0));
        Assert.That(gradient.Stops[^1].Offset, Is.EqualTo(1.0));
    }

    [Test]
    public void TheTwoThemesAreNotTheSameGradient()
    {
        // A dark tone set painted on a light page would put a 5:1 wall under
        // black text - the bug the ordering exists to prevent.
        var dark = MusicBackdropGradient.For(Blue, darkTheme: true);
        var light = MusicBackdropGradient.For(Blue, darkTheme: false);

        Assert.That(
            dark.BrightestLuminance,
            Is.LessThan(light.DarkestLuminance),
            "the dark theme must stay entirely below the light theme");
    }

    private static uint Mix(uint first, uint second, double t)
    {
        uint Channel(int shift) =>
            (uint)Math.Round(
                (((first >> shift) & 0xFFu) * (1 - t)) + (((second >> shift) & 0xFFu) * t));

        return 0xFF000000u | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }
}
