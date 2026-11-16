// What colour the lyric text is, given how bright the wall behind it turned out.
//
// The reference player this page copies marks the playing line with colour and the
// other lines with a dim grey. That works there because its wall is one fixed
// near-white. Here the wall is the sleeve itself, blurred and tinted, so it can be
// anything from black to nearly white, and a grey that reads on one sleeve
// disappears on the next. Two fixed colours cannot work; both have to be derived.
//
// The two roles are held to different floors, on purpose:
//
//   active line    3:1 - the WCAG AA figure for large text, which a lyric line is.
//                  It is the accent where the accent already reaches it, and
//                  otherwise the same accent walked along its own HCT tone axis -
//                  hue and chroma untouched - to the nearest tone that does. So the
//                  playing line is nearly always the sleeve's colour, at the
//                  brightness this wall allows.
//
//   other lines    4.5:1 - AA for body text. They are neutral grey sitting exactly
//                  on that floor, which is the quietest grey the wall permits.
//
// This means the active line is not always the highest-contrast thing on screen; on
// a pale wall the grey neighbours can carry more luminance contrast than a saturated
// accent does. That is not an oversight, it is how the reference reads: the playing
// line is found by being the only coloured line, not by being the brightest one.
// Forcing the accent up to 4.5:1 instead repaints most sleeves as pale tints and
// throws away the only cue that distinguishes the line.
//
// Pure arithmetic over the WCAG formulas plus the Material HCT tone axis, so the
// whole ladder can be asserted in the plain .NET test project.

using System;
using MaterialColorUtilities.ColorAppearance;

namespace mpv_winui.Domains.Playback.Audio
{
    /// <summary>The two text colours a lyric list needs.</summary>
    internal readonly record struct LyricColors(uint Current, uint Other)
    {
        public static readonly LyricColors Empty = new(0xFF000000u, 0xFF000000u);
    }

    /// <summary>Chooses lyric text colours for a backdrop of known brightness.</summary>
    internal static class LyricPalette
    {
        /// <summary>WCAG 2.1 AA for large text: the active line.</summary>
        private const double ActiveFloor = 3.0;

        /// <summary>WCAG 2.1 AA for body text: every other line.</summary>
        private const double OtherFloor = 4.5;

        /// <summary>
        /// Luminance at which black and white are equally far from the wall. Below
        /// it a wall wants light words, above it dark ones.
        /// </summary>
        /// <remarks>
        /// Read from outside this class by the backdrop gradient, which asks the
        /// same question of the page colour ("is this a dark page?") when it
        /// decides which tonal band to paint. Internal rather than public because
        /// it is a threshold, not an API.
        /// </remarks>
        internal const double NeutralCrossover = 0.179;

        /// <summary>
        /// Below this HCT chroma an accent is a grey in disguise; using it would
        /// paint the active line the same colour as the inactive ones.
        /// </summary>
        /// <remarks>
        /// The backdrop gradient applies the same rule to the same accent: a grey
        /// sleeve yields no field to tint from. Shared rather than copied so the
        /// two cannot drift apart on what "grey" means.
        /// </remarks>
        internal const double MinAccentChroma = 10.0;

        /// <summary>
        /// Picks the pair. <paramref name="wallLuminance"/> is the WCAG relative
        /// luminance of the surface the words sit on, 0 for black and 1 for white.
        /// <paramref name="accent"/> is the sleeve accent as 0xAARRGGBB, or 0 when
        /// the sleeve yielded no colour.
        /// </summary>
        public static LyricColors For(double wallLuminance, uint accent) =>
            new(Active(wallLuminance, accent), Inactive(wallLuminance));

        /// <summary>
        /// The brightness of the blurred wall a cover produces at a given scrim
        /// strength.
        ///
        /// Not the cover's own luminance: a blurred cover is the cover's average
        /// colour, and the scrim then pulls that average toward the theme's page
        /// colour by its opacity. Blending in linear light and converting back is
        /// the same arithmetic the compositor does when it draws the two layers, so
        /// the number the palette is asked to satisfy is the number the text will
        /// actually sit on.
        ///
        /// <paramref name="scrimOpacity"/> is 0 for a bare cover and 1 for a wall
        /// that is nothing but the theme.
        /// </summary>
        public static double WallLuminance(uint accent, double scrimOpacity, uint themePage = 0xFF17171Au)
        {
            var cover = Luminance(accent);

            var theme = Luminance(themePage);

            var mix = Sanitize(scrimOpacity);

            return (cover * (1.0 - mix)) + (theme * mix);
        }

        /// <summary>
        /// The active line: the sleeve accent where it reaches 3:1, otherwise the
        /// accent moved along its tone axis, otherwise whichever of white and black
        /// is further from the wall.
        /// </summary>
        public static uint Active(double wallLuminance, uint accent)
        {
            var surface = Grey(Sanitize(wallLuminance));

            // The floor is the large-text figure, and it is deliberately NOT raised
            // to the neighbours' 4.5:1.
            //
            // Raising it was tried and measured: on a mid wall the accent then had to
            // walk to HCT tone 94, and its chroma fell from 53.9 to 14.7 on the way.
            // The line cleared 4.5:1 and stopped looking like the sleeve at all. A
            // saturated colour cannot also sit at high luminance contrast - that is
            // where saturation lives. So the cue stays chroma, and the price is that
            // on a pale wall the neutral neighbours carry more luminance contrast than
            // the playing line does.
            const double floor = ActiveFloor;

            if (accent != 0u && (accent >> 24) != 0u)
            {
                var opaque = accent | 0xFF000000u;
                var hct = Hct.FromInt(opaque);

                if (hct.Chroma >= MinAccentChroma)
                {
                    if (Contrast(opaque, surface) >= floor)
                    {
                        return opaque;
                    }

                    var shifted = WalkTone(hct, surface, floor);

                    if (shifted != 0u)
                    {
                        return shifted;
                    }
                }
            }

            return Further(surface);
        }

        /// <summary>
        /// Every other line: the grey closest to the wall that still reaches 4.5:1,
        /// so the inactive lines are as quiet as this wall permits.
        /// </summary>
        public static uint Inactive(double wallLuminance)
        {
            var wall = Sanitize(wallLuminance);
            var surface = Grey(wall);

            // On a dark wall the text has to be light enough, on a bright wall dark
            // enough. Either way there is exactly one luminance on the boundary, and
            // 8-bit rounding can land just under it, so the result is nudged away
            // from the wall until it actually passes.
            var boundary = wall < NeutralCrossover
                ? (OtherFloor * (wall + 0.05)) - 0.05
                : ((wall + 0.05) / OtherFloor) - 0.05;

            var candidate = Grey(boundary);
            var lighter = wall < NeutralCrossover;

            for (var step = 0; step <= 255; step++)
            {
                if (Contrast(candidate, surface) >= OtherFloor)
                {
                    return candidate;
                }

                candidate = Step(candidate, lighter ? 1 : -1);
            }

            return Further(surface);
        }

        /// <summary>
        /// The nearest tone on this hue and chroma that reaches the floor. Hue and
        /// chroma are left alone: the point is that the line still looks like the
        /// sleeve, only at a tone that reads.
        /// </summary>
        private static uint WalkTone(Hct accent, uint surface, double floor)
        {
            var start = (int)Math.Round(accent.Tone);
            var best = 0u;
            var bestDistance = int.MaxValue;

            for (var tone = 0; tone <= 100; tone += 2)
            {
                var candidate = Hct.From(accent.Hue, accent.Chroma, tone).ToInt() | 0xFF000000u;

                if (Contrast(candidate, surface) < floor)
                {
                    continue;
                }

                var distance = Math.Abs(tone - start);

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            return best;
        }

        /// <summary>
        /// The end of a wall that text is hardest to read against.
        ///
        /// A blurred sleeve is a field, not a colour: the one measured here ran from
        /// 0.33 at the top to 0.66 in the middle. Solving against the midpoint passes
        /// every check and still fails on the patch the text actually sits on, which is
        /// exactly what the light theme did at 3.0:1. Light text is judged against the
        /// brightest patch, dark text against the darkest - whichever way the page has
        /// to go, this returns the end that decides it.
        /// </summary>
        public static double WorstWall(double dark, double bright)
        {
            var lo = Sanitize(dark);
            var hi = Sanitize(bright);

            if (lo > hi)
            {
                (lo, hi) = (hi, lo);
            }

            return (lo + hi) * 0.5 < NeutralCrossover ? hi : lo;
        }

        /// <summary>
        /// The strongest text colour this wall allows: white or black, whichever is
        /// further from it. For the title, which is the one line that should read as
        /// the loudest thing in the column on any sleeve.
        /// </summary>
        public static uint Strongest(double wallLuminance) => Further(Grey(Sanitize(wallLuminance)));

        /// <summary>Whichever of white and black is further from the wall.</summary>
        private static uint Further(uint surface) =>
            Contrast(0xFFFFFFFFu, surface) >= Contrast(0xFF000000u, surface) ? 0xFFFFFFFFu : 0xFF000000u;

        /// <summary>One 8-bit step brighter or darker, saturating.</summary>
        private static uint Step(uint grey, int direction)
        {
            var channel = Math.Clamp((int)(grey & 0xFF) + direction, 0, 255);

            return 0xFF000000u | ((uint)channel << 16) | ((uint)channel << 8) | (uint)channel;
        }

        private static double Sanitize(double wallLuminance)
        {
            if (double.IsNaN(wallLuminance) || double.IsInfinity(wallLuminance))
            {
                return 0.05;
            }

            return Math.Clamp(wallLuminance, 0.0, 1.0);
        }

        /// <summary>
        /// An opaque grey of the given WCAG relative luminance. The inactive lines
        /// are deliberately neutral: the active line carries the sleeve colour, and
        /// a tinted grey would compete with it on a multicoloured wall.
        /// </summary>
        private static uint Grey(double luminance)
        {
            var channel = (byte)Math.Round(SrgbFromLinear(Math.Clamp(luminance, 0.0, 1.0)) * 255.0);

            return 0xFF000000u | ((uint)channel << 16) | ((uint)channel << 8) | channel;
        }

        /// <summary>Linear light back to an sRGB channel value, the WCAG inverse.</summary>
        private static double SrgbFromLinear(double value) =>
            value <= 0.0031308 ? value * 12.92 : (1.055 * Math.Pow(value, 1.0 / 2.4)) - 0.055;

        /// <summary>The WCAG relative luminance of an opaque colour.</summary>
        public static double Luminance(uint argb)
        {
            static double Channel(uint value) => SrgbToLinear(value / 255.0);

            var r = Channel((argb >> 16) & 0xFF);
            var g = Channel((argb >> 8) & 0xFF);
            var b = Channel(argb & 0xFF);

            return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
        }

        /// <summary>The WCAG contrast ratio between two opaque colours.</summary>
        public static double Contrast(uint first, uint second)
        {
            var a = Luminance(first);
            var b = Luminance(second);

            var lighter = Math.Max(a, b);
            var darker = Math.Min(a, b);

            return (lighter + 0.05) / (darker + 0.05);
        }

        /// <summary>sRGB channel value to linear light, the WCAG forward step.</summary>
        private static double SrgbToLinear(double value) =>
            value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
