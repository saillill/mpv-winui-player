// Where the two blocks of the music page sit, as arithmetic.
//
// The page it copies - the reference desktop player whose solo playback screen
// this one is modelled on - puts a large square sleeve on the left and a column
// of lyrics on the right, the pair centred together in the stage. Measured on a
// 1591x861 capture those blocks come out as:
//
//     sleeve          373.7 square    (0.235 of the width, 0.434 of the height)
//     gap to lyrics   212.6           (0.569 of the sleeve)
//     lyrics column   373.7 wide      (the same as the sleeve)
//     sleeve margin   311.4           (0.196 of the width)
//
// Those four numbers describe one window, so the fractions are what is portable.
// Applied naively they fall apart on a small window: at 900 units wide the lyrics
// column would be 211 wide, narrow enough that a line of Chinese text wraps twice
// per verse. The reading column therefore has a floor, and the fractions are
// treated as the shape to aim for rather than a law.
//
// This file holds only the arithmetic, with no XAML and no WinRT types, so the
// numbers can be asserted in the plain .NET test project.

using System;

namespace mpv_winui.Domains.Playback.Audio
{
    /// <summary>One arrangement of the music stage at a given size.</summary>
    internal readonly record struct StageLayout(
        double CoverSide,
        double Gap,
        double ReadingWidth,
        double GroupWidth,
        double LeftMargin)
    {
        /// <summary>Nothing to lay out yet.</summary>
        public static readonly StageLayout Empty = new(0, 0, 0, 0, 0);
    }

    /// <summary>Sizes the sleeve and the reading column for a stage.</summary>
    internal static class MusicStageLayout
    {
        /// <summary>Sleeve side as a fraction of the stage height (measured: 373.7 / 861).</summary>
        private const double CoverHeightFraction = 0.434;

        /// <summary>Sleeve side as a fraction of the stage width (measured: 373.7 / 1591).</summary>
        private const double CoverWidthFraction = 0.235;

        /// <summary>Gap between the two blocks, as a fraction of the sleeve (measured: 212.6 / 373.7).</summary>
        private const double GapFraction = 0.569;

        /// <summary>
        /// Narrowest the reading column may get. Below this a lyric line breaks
        /// mid-phrase often enough that the text stops reading as verse.
        /// </summary>
        private const double ReadingMin = 260;

        /// <summary>Widest the reading column grows, so lines stay a comfortable length.</summary>
        private const double ReadingMax = 560;

        /// <summary>Smallest sleeve worth drawing, from the reference's own small state.</summary>
        private const double CoverMin = 120;

        /// <summary>Largest sleeve, so a maximised window still shows the page rather than the art.</summary>
        private const double CoverMax = 420;

        /// <summary>The breathing room the pair keeps from the stage edges.</summary>
        private const double EdgeMargin = 24;

        /// <summary>
        /// Lays out the stage for a given size. Returns <see cref="StageLayout.Empty"/>
        /// when there is nothing to arrange, which is what the page sees before its
        /// first measure pass.
        /// </summary>
        public static StageLayout Compute(double stageWidth, double stageHeight)
        {
            if (!(stageWidth > 0) || !(stageHeight > 0))
            {
                return StageLayout.Empty;
            }

            // Height first: the sleeve is the page's subject, and on a short window
            // it is the height that runs out. The width fraction only limits it on
            // windows that are wide and squat.
            var cover = Math.Min(stageHeight * CoverHeightFraction, stageWidth * CoverWidthFraction);

            cover = Math.Clamp(cover, CoverMin, CoverMax);

            var gap = cover * GapFraction;

            var reading = Math.Clamp(cover, ReadingMin, ReadingMax);

            // The pair is centred, so the margin falls out of what is left over.
            // When that is less than the breathing room, the reading column gives
            // ground first: the sleeve keeps its size because it is the image the
            // page is about.
            var available = stageWidth - (EdgeMargin * 2);

            if (cover + gap + reading > available)
            {
                reading = Math.Max(ReadingMin, available - cover - gap);

                if (cover + gap + reading > available)
                {
                    gap = Math.Max(0, available - cover - reading);
                }
            }

            var group = cover + gap + reading;

            var leftMargin = Math.Max(0, (stageWidth - group) / 2);

            return new StageLayout(cover, gap, reading, group, leftMargin);
        }
    }
}
