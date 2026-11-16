using System;
using System.Collections.Generic;
using MaterialColorUtilities.ColorAppearance;
using MaterialColorUtilities.Palettes;

namespace mpv_winui.Domains.Playback.Audio;

/// <summary>One colour on the backdrop, and where it sits along the diagonal.</summary>
/// <param name="Offset">0 at the top-left corner, 1 at the bottom-right.</param>
/// <param name="Argb">An opaque colour.</param>
internal readonly record struct GradientStop(double Offset, uint Argb);

/// <summary>
/// The painted backdrop as arithmetic: three colours and the luminance range
/// they span.
/// </summary>
/// <param name="DarkestLuminance">The darkest stop's relative luminance.</param>
/// <param name="BrightestLuminance">The brightest stop's relative luminance.</param>
internal readonly record struct BackdropGradient(
    IReadOnlyList<GradientStop> Stops,
    double DarkestLuminance,
    double BrightestLuminance)
{
    /// <summary>No accent to tint from; the page shows its own flat colour.</summary>
    public static readonly BackdropGradient Empty = new([], 0.0, 0.0);

    public bool IsEmpty => Stops.Count == 0;
}

/// <summary>
/// Turns a cover's accent colour into the large soft colour field the music
/// page sits on.
///
/// The page used to show a blurred copy of the cover under a same-colour scrim
/// at 0.42. That picture was honest but unmeasurable in advance: the wall was
/// 0.0213 in one corner and 0.1944 in the sky, and white text only reaches
/// 4.30:1 on the bright end while black text reaches 1.43:1 on the dark one.
/// No single text colour clears AA across that spread, which is why every
/// previous attempt at the problem moved the numbers around without settling
/// them.
///
/// A generated gradient has no such spread. Material's HCT is built so that
/// tone is CIE L star, which means the luminance of a stop is fixed by the
/// tone it was asked for - the same tone 44 is the same brightness whether the
/// cover was blue or red. So the ceiling is chosen once, here, and the text
/// colour solver downstream only has to look at two numbers.
///
/// The three pans are Material's own Primary / Tertiary / Secondary at one
/// tone each: same brightness, three hues, which is what reads as atmosphere
/// rather than as a photograph. Their chroma is lower than the cover's own
/// (TonalSpot pulls Primary to about 36, Tertiary to about 24, Secondary to
/// about 16) - the field sits behind text, it does not compete with the sleeve.
/// </summary>
internal static class MusicBackdropGradient
{
    /// <summary>
    /// Where the middle stop sits. Not 0.5: a field split dead centre reads as
    /// two halves, while an off-centre one reads as light coming from a corner.
    /// </summary>
    internal const double MiddleOffset = 0.55;

    /// <summary>Tones for a dark page, darkest first.</summary>
    /// <remarks>
    /// The bright end is 44 and not 46: white text needs the composited
    /// luminance at or under 0.1833 for 4.5:1, which is tone 49.9, and 44 is
    /// where the margin is still 1.07 (5.57:1) instead of 0.05. The two darker
    /// stops (22, 30) are 12.33:1 and 9.35:1 and exist for depth, not for
    /// legibility.
    /// </remarks>
    internal const uint DarkDark = 22;
    internal const uint DarkMiddle = 30;
    internal const uint DarkBright = 44;

    /// <summary>Tones for a light page, brightest first.</summary>
    /// <remarks>
    /// Mirrored: black text needs the composited luminance at or over 0.1750,
    /// which is tone 48.9, and the darkest stop here is 62 (7.08:1) rather
    /// than 52 (5.03:1) so the light theme keeps the same kind of margin.
    /// </remarks>
    internal const uint LightBright = 92;
    internal const uint LightMiddle = 74;
    internal const uint LightDark = 62;

    /// <summary>
    /// The gradient for an accent, or <see cref="BackdropGradient.Empty"/> when
    /// the accent has no hue worth spreading.
    /// </summary>
    /// <param name="accentArgb">The scored accent from
    /// <see cref="AlbumColorExtractor"/>, or 0 when there was none.</param>
    /// <param name="darkTheme">Which tonal band the page is currently on.</param>
    internal static BackdropGradient For(uint accentArgb, bool darkTheme) =>
        For(accentArgb, secondArgb: 0u, darkTheme);

    /// <summary>
    /// The gradient for a sleeve, using the two hues the sleeve actually contains.
    /// </summary>
    /// <param name="accentArgb">The scored accent.</param>
    /// <param name="secondArgb">A second scored hue from the same sleeve, or 0
    /// when it yielded only one.</param>
    /// <param name="darkTheme">Which tonal band the page is currently on.</param>
    /// <remarks>
    /// **The hues are the sleeve's own, and that is the whole point.** An earlier
    /// version built the field from Material's TonalSpot scheme, which rotates the
    /// accent into three related hues - and that rotation is what made the page
    /// look invented. MEASURED: a blue sleeve at hue 244 produced a middle stop at
    /// hue 304, i.e. magenta, at the offset where the gradient is widest; a teal
    /// sleeve at 175 produced a middle stop at 236, i.e. blue-violet. Neither hue
    /// exists anywhere in the artwork the user is looking at, so the field reads as
    /// somebody else's colour scheme.
    ///
    /// With two scored colours the field simply spans them: the first hue at one
    /// end, the second at the other, their mix at the middle. With one, all three
    /// stops are that hue and the field is a brightness ramp - which is what a
    /// single-colour sleeve should give.
    ///
    /// Chroma is capped rather than taken raw. A scored colour can sit at chroma 60,
    /// and a 60-chroma field behind text is a wall of paint; the reference players
    /// keep the field noticeably greyer than the artwork. Cap, not scale, so a
    /// muted sleeve keeps its own mutedness instead of being pushed up to the cap.
    /// </remarks>
    internal static BackdropGradient For(uint accentArgb, uint secondArgb, bool darkTheme)
    {
        if (accentArgb == 0)
        {
            return BackdropGradient.Empty;
        }

        var accent = Hct.FromInt(accentArgb);

        if (accent.Chroma < LyricPalette.MinAccentChroma)
        {
            // Same rule the accent already follows: below this chroma the
            // colour is a grey, and three greys at three tones is just a
            // dirtier version of the page colour.
            return BackdropGradient.Empty;
        }

        var second = secondArgb == 0 ? null : Hct.FromInt(secondArgb);

        if (second is { } candidate
            && (candidate.Chroma < LyricPalette.MinAccentChroma
                || HueDistance(candidate.Hue, accent.Hue) < MinSecondHueGap))
        {
            // Not a second colour: either a grey, or the same hue again.
            second = null;
        }

        var stops = darkTheme
            ? new[]
            {
                new GradientStop(0.0, AtTone(accent, DarkDark)),
                new GradientStop(MiddleOffset, AtTone(accent, DarkMiddle)),
                new GradientStop(1.0, AtTone(second ?? accent, DarkBright)),
            }
            : new[]
            {
                new GradientStop(0.0, AtTone(accent, LightBright)),
                new GradientStop(MiddleOffset, Middle(accent, second, LightMiddle)),
                new GradientStop(1.0, AtTone(second ?? accent, LightDark)),
            };

        var darkest = double.MaxValue;
        var brightest = double.MinValue;

        foreach (var stop in stops)
        {
            var luminance = LyricPalette.Luminance(stop.Argb);

            darkest = Math.Min(darkest, luminance);
            brightest = Math.Max(brightest, luminance);
        }

        return new BackdropGradient(stops, darkest, brightest);
    }

    /// <summary>
    /// How far apart two hues must be to be treated as two colours.
    ///
    /// The same 30 degrees the extractor uses, restated here because this file is
    /// the one that decides what the field looks like, and it must not depend on
    /// the caller having applied the rule.
    /// </summary>
    private const double MinSecondHueGap = 30.0;

    /// <summary>
    /// The highest chroma a field stop may carry.
    ///
    /// 22, measured off the reference rather than guessed. The QQ capture's
    /// background has a saturation median of 28 and peaks at 39; our first attempt
    /// with a cap of 40 measured median 57 and peaked at 97, which reads as a wash
    /// of paint rather than as light in the room. The sleeve itself stays as
    /// saturated as it is - only the field behind the words is held back.
    /// </summary>
    private const double MaxFieldChroma = 22.0;

    /// <summary>One hue at one tone, with the field's chroma ceiling applied.</summary>
    private static uint AtTone(MaterialColorUtilities.ColorAppearance.Hct color, uint tone) =>
        Opaque(MaterialColorUtilities.ColorAppearance.Hct
            .From(color.Hue, Math.Min(color.Chroma, MaxFieldChroma), tone)
            .ToInt());

    /// <summary>
    /// The middle stop: between the two hues, and between their tones.
    ///
    /// Taking the average hue would be wrong across the 0/360 seam and wrong in
    /// spirit too - a hue halfway between teal and red is a muddy brown nobody sees
    /// in the sleeve. So the middle stop walks the SECOND hue only when there is
    /// one, and otherwise stays on the first. The spread between the ends is what
    /// carries the two-colour read; the middle is where they meet.
    /// </summary>
    private static uint Middle(
        MaterialColorUtilities.ColorAppearance.Hct accent,
        MaterialColorUtilities.ColorAppearance.Hct? second,
        uint tone)
    {
        if (second is not { } other)
        {
            return AtTone(accent, tone);
        }

        // Halfway along the shorter arc, in the direction the two hues are apart.
        var delta = other.Hue - accent.Hue;

        if (delta > 180.0)
        {
            delta -= 360.0;
        }
        else if (delta < -180.0)
        {
            delta += 360.0;
        }

        var hue = accent.Hue + (delta * 0.5);

        if (hue < 0)
        {
            hue += 360.0;
        }
        else if (hue >= 360.0)
        {
            hue -= 360.0;
        }

        var chroma = Math.Min(Math.Max(accent.Chroma, other.Chroma), MaxFieldChroma);

        return Opaque(MaterialColorUtilities.ColorAppearance.Hct.From(hue, chroma, tone).ToInt());
    }

    /// <summary>Shortest distance between two hues, in degrees, 0..180.</summary>
    private static double HueDistance(double first, double second)
    {
        var delta = Math.Abs(first - second) % 360.0;

        return delta > 180.0 ? 360.0 - delta : delta;
    }

    private static uint Opaque(uint argb) => argb | 0xFF000000u;
}
