using System;
using System.Collections.Generic;
using MaterialColorUtilities.ColorAppearance;
using MaterialColorUtilities.Quantize;
using MaterialColorUtilities.Score;
using MaterialColorUtilities.Utils;

namespace mpv_winui.Domains.Playback.Audio;

/// <summary>
/// Picks the colour a page should take from its cover art.
///
/// The arithmetic is Google's, not this file's. Material Color Utilities
/// publishes the extraction pipeline used by Material You, and the two halves of
/// it are the two halves here:
///
///  * <b>Quantise</b> with Celebi: Wu's algorithm proposes starting centroids,
///    then weighted K-means refines them (M. Emre Celebi, "Improving the
///    Performance of K-Means for Color Quantization", 2011). The output is a
///    population per representative colour.
///  * <b>Score</b>: each representative is converted to HCT and scored by
///    <c>proportion * 0.7 + chroma_term</c>, where the chroma term rewards
///    colours near a target chroma of 48 and penalises ones far from it, with
///    cutoffs that drop near-greys (chroma below 5) and rare colours (under 1%
///    of the image) before scoring. Finally the winners are thinned so no two
///    are within a shrinking hue distance of each other.
///
/// That second step is the reason this replaced a plain dominant-bucket
/// histogram: a large dull field legitimately has the most pixels, and scoring
/// is what lets a small saturated accent beat it, which is the colour a person
/// names when asked what an album cover looks like.
///
/// The file stays on the BCL plus that one package so the test project, which
/// links it into a plain net10.0 target, can assert it by number.
/// </summary>
internal static class AlbumColorExtractor
{
    /// <summary>
    /// A colour and the tint that goes with it.
    /// </summary>
    /// <param name="Accent">The scored seed colour, at full saturation for its
    /// hue. Used for glyphs, bars and the lyric highlight.</param>
    /// <param name="Surface">The same hue pulled down to the tonal band a page
    /// background lives in, so light text can sit on it.</param>
    /// <param name="Second">A second hue from the same sleeve, or 0 when the
    /// sleeve yielded only one.</param>
    internal readonly record struct Palette(uint Accent, uint Surface, uint Second = 0u);

    /// <summary>What a cover with nothing usable in it falls back to.</summary>
    internal static readonly Palette None = new(0x00000000u, 0x00000000u);

    /// <summary>
    /// How many representative colours the quantiser is asked for.
    ///
    /// 128 is what the reference implementation passes for image extraction. The
    /// quantiser is bounded by the number of distinct colours as well, so a flat
    /// image costs one iteration either way.
    /// </summary>
    private const uint MaxQuantizedColors = 128;

    /// <summary>Where the surface tone lands, on Material's 0..100 tone scale.</summary>
    private const uint SurfaceTone = 10;

    /// <summary>
    /// The dominant colour of BGRA8 pixels, or <see cref="None"/>.
    /// </summary>
    /// <param name="bgra">Pixels, 4 bytes each, row-major.</param>
    /// <param name="stride">Bytes per row. 0 means <c>width * 4</c>.</param>
    internal static Palette Extract(ReadOnlySpan<byte> bgra, int width, int height, int stride = 0)
    {
        if (width <= 0 || height <= 0)
        {
            return None;
        }

        if (stride <= 0)
        {
            stride = width * 4;
        }

        if (bgra.Length < stride * height)
        {
            return None;
        }

        var argb = ToArgb(bgra, width, height, stride);

        if (argb.Length == 0)
        {
            return None;
        }

        var quantized = QuantizerCelebi.Quantize(argb, MaxQuantizedColors);

        if (quantized.Count == 0)
        {
            return None;
        }

        var scored = Scorer.Score(quantized);

        if (scored.Count == 0 || !quantized.ContainsKey(scored[0]))
        {
            // Every representative was too grey or too rare to score.
            //
            // The second half of that test is not redundant. Scorer never returns
            // an empty list: when nothing survives its chroma and proportion
            // cutoffs it answers with Material's default blue (#FF4285F4), which
            // is not one of the colours handed to it. A greyscale cover therefore
            // comes back "scored" with a colour that is not in the picture, and
            // accepting it would tint the page blue for a black-and-white sleeve.
            // Membership in the input is the honest question: did the scorer pick
            // something it was actually given.
            return None;
        }

        var accent = scored[0];

        // The surface is the accent's own hue and chroma, taken down the tone
        // scale. Tone, not an HSL lightness, because HCT is the space the scoring
        // already worked in and its tone axis is defined to track perceived
        // lightness.
        var accentHct = Hct.FromInt(accent);

        var surface = Hct.From(accentHct.Hue, accentHct.Chroma, SurfaceTone).ToInt();

        // The second hue, when the sleeve has one.
        //
        // Scorer already thins its output so no two entries sit within a shrinking
        // hue distance of each other, so scored[1] is a genuinely different colour
        // in the same picture - measured on the Evangelion sleeve it is the amber
        // field, the red stripe and the teal, three hues. Taking only scored[0]
        // and then rotating it with a Material style is what made the page look
        // invented: a blue sleeve came back magenta at the middle of the gradient,
        // a hue that sleeve does not contain.
        var second = 0u;

        for (var i = 1; i < scored.Count; i++)
        {
            if (!quantized.ContainsKey(scored[i]))
            {
                continue;
            }

            var candidate = Hct.FromInt(scored[i]);

            if (candidate.Chroma < MinSecondChroma)
            {
                continue;
            }

            if (HueDistance(candidate.Hue, accentHct.Hue) < MinSecondHueGap)
            {
                continue;
            }

            second = scored[i];

            break;
        }

        return new Palette(accent, surface, second);
    }

    /// <summary>
    /// Below this chroma a second colour is a shade of the first, not a hue.
    ///
    /// A grey shadow inside a sleeve is technically a different representative and
    /// would make a legitimate-looking second stop, but it adds no colour the
    /// sleeve is recognised by.
    /// </summary>
    private const double MinSecondChroma = 18.0;

    /// <summary>
    /// How far apart two hues have to be before they read as two colours.
    ///
    /// 30 degrees: closer than that and a viewer sees one colour at two
    /// brightnesses, which is what a single-hue gradient already does.
    /// </summary>
    private const double MinSecondHueGap = 30.0;

    /// <summary>Shortest distance between two hues, in degrees, 0..180.</summary>
    private static double HueDistance(double first, double second)
    {
        var delta = Math.Abs(first - second) % 360.0;

        return delta > 180.0 ? 360.0 - delta : delta;
    }

    /// <summary>
    /// The visible pixels as opaque ARGB words, which is the shape the quantiser
    /// takes.
    ///
    /// Transparent pixels are dropped rather than darkened: decoders pad with
    /// zeroes, and a black band around a round cover is not part of the picture.
    /// </summary>
    private static uint[] ToArgb(ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        var pixels = new uint[width * height];

        var count = 0;

        for (var y = 0; y < height; y++)
        {
            var row = y * stride;

            for (var x = 0; x < width; x++)
            {
                var offset = row + (x * 4);

                if (bgra[offset + 3] < 32)
                {
                    continue;
                }

                pixels[count++] = ColorUtils.ArgbFromRgb(
                    bgra[offset + 2],
                    bgra[offset + 1],
                    bgra[offset]);
            }
        }

        if (count == pixels.Length)
        {
            return pixels;
        }

        if (count == 0)
        {
            return [];
        }

        var trimmed = new uint[count];

        Array.Copy(pixels, trimmed, count);

        return trimmed;
    }
}
