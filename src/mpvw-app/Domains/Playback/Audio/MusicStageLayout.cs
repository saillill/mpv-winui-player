// Where the two blocks of the music page sit, as arithmetic.
//
// Measured on two reference players, at two window sizes, in px:
//
//                      cover side   of window width   of window height
//   QQ Music 1600x852      377           0.236              0.447
//   QQ Music 1033x674      ~247          0.247              ~0.367
//   older capture 1591x861 373.7         0.235              0.434
//
// Those three agree on the fraction of WIDTH and roughly on the fraction of
// HEIGHT, which is the thing this file has to reproduce. The older capture's
// numbers are kept in the comment because it is the one the gap and reading
// widths below were measured on:
//
//     sleeve          373.7 square    (0.235 of the width, 0.434 of the height)
//     gap to lyrics   212.6           (0.569 of the sleeve; QQ measures 0.523)
//     lyrics column   373.7 wide      (the same as the sleeve; QQ measures 0.42
//                                      of the window, i.e. wider than its sleeve)
//     sleeve margin   311.4           (0.196 of the width)
//
// **The height fraction is taken against the WINDOW, not against the stage.**
// That distinction cost a round: 0.434 was measured as 373.7 / 861, where 861 is
// the window height, but it was applied to the height of the content area - which
// has already had the title bar and the transport bar subtracted. At 1600x852 the
// stage is 688, so the fraction produced a 299 sleeve where both references show
// 377. Same ratio, wrong base.
//
// Applied naively the width fraction falls apart on a small window: at 900 units
// the lyrics column would be 211 wide, narrow enough that a line of Chinese text
// wraps twice per verse. The reading column therefore has a floor, and the
// fractions are treated as the shape to aim for rather than a law.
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
        /// <summary>Sleeve side as a fraction of the WINDOW height (measured: 377 / 852, 373.7 / 861).</summary>
        private const double CoverHeightFraction = 0.434;

        /// <summary>Sleeve side as a fraction of the stage width (measured: 373.7 / 1591, 377 / 1600).</summary>
        private const double CoverWidthFraction = 0.237;

        /// <summary>
        /// Gap between the two blocks, as a fraction of the sleeve.
        ///
        /// 0.52 rather than the older 0.569: QQ measures 197 / 377 = 0.523 on the
        /// 1600-wide capture, and the older figure came from the same 1591-wide one
        /// that produced the wrong height base. The two are close enough that this
        /// is a correction rather than a redesign.
        /// </summary>
        private const double GapFraction = 0.523;

        /// <summary>
        /// Narrowest the reading column may get. Below this a lyric line breaks
        /// mid-phrase often enough that the text stops reading as verse.
        /// </summary>
        private const double ReadingMin = 260;

        /// <summary>
        /// Widest the reading column grows, so lines stay a comfortable length.
        ///
        /// Raised from 560: QQ's text column measures 0.42 of a 1600-wide window,
        /// which is 674, and its text is set wide enough to read a whole verse line
        /// without breaking. A column that is the same width as the sleeve (the
        /// older rule) wraps the lines the reference does not.
        /// </summary>
        private const double ReadingMax = 720;

        /// <summary>
        /// The reading column's target width, as a fraction of the window width.
        ///
        /// QQ measures 0.42 and its sleeve 0.236, so the text column is the larger
        /// of the two blocks - which is the proportion the older 1:1 rule lost.
        /// </summary>
        private const double ReadingWidthFraction = 0.42;

        /// <summary>Smallest sleeve worth drawing, from the reference's own small state.</summary>
        private const double CoverMin = 120;

        /// <summary>Largest sleeve, so a maximised window still shows the page rather than the art.</summary>
        private const double CoverMax = 420;

        /// <summary>
        /// Ceiling on the reading column's share of the window.
        ///
        /// The fractions together ask for more width than a narrow window has, so
        /// the column cannot simply take its 0.42 there; the clamp and the fitting
        /// pass below are what keep the pair on screen.
        /// </summary>
        private const double ReadingShareCap = 0.62;

        /// <summary>The breathing room the pair keeps from the stage edges.</summary>
        private const double EdgeMargin = 24;

        /// <summary>
        /// Lays out the stage for a given content area. Returns
        /// <see cref="StageLayout.Empty"/> when there is nothing to arrange, which
        /// is what the page sees before its first measure pass.
        /// </summary>
        /// <param name="stageWidth">The content area's width, in DIP.</param>
        /// <param name="stageHeight">The content area's height, in DIP - the shell
        /// row above the transport bar, so already smaller than the window.</param>
        /// <param name="windowHeight">
        /// The window's height in DIP, transport bar and title bar included. The
        /// sleeve's height fraction was measured against this, so it has to be
        /// given rather than derived: <paramref name="stageHeight"/> is the base
        /// that produced a sleeve a fifth too small.
        ///
        /// Defaults to <paramref name="stageHeight"/> for callers that only have
        /// one number, which keeps the arithmetic total and the sleeve merely a
        /// little small rather than dividing by nothing.
        /// </param>
        public static StageLayout Compute(
            double stageWidth,
            double stageHeight,
            double windowHeight = 0)
        {
            if (!(stageWidth > 0) || !(stageHeight > 0))
            {
                return StageLayout.Empty;
            }

            if (!(windowHeight > 0))
            {
                windowHeight = stageHeight;
            }

            // Width first now, because the width fraction is the one all three
            // references agree on; height is the secondary limit.
            var cover = Math.Min(stageWidth * CoverWidthFraction, windowHeight * CoverHeightFraction);

            cover = Math.Clamp(cover, CoverMin, CoverMax);

            var gap = cover * GapFraction;

            // The text column aims at its own fraction of the width, floored so a
            // verse stays readable and capped so it does not run to the edge.
            var reading = Math.Clamp(
                stageWidth * ReadingWidthFraction,
                ReadingMin,
                Math.Min(ReadingMax, stageWidth * ReadingShareCap));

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
