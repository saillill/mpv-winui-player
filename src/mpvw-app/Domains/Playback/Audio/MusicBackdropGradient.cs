using System;
using System.Collections.Generic;
using MaterialColorUtilities.ColorAppearance;

namespace mpv_winui.Domains.Playback.Audio;

/// <summary>One colour on the backdrop, and where it sits along the diagonal.</summary>
/// <param name="Offset">0 at the bottom-left corner, 1 at the top-right.</param>
/// <param name="Argb">An opaque colour.</param>
internal readonly record struct GradientStop(double Offset, uint Argb);

/// <summary>
/// The painted backdrop as arithmetic: the stops plus the luminance range they
/// span.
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
/// Turns a cover's two hues into the large soft colour field the music page
/// sits on.
///
/// Two corners, not three stops. The field runs from the bottom-left corner to
/// the top-right, and each corner carries one hue the sleeve actually contains.
/// The middle is whatever the compositor blends between them - never a colour
/// this file computes, which is the whole point.
///
/// The version before this one put a third stop at 0.55, in the middle of the
/// page, and gave it the AVERAGE of the two hues. On a blue-and-gold sleeve that
/// average is green: measured on the sleeve at hue 237 and 66, the middle stop
/// came out at 154, a hue that appears nowhere in the artwork. The page read as
/// somebody else's colour scheme, and the user said so - "it is not using the
/// cover's colours". Nothing was wrong with the extractor; the mistake was
/// inventing a colour and painting it where the gradient is widest.
///
/// The two corners are also what the reference players do: QQ Music's own
/// playing page is a two-hue diagonal with one corner lit, which is why it reads
/// as light falling across the room rather than as a flat tint.
///
/// NOTE ON PRIOR ART. Tauon, Feishin, Dopamine and the Untamed player all solve
/// this problem, and their approaches were read before writing this file. None
/// is copied: Tauon is GPL-3.0, Dopamine is GPL-3.0 and Untamed is AGPL-3.0,
/// while this program is LGPL-2.1, so their code cannot be linked into it. What
/// was taken is the shape of the algorithm - quantise the sleeve, cluster its
/// chromatic colours by hue, and give the two strongest clusters one surface
/// each - which is the part that is an idea rather than an expression.
/// </summary>
internal static class MusicBackdropGradient
{
    /// <summary>
    /// The bottom-left corner's tone, per theme.
    ///
    /// <para>A dark page puts its colour in the lit corner and lets the other go
    /// dark; a light page does the opposite, so the same two hues read as light
    /// falling from opposite directions depending on the theme.</para>
    ///
    /// <para><b>The light band used to be 92 / 74 / 62 and measured 0.31 to 0.78
    /// relative luminance against the reference's 0.93 to 0.99.</b> That is what
    /// "the background is too dark" meant, and it was a fact about these numbers
    /// rather than about the extractor: HCT tone 62 is 0.31 luminance no matter
    /// what hue it is asked about. The band is now 93 to 98, which measures 0.83
    /// to 0.95: a mean of 0.89 against the reference's 0.96, and the coloured
    /// corner is where the remaining difference lives.</para>
    ///
    /// <para>Not higher, even though the reference's own darkest corner measures
    /// 0.93: <b>HCT cannot hold chroma at high tone, and that is the whole reason
    /// this pair is where it is.</b> Measured for this sleeve's two hues - blue 242
    /// and gold 66, at the field's chroma ceiling of 22:</para>
    ///
    /// <code>
    ///   tone   blue chroma / luminance    gold chroma / luminance
    ///    92         18.6 / 0.808              12.7 / 0.805
    ///    93         16.5 / 0.829              10.9 / 0.831
    ///    95         13.2 / 0.878               7.3 / 0.878
    ///    97          8.8 / 0.923               3.6 / 0.927
    ///    98          6.4 / 0.952               1.9 / 0.949
    /// </code>
    ///
    /// <para>An earlier attempt used 93 / 98 and the top-right corner came back at
    /// gold chroma 1.9 - a warm white. The field was light and had lost one of its
    /// two colours, which is half of what the user asked for. 92 is the tone where
    /// both hues still read as themselves.</para>
    /// </summary>
    internal const uint LightBottomTone = 92;

    /// <summary>
    /// The top-right corner's tone on a light page.
    ///
    /// <para>95, not 98, for the reason above: gold at 98 is chroma 1.9 and
    /// invisible, while at 95 it is 7.3 - a cream that reads as the sleeve's own
    /// warmth rather than as white. The corner is still the light end of the field
    /// (0.878 against the other corner's 0.808), so the page still has a
    /// direction.</para>
    ///
    /// <para>This is the honest trade: the reference reaches 0.99 because its
    /// sleeve is a pale photograph and its field is nearly white. Ours has to show
    /// a colour, and in HCT a colour at tone 99 is not a colour.</para>
    /// </summary>
    internal const uint LightTopTone = 95;

    /// <summary>
    /// The bottom-left corner's tone on a dark page. Lifted from 22 (0.025
    /// luminance) to 26, where the hue reads and white text still clears 11:1.
    /// </summary>
    internal const uint DarkBottomTone = 26;

    /// <summary>The top-right corner's tone on a dark page: the darkest end.</summary>
    internal const uint DarkTopTone = 16;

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

    /// <summary>
    /// How far apart two hues must be to be treated as two colours.
    ///
    /// The same 30 degrees the extractor uses, restated here because this file is
    /// the one that decides what the field looks like, and it must not depend on
    /// the caller having applied the rule.
    /// </summary>
    private const double MinSecondHueGap = 30.0;

    /// <summary>
    /// The field for an accent, or <see cref="BackdropGradient.Empty"/> when the
    /// accent has no hue worth spreading.
    /// </summary>
    /// <param name="accentArgb">The scored accent from
    /// <see cref="AlbumColorExtractor"/>, or 0 when there was none.</param>
    /// <param name="darkTheme">Which tonal band the page is currently on.</param>
    internal static BackdropGradient For(uint accentArgb, bool darkTheme) =>
        For(accentArgb, secondArgb: 0u, darkTheme);

    /// <summary>
    /// The field for a sleeve, using the two hues the sleeve actually contains:
    /// the first at the bottom-left corner, the second at the top-right.
    /// </summary>
    /// <param name="accentArgb">The scored accent - the hue with the most hold on
    /// the artwork.</param>
    /// <param name="secondArgb">A second scored hue from the same sleeve, or 0
    /// when it yielded only one.</param>
    /// <param name="darkTheme">Which tonal band the page is currently on.</param>
    /// <remarks>
    /// With one hue the field is a brightness ramp on that hue, which is what a
    /// single-colour sleeve should give: dim in one corner, bright in the other.
    /// With two, each corner gets one and the compositor blends between them.
    ///
    /// Chroma is capped rather than taken raw. A scored colour can sit at chroma
    /// 60, and a 60-chroma field behind text is a wall of paint; the reference
    /// players keep the field noticeably greyer than the artwork. Cap, not scale,
    /// so a muted sleeve keeps its own mutedness instead of being pushed up to
    /// the cap.
    ///
    /// The cap has a second effect that is worth knowing about, because it is
    /// what makes the two-hue case readable at all: HCT cannot hold high chroma at
    /// high tone. A gold sleeve hue at tone 98 tops out at chroma 1.9, while a blue
    /// one still holds 6.4. So on a light page the brightest corner is nearly the
    /// page colour for every hue, and the colour lives in the darker corner -
    /// which is exactly the asymmetry the reference has.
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
            // colour is a grey, and a grey ramp is just a dirtier version of
            // the page colour.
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

        var bottomTone = darkTheme ? DarkBottomTone : LightBottomTone;
        var topTone = darkTheme ? DarkTopTone : LightTopTone;

        var stops = new[]
        {
            new GradientStop(0.0, AtTone(accent, bottomTone)),
            new GradientStop(1.0, AtTone(second ?? accent, topTone)),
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

    /// <summary>One hue at one tone, with the field's chroma ceiling applied.</summary>
    private static uint AtTone(Hct color, uint tone) =>
        Opaque(Hct.From(color.Hue, Math.Min(color.Chroma, MaxFieldChroma), tone).ToInt());

    /// <summary>Shortest distance between two hues, in degrees, 0..180.</summary>
    private static double HueDistance(double first, double second)
    {
        var delta = Math.Abs(first - second) % 360.0;

        return delta > 180.0 ? 360.0 - delta : delta;
    }

    private static uint Opaque(uint argb) => argb | 0xFF000000u;
}
