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
    internal static BackdropGradient For(uint accentArgb, bool darkTheme)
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

        var palette = CorePalette.Of(accentArgb, Style.TonalSpot);

        var stops = darkTheme
            ? new[]
            {
                new GradientStop(0.0, Opaque(palette.Primary.Tone(DarkDark))),
                new GradientStop(MiddleOffset, Opaque(palette.Tertiary.Tone(DarkMiddle))),
                new GradientStop(1.0, Opaque(palette.Secondary.Tone(DarkBright))),
            }
            : new[]
            {
                new GradientStop(0.0, Opaque(palette.Primary.Tone(LightBright))),
                new GradientStop(MiddleOffset, Opaque(palette.Tertiary.Tone(LightMiddle))),
                new GradientStop(1.0, Opaque(palette.Secondary.Tone(LightDark))),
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

    private static uint Opaque(uint argb) => argb | 0xFF000000u;
}
