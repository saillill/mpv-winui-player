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

    /// <summary>
    /// The field has to be made of hues the sleeve actually contains.
    ///
    /// This is the claim the page failed before: the gradient rotated the accent
    /// through Material's TonalSpot, so a blue sleeve (hue 244) came back hue 304 -
    /// magenta - at the middle stop, where the gradient is widest. A person looking
    /// at the result says "that is not the colour of my album", and they are right:
    /// the hue was not in the picture.
    ///
    /// Both shapes are checked, because they take different code paths: a sleeve
    /// with one hue, and a sleeve with two. An earlier version of this test only
    /// covered the single-hue case, and a rotated middle stop survived it.
    /// </summary>
    [Test]
    public void EveryHueInTheFieldComesFromTheAccentItself()
    {
        var pairs = new (uint Accent, uint Second)[]
        {
            (Blue, 0u), (Red, 0u), (Green, 0u), (Orange, 0u),
            (Blue, Red), (Green, Orange), (Blue, Green),
        };

        // The same hue must appear at ALL THREE stops, including the middle one,
        // unless a second sleeve hue is in play - in which case the middle is
        // between the two and still within reach of both.
        foreach (var (accent, second) in pairs)
        {
            foreach (var dark in new[] { true, false })
            {
                var gradient = MusicBackdropGradient.For(accent, second, dark);
                var accentHue = MaterialColorUtilities.ColorAppearance.Hct.FromInt(accent).Hue;
                var secondHue = second == 0
                    ? accentHue
                    : MaterialColorUtilities.ColorAppearance.Hct.FromInt(second).Hue;

                foreach (var stop in gradient.Stops)
                {
                    var hue = MaterialColorUtilities.ColorAppearance.Hct.FromInt(stop.Argb).Hue;

                    var toAccent = Arc(hue, accentHue);
                    var toSecond = Arc(hue, secondHue);

                    // Within 12 degrees of one of the sleeve's two hues, or of the
                    // arc between them. "60 degrees off the only hue" - what the
                    // TonalSpot rotation produced - fails this.
                    var arc = Arc(accentHue, secondHue);
                    var withinArc = second != 0 && toAccent + toSecond <= arc + 24.0;

                    Assert.That(toAccent < 12.0 || toSecond < 12.0 || withinArc, Is.True,
                        $"accent {accent:X8} second {second:X8} ({dark}) produced a stop at "
                        + $"hue {hue:F0}: {toAccent:F0} from the accent, {toSecond:F0} from "
                        + $"the second hue, outside the {arc:F0}-degree arc between them");
                }
            }
        }
    }

    /// <summary>Shortest distance between two hues, in degrees.</summary>
    private static double Arc(double first, double second)
    {
        var delta = Math.Abs(first - second) % 360.0;

        return delta > 180.0 ? 360.0 - delta : delta;
    }

    [Test]
    public void ASecondHueIsUsedWhenTheSleeveHasOne()
    {
        // The Evangelion sleeve yields teal 175 and red 27 as two scored colours.
        // Given both, the field should span them; given only the first, it must
        // stay on that one hue rather than inventing a third.
        const uint Teal = 0xFF37D3AEu;
        const uint Red = 0xFFCF5645u;

        var single = MusicBackdropGradient.For(Teal, darkTheme: true);
        var paired = MusicBackdropGradient.For(Teal, Red, darkTheme: true);

        Assert.That(single.IsEmpty, Is.False);
        Assert.That(paired.IsEmpty, Is.False);

        var singleHues = single.Stops
            .Select(s => MaterialColorUtilities.ColorAppearance.Hct.FromInt(s.Argb).Hue)
            .ToArray();

        var pairedHues = paired.Stops
            .Select(s => MaterialColorUtilities.ColorAppearance.Hct.FromInt(s.Argb).Hue)
            .ToArray();

        Assert.That(singleHues.Max() - singleHues.Min(), Is.LessThan(12.0),
            "one accent should give one hue");

        // With a second hue the middle stop moves onto it, so the spread is the
        // distance between the two sleeve colours.
        Assert.That(pairedHues.Max() - pairedHues.Min(), Is.GreaterThan(100.0),
            $"a second hue of 148 degrees away produced a spread of only "
            + $"{pairedHues.Max() - pairedHues.Min():F0} degrees");
    }

    [Test]
    public void ThePairedFieldStillCarriesTextAtAaOrBetter()
    {
        // The second hue must not cost legibility: it is a different HUE, not a
        // different tone, so the contrast ceiling is unchanged.
        foreach (var dark in new[] { true, false })
        {
            var gradient = MusicBackdropGradient.For(Blue, Red, dark);
            var text = dark ? 0xFFFFFFFFu : 0xFF000000u;

            foreach (var stop in gradient.Stops)
            {
                Assert.That(
                    LyricPalette.Contrast(text, stop.Argb),
                    Is.GreaterThanOrEqualTo(Floor),
                    $"dark={dark} stop {stop.Argb:X8}");
            }
        }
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
