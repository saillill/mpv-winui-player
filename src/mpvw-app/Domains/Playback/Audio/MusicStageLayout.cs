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
    /// <param name="CoverSide">The sleeve's side; it is square.</param>
    /// <param name="Gap">Distance between the sleeve's right edge and the column.</param>
    /// <param name="ReadingWidth">The lyric column's measure - what lines wrap against.</param>
    /// <param name="GroupWidth">Sleeve plus gap plus column.</param>
    /// <param name="LeftMargin">Where the sleeve's left edge sits inside the stage.</param>
    /// <param name="HeaderWidth">
    /// How much room the title and the artist get. Wider than
    /// <paramref name="ReadingWidth"/>: those two sit on one line each and are the
    /// largest type on the page, so they take the space to the stage's right
    /// breathing room rather than the lyric measure.
    /// </param>
    internal readonly record struct StageLayout(
        double CoverSide,
        double Gap,
        double ReadingWidth,
        double GroupWidth,
        double LeftMargin,
        double HeaderWidth)
    {
        /// <summary>Nothing to lay out yet.</summary>
        public static readonly StageLayout Empty = new(0, 0, 0, 0, 0, 0);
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
        /// Smallest sleeve the page will DRAW, from the reference's own small state.
        ///
        /// <para>Not the three-row requirement. Raising this to the 235.8 DIP that
        /// three rows need was tried and reverted: the drawn sleeve is what sizes the
        /// reading column, so lifting its floor also lifted every large window's
        /// height - measured, a 1600x852 window came back as 1600x980 with a 413 DIP
        /// sleeve, which is a different page rather than a floor.</para>
        ///
        /// <para>The rows are protected by the WINDOW's floor instead
        /// (<see cref="MinimumHeight"/> and <see cref="MinimumWidth"/>, both derived
        /// from <see cref="CoverSideForRows"/>): the window stops before the sleeve
        /// ever reaches this value while a song is playing.</para>
        /// </summary>
        private const double CoverMin = 120;

        /// <summary>Largest sleeve, so a maximised window still shows the page rather than the art.</summary>
        private const double CoverMax = 420;

        /// <summary>The breathing room the pair keeps from the stage edges.</summary>
        private const double EdgeMargin = 24;

        /// <summary>
        /// How tall the reading column is, given the sleeve it stands beside.
        ///
        /// Equal to the sleeve, on purpose. The user asked for the lyric column's
        /// top edge to sit level with the cover's and its bottom edge to finish
        /// level with the cover's bottom, and both of those follow from the column
        /// having the sleeve's height: the title and artist occupy its top, the
        /// lyric block takes the rest, and nothing can extend past the art in
        /// either direction.
        ///
        /// A named function rather than the page writing <c>= CoverSide</c> inline,
        /// because this is the relationship the user asked for - not a coincidence
        /// of two numbers that happen to be equal today.
        /// </summary>
        public static double ReadingHeight(double coverSide, double headerHeight)
        {
            if (!(coverSide > 0))
            {
                return 0;
            }

            // The sleeve's height PLUS the header's.
            //
            // The user's rule: whatever the reading column rises above the sleeve's
            // top edge must be exactly the height of the title and artist lines. So
            // the column starts at the header's top and ends level with the art's
            // bottom - the header occupies the overhang, and the lyrics get exactly
            // the sleeve's height beneath it.
            //
            // Which also means the lyric block's top edge is the art's top edge, which
            // is what the earlier round asked for and what "the lyrics do not start
            // above the cover" means once the header is accounted for.
            return coverSide + Math.Max(0, headerHeight);
        }

        /// <summary>
        /// The floor the whole page needs, chrome included, in DIP.
        ///
        /// <para>One sleeve, the page's own breathing room above and below it, and
        /// the chrome the stage never sees. <b>The header is inside the sleeve's
        /// span, not above it</b> - the title and artist sit at the top of the
        /// reading column, and that column is exactly as tall as the art - so the
        /// header does not add to this number.</para>
        ///
        /// <para>This is the number the window's minimum height is set from while
        /// the music page is up: the page is the only surface in the app whose
        /// geometry is a square plus margins, so it is the only one whose minimum
        /// can be computed rather than picked. The user asked for exactly that floor
        /// - "give the song page a minimum height that includes its margins, and
        /// once the window reaches it, stop compressing".</para>
        /// </summary>
        /// <param name="coverSide">The sleeve side the layout settled on.</param>
        /// <param name="chromeHeight">
        /// Everything in the window that is not the stage: title row and transport
        /// bar. Passed in because only the shell can measure it.
        /// </param>
        /// <summary>
        /// The sleeve a given number of lyric rows needs, in DIP.
        ///
        /// <para>The sheet below the header is what a row lives in, and it is
        /// <c>sleeve - oneRow - header - gap</c>: one row is paid for by the overhang
        /// that lets the last line spill past the art, the header by the title block
        /// above it. So <c>rows</c> rows need <c>(rows + 1) * oneRow + header + gap</c>
        /// of sleeve.</para>
        ///
        /// <para>A named function rather than a constant because the three terms are
        /// all type - they scale with the sleeve - so the caller has to state which
        /// scale it is budgeting for.</para>
        /// </summary>
        /// <param name="rows">How many lyric rows must fit. Zero or less means no
        /// requirement.</param>
        /// <param name="headerHeight">The title and artist block, in DIP.</param>
        /// <param name="rowHeight">One realised lyric row, in DIP.</param>
        /// <param name="gap">The gap between the header and the sheet, in DIP.</param>
        public static double CoverSideForRows(
            int rows,
            double headerHeight,
            double rowHeight,
            double gap)
        {
            if (rows <= 0 || !(rowHeight > 0))
            {
                return 0;
            }

            return ((rows + 1) * rowHeight) + Math.Max(0, headerHeight) + Math.Max(0, gap);
        }

        /// <summary>
        /// The sleeve side every overhang, gap and type size was designed against.
        ///
        /// <para>360 is the size the reference was matched at, so it is the denominator
        /// for every ratio on this page - including <see cref="TypeScaleFor"/>.</para>
        /// </summary>
        public const double DesignSleeveSide = 360;

        /// <summary>
        /// How much the page's type is scaled for a given sleeve side.
        ///
        /// <para>One factor for the title, the artist, the lyric and the translation
        /// together, so their ratios are constants and the hierarchy survives every
        /// window size. The same factor drives the header, the bottom overhang and the
        /// artist gap, which is what keeps the spacing proportional to the type instead
        /// of drifting apart from it.</para>
        ///
        /// <para>Clamped at both ends: 0.86 keeps a small window's type above the
        /// legibility floor, 1.10 stops a maximised window from turning the title into a
        /// headline.</para>
        /// </summary>
        /// <param name="coverSide">The sleeve side the layout settled on, in DIP.</param>
        public static double TypeScaleFor(double coverSide)
        {
            if (!(coverSide > 0))
            {
                return 1.0;
            }

            return Math.Clamp(coverSide / DesignSleeveSide, 0.86, 1.10);
        }

        /// <summary>
        /// One mouse-wheel notch is this many DIP of lyric scroll.
        ///
        /// <para><b>Well under one row, on purpose.</b> A lyric row at this type size
        /// is about 72 DIP - the line at 22 points with 1.55 spacing plus its
        /// translation - and the ScrollViewer's own step is roughly three rows, which
        /// lands two verses away in a single flick. 28 is a bit over a third of a row:
        /// three notches per line, fine enough to read along with the song.</para>
        ///
        /// <para>There is no <c>ScrollViewer.LineDelta</c> in WinUI 3 to set instead,
        /// so the wheel event is handled explicitly and calls
        /// <see cref="WheelOffsetForDelta"/>.</para>
        /// </summary>
        public const double LyricWheelStep = 28;

        /// <summary>
        /// The distance a wheel event should move the column, in DIP.
        ///
        /// <para>Scaled by the reported delta rather than assuming one notch: a
        /// precision wheel reports fractions of 120 and an accelerated one reports
        /// multiples, and treating all of them as a single notch would make every
        /// wheel move the same distance.</para>
        ///
        /// <para>Positive moves the view DOWN the sheet (towards later lines), matching
        /// the sign Windows uses for a notch away from the user.</para>
        /// </summary>
        public static double WheelOffsetForDelta(int delta) => -delta / 120.0 * LyricWheelStep;

        /// <summary>
        /// The narrowest window the page can be drawn in without shrinking the sleeve.
        ///
        /// <para>The two blocks are the same width, so the pair needs
        /// <c>2 * sleeve + gap</c> inside <see cref="EdgeMargin"/> on both sides. A
        /// width floor below that makes the fit branch shrink the sleeve - and the rows
        /// the sleeve was sized for go with it.</para>
        /// </summary>
        public static double MinimumWidth(double coverSide)
        {
            if (!(coverSide > 0))
            {
                return 0;
            }

            return (EdgeMargin * 2) + (coverSide * 2) + (coverSide * GapFraction);
        }

        /// <summary>
        /// The window height a given number of lyric rows needs, in DIP.
        ///
        /// <para><b>Inverted, because the sleeve is not a free variable.</b> The sleeve
        /// is <c>min(width * 0.237, windowHeight * 0.434)</c>, so asking "is there room
        /// for a reading column of this size" is not enough: the window also has to be
        /// tall enough for the fraction to PRODUCE that sleeve. A floor expressed the
        /// first way was measured publishing 495 DIP while the page drew 2.5 rows.</para>
        ///
        /// <para>Two constraints, both in window DIP, and the larger wins:</para>
        /// <list type="bullet">
        /// <item>the page has to fit: margins, the reading column, the chrome;</item>
        /// <item>the sleeve the rows are sized from has to come out of the height
        /// fraction, which inverts to <c>sleeve / 0.434</c>.</item>
        /// </list>
        /// </summary>
        /// <param name="rows">How many lyric rows must fit. Zero means no requirement.</param>
        /// <param name="headerHeight">The title and artist block, in DIP.</param>
        /// <param name="rowHeight">One realised lyric row, in DIP.</param>
        /// <param name="gap">The gap between the header and the sheet, in DIP.</param>
        /// <param name="chromeHeight">Everything in the window that is not the stage.</param>
        public static double MinimumHeightForRows(
            int rows,
            double headerHeight,
            double rowHeight,
            double gap,
            double chromeHeight)
        {
            var sleeve = CoverSideForRows(rows, headerHeight, rowHeight, gap);

            if (!(sleeve > 0))
            {
                return 0;
            }

            var forThePage = (EdgeMargin * 2)
                + ReadingHeight(sleeve, headerHeight)
                + Math.Max(0, chromeHeight);

            // A WINDOW HEIGHT, already: `cover = windowHeight * 0.434` inverted.
            // Adding the chrome here counted it twice - measured, this branch
            // published 720 DIP where the geometry needs 543.
            var forTheSleeve = sleeve / CoverHeightFraction;

            return Math.Max(forThePage, forTheSleeve);
        }

        /// <summary>
        /// The window height the page needs for a sleeve it has already settled on,
        /// in DIP - the reading column plus the margins and the chrome.
        ///
        /// <para>Used when the caller has a sleeve rather than a row count. It does not
        /// know about the height fraction; see
        /// <see cref="MinimumHeightForRows"/> for the floor that does.</para>
        /// </summary>
        /// <param name="coverSide">The sleeve side the page settled on.</param>
        /// <param name="headerHeight">The title and artist block, in DIP.</param>
        /// <param name="chromeHeight">Everything in the window that is not the stage.</param>
        public static double MinimumHeight(double coverSide, double headerHeight, double chromeHeight)
        {
            if (!(coverSide > 0))
            {
                return 0;
            }

            return (EdgeMargin * 2)
                + ReadingHeight(coverSide, headerHeight)
                + Math.Max(0, chromeHeight);
        }

        /// <summary>
        /// The window width a given number of lyric rows needs, in DIP.
        ///
        /// <para>The pair is two sleeves plus their gap, so the width has to hold that
        /// AND be wide enough for the width fraction to produce the sleeve:
        /// <c>sleeve / 0.237</c>. Without the second term a narrow window makes the fit
        /// branch shrink the sleeve, and the rows go with it.</para>
        /// </summary>
        public static double MinimumWidthForRows(
            int rows,
            double headerHeight,
            double rowHeight,
            double gap)
        {
            var sleeve = CoverSideForRows(rows, headerHeight, rowHeight, gap);

            if (!(sleeve > 0))
            {
                return 0;
            }

            var forThePair = (EdgeMargin * 2) + (sleeve * 2) + (sleeve * GapFraction);

            var forTheSleeve = sleeve / CoverWidthFraction;

            return Math.Max(forThePair, forTheSleeve);
        }

        public static double MinimumHeight(double coverSide, double chromeHeight)
        {
            if (!(coverSide > 0))
            {
                return 0;
            }

            return (EdgeMargin * 2) + coverSide + Math.Max(0, chromeHeight);
        }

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

            // The text column IS the sleeve's width.
            //
            // It used to aim at 0.42 of the stage against the sleeve's 0.237, because
            // the QQ reference sets its words wider than its art. The user's rule is
            // the other one: the two blocks are the same width, so the page reads as
            // one column of type beside one square of art rather than as two
            // differently-sized things. That also settles the centring - with equal
            // widths the gap's midpoint IS the group's midpoint, so the two centring
            // rules stop disagreeing.
            var reading = cover;

            // Everything is one width now, so the fit is one inequality.
            //
            // With the column equal to the sleeve, "centre the group" and "centre the
            // gap" are the same statement, and the pair only has to fit inside the
            // page's breathing room. That removes the two-halves arithmetic the
            // previous round needed when the two blocks were different widths - and
            // with it the side effect that was recorded against that round, where a
            // narrow window squeezed the column because only its own half was
            // budgeted for.
            var available = stageWidth - (EdgeMargin * 2);

            if ((cover * 2) + gap > available)
            {
                // The blocks give ground together, not one at a time: they are the
                // same width by construction, and shrinking only one would break that.
                //
                // Solved from the gap being a fraction of the side: 2*side + G*side =
                // available, so side = available / (2 + G).
                cover = Math.Max(CoverMin, available / (2.0 + GapFraction));

                gap = cover * GapFraction;

                reading = cover;
            }

            var group = (cover * 2) + gap;

            var leftMargin = Math.Max(0, (stageWidth - group) / 2.0);

            var header = reading;

            return new StageLayout(cover, gap, reading, group, leftMargin, header);
        }
    }
}
