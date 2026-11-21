using System;
using System.Collections.Generic;
using MaterialColorUtilities.ColorAppearance;
using MaterialColorUtilities.Quantize;
using MaterialColorUtilities.Score;
using MaterialColorUtilities.Utils;

namespace mpv_winui.Domains.Playback.Audio;

/// <summary>
/// Picks the colours a page should take from its cover art.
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
/// <b>The second colour is a second HUE, not the second entry of the score.</b>
/// Scorer's list is ordered by score, and its runners-up are routinely the same
/// hue at a different tone - a sky has a dozen blues. Taking scored[1] as "the
/// other colour of the sleeve" therefore produced two blues for a blue cover and
/// then, when the field averaged them, a field of one hue with no movement. What
/// the page needs is the second COLOUR, so the quantised swatches are grouped
/// into hue families and the runner-up is the next family, which is the shape
/// Tauon's artwork theme uses (and the only part of it taken: see the licence
/// note in <see cref="MusicBackdropGradient"/>).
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
    /// <param name="Second">A different hue from the same sleeve, or 0 when the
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

        var second = SecondHue(quantized, accentHct);

        return new Palette(accent, surface, second);
    }

    /// <summary>
    /// The second HUE in the picture, or 0 when there is only one.
    ///
    /// <para>Group the quantised swatches by hue, weigh each group by how much of
    /// the picture it covers and how colourful it is, then take the strongest
    /// group whose hue is far enough from the accent's to be a separate colour.
    /// A group is a set of swatches within <see cref="HueWindow"/> degrees of a
    /// seed, and its hue is the circular mean of its members - not the arithmetic
    /// mean, which breaks across the 0/360 seam and would put a red-and-magenta
    /// sleeve at cyan.</para>
    ///
    /// <para>Within a group the members' own tones are irrelevant: this asks
    /// "which hue", and the field decides tones later. That is deliberate. The
    /// alternative - taking Scorer's second entry - returns the same hue at a
    /// different brightness on almost every real sleeve, because a sky is a dozen
    /// blues and Scorer thins by score, not by hue.</para>
    /// </summary>
    /// <param name="quantized">The quantised picture, which is the material a
    /// family is built from.</param>
    /// <param name="accentHct">The scored accent's HCT form.</param>
    private static uint SecondHue(
        IReadOnlyDictionary<uint, uint> quantized,
        Hct accentHct)
    {
        if (quantized.Count == 0)
        {
            return 0u;
        }

        var total = 0L;

        foreach (var count in quantized.Values)
        {
            total += count;
        }

        if (total <= 0)
        {
            return 0u;
        }

        // **Every chromatic swatch joins the pool, however small it is.**
        //
        // The first version dropped swatches under 0.4% of the picture BEFORE
        // looking for hue families, and that is the defect the field shipped with:
        // the gold in this sleeve is not one quantised colour, it is a spray of
        // sparks and a hair highlight, so it arrived as a dozen swatches of 0.4 to
        // 0.6% each - every one of them under the per-swatch gate, and all of them
        // gone before the family that would have added up to 3% was ever built. The
        // page then had one hue and painted it twice, which is what "it is not using
        // the cover's colours" looked like on screen.
        //
        // A family is the unit that has to be big enough to matter, not a swatch:
        // twelve fragments of the same gold are one colour and the picture is
        // wrong without it. So the per-swatch floor is gone - the colourfulness
        // gate above already removes greys - and the size test happens once, on the
        // family, in MinFamilyCoverage.
        var swatches = new List<Swatch>(quantized.Count);

        foreach (var pair in quantized)
        {
            var hct = Hct.FromInt(pair.Key);

            if (hct.Chroma < LyricPalette.MinAccentChroma)
            {
                continue;
            }

            swatches.Add(new Swatch(pair.Value / (double)total, hct.Hue, hct.Chroma));
        }

        if (swatches.Count == 0)
        {
            return 0u;
        }

        var families = new List<HueFamily>();

        foreach (var seed in swatches)
        {
            var members = new List<Swatch>();
            var weight = 0.0;
            var x = 0.0;
            var y = 0.0;
            var chroma = 0.0;

            foreach (var candidate in swatches)
            {
                if (HueDistance(candidate.Hue, seed.Hue) > HueWindow)
                {
                    continue;
                }

                var memberWeight = candidate.Coverage * (0.30 + (candidate.Chroma / 100.0));

                members.Add(candidate);

                weight += memberWeight;
                chroma += memberWeight * candidate.Chroma;

                var radians = candidate.Hue * Math.PI / 180.0;

                x += memberWeight * Math.Cos(radians);
                y += memberWeight * Math.Sin(radians);
            }

            if (members.Count == 0 || weight <= 0)
            {
                continue;
            }

            var hue = Math.Atan2(y, x) * 180.0 / Math.PI;

            hue = (hue + 360.0) % 360.0;

            var coverage = 0.0;

            foreach (var member in members)
            {
                coverage += member.Coverage;
            }

            families.Add(new HueFamily(coverage, hue, chroma / weight));
        }

        if (families.Count == 0)
        {
            return 0u;
        }

        // Strongest first: area matters, but a vivid small mark outranks a large
        // dull field of the same size, which is the same trade Scorer makes.
        families.Sort((first, second) =>
            (second.Coverage * (0.55 + (second.Chroma / 100.0)))
                .CompareTo(first.Coverage * (0.55 + (first.Chroma / 100.0))));

        // One representative per hue: the sliding window above produces near
        // duplicates of the same family, and picking two of them would give the
        // field one hue again.
        var kept = new List<HueFamily>();

        foreach (var family in families)
        {
            var duplicate = false;

            foreach (var existing in kept)
            {
                if (HueDistance(existing.Hue, family.Hue) < MinFamilySeparation)
                {
                    duplicate = true;

                    break;
                }
            }

            if (!duplicate)
            {
                kept.Add(family);
            }
        }

        Diagnostics?.Invoke($"swatches={swatches.Count} families={families.Count} kept={kept.Count}"
            + string.Join(" | ", System.Linq.Enumerable.Select(kept,
                f => $"h{f.Hue:F0} c{f.Coverage:P1} x{f.Chroma:F0}")));

        foreach (var family in kept)
        {
            if (family.Coverage < MinFamilyCoverage)
            {
                continue;
            }

            if (HueDistance(family.Hue, accentHct.Hue) < MinSecondHueGap)
            {
                continue;
            }

            // The family's hue at the accent's own tone, so the two ends of the
            // field differ in hue rather than in brightness: the tone is chosen
            // once by the gradient.
            return Opaque(Hct.From(family.Hue, Math.Min(family.Chroma, MaxSecondChroma), Math.Round(accentHct.Tone)).ToInt());
        }

        return 0u;
    }

    /// <summary>
    /// Told what the hue-family pass found, when a debugger or a probe is watching.
    ///
    /// A hook rather than a logger call: this file is linked into the plain .NET
    /// test project, which has no logger, and the reason to look inside is a
    /// disagreement between what the algorithm claims and what the page paints -
    /// which is exactly when the numbers need to be visible.
    /// </summary>
    internal static Action<string>? Diagnostics { get; set; }

    /// <summary>One quantised colour, as hue and weight.</summary>
    private readonly record struct Swatch(double Coverage, double Hue, double Chroma);

    /// <summary>One hue, merged from the swatches near it.</summary>
    private readonly record struct HueFamily(double Coverage, double Hue, double Chroma);

    /// <summary>
    /// How far a swatch may sit from a seed and still join its family.
    ///
    /// 25 degrees. Wider than Tauon's 0.075 of a turn (27 degrees) is not the
    /// point - this is the same order - the point is that a single family cannot
    /// span both ends of the sleeve's colour, so a blue sky with gold sparks stays
    /// two families rather than one muddy one.
    /// </summary>
    private const double HueWindow = 25.0;

    /// <summary>Two families closer than this are the same colour.</summary>
    private const double MinFamilySeparation = 30.0;

    /// <summary>
    /// The least of the picture a family must cover to be worth a corner.
    ///
    /// 2 percent. The gold sparks on the sleeve measure 3.7 percent, and a mark
    /// that small is still the second colour a person names for that cover; below
    /// two percent it is a highlight rather than a colour.
    /// </summary>
    private const double MinFamilyCoverage = 0.02;

    /// <summary>How far apart two hues have to be before they read as two colours.</summary>
    private const double MinSecondHueGap = 30.0;

    /// <summary>
    /// Ceiling on the second colour's chroma.
    ///
    /// The gradient caps its own stops anyway; this keeps the value it is handed
    /// in the same range as the accent so the two cannot disagree about how loud
    /// the sleeve is.
    /// </summary>
    private const double MaxSecondChroma = 48.0;

    /// <summary>Shortest distance between two hues, in degrees, 0..180.</summary>
    private static double HueDistance(double first, double second)
    {
        var delta = Math.Abs(first - second) % 360.0;

        return delta > 180.0 ? 360.0 - delta : delta;
    }

    private static uint Opaque(uint argb) => argb | 0xFF000000u;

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
