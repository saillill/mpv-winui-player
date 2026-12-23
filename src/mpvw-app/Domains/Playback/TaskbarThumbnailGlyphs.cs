using System;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The three thumbnail-toolbar marks, rasterised as 32-bit BGRA pixels for
/// <c>CreateIconIndirect</c>.
///
/// <para><b>Why these are drawn rather than taken from the app's icon font.</b>
/// The toolbar takes an <c>HICON</c>, and the bundled FluentSystemIcons file
/// carries 9689 glyphs, every one of them the "regular" weight - there is no
/// filled pause, so at the 16 px the Shell draws, the pause mark rasterises as
/// two hollow outlines (four grey lines) rather than as two bars. Measured by
/// rasterising that font through GDI at 16 and 32 px before choosing this. What
/// is drawn here is three primitives - a triangle, two bars, a bar plus a
/// triangle - so no designed shape is being approximated.</para>
///
/// <para><b>Shape order.</b> Previous is bar-then-triangle pointing left
/// (<c>|◀</c>); Next is triangle-then-bar pointing right (<c>▶|</c>). That is
/// the arrangement the bundled font's own <c>ic_fluent_previous_24_regular</c>
/// and <c>ic_fluent_next_24_regular</c> use, checked by rasterising both through
/// GDI. The tests assert each mark's horizontal mass distribution, which is the
/// property that breaks silently if the two are ever swapped.</para>
///
/// <para><b>Coordinates.</b> Everything lives in the unit square and is
/// supersampled 4x4, so one implementation serves every scale factor. The inset
/// (0.08) keeps the mark off the button edge: the Shell draws a 16 px icon
/// inside a slightly larger hit area, and a full-bleed triangle reads as a
/// filled square.</para>
///
/// <para>Pure: no Win32, no allocation beyond the returned buffer.</para>
/// </summary>
public static class TaskbarThumbnailGlyphs
{
    /// <summary>Samples per axis, so one pixel holds 16 samples.</summary>
    private const int Samples = 4;

    /// <summary>The edge the Shell asks for; the glyph is defined for any size.</summary>
    public const int DefaultPixels = 16;

    /// <summary>Top and bottom of every mark.</summary>
    private const double Top = 0.08;
    private const double Bottom = 0.92;

    /// <summary>The pause mark's two bars.</summary>
    private const double PauseLeftNear = 0.22;
    private const double PauseLeftFar = 0.41;
    private const double PauseRightNear = 0.59;
    private const double PauseRightFar = 0.78;

    /// <summary>
    /// The play mark's triangle: vertical base on the left, apex on the right.
    ///
    /// <para>Centred by the triangle's own centroid, not by its bounding box:
    /// <c>(2 * base + apex) / 3 = 0.48</c>. Placing the base at the box's left
    /// inset instead put the ink 2.4 px left of centre in a 32 px mark, which is
    /// what the glyph test caught.</para>
    /// </summary>
    private const double PlayBase = 0.30;
    private const double PlayApex = 0.84;

    /// <summary>The skip marks, in the right-pointing form; the left one is its mirror.</summary>
    private const double SkipBase = 0.10;
    private const double SkipApex = 0.70;
    private const double SkipBarNear = 0.78;
    private const double SkipBarFar = 0.92;

    /// <summary>
    /// Renders one mark. <paramref name="pixels"/> is the icon's edge in device
    /// pixels; the buffer is <c>pixels * pixels * 4</c> bytes of straight-alpha
    /// BGRA, row-major top-down, which is the layout a 32bpp DIB section
    /// expects with a negative <c>biHeight</c>.
    /// </summary>
    public static byte[] Render(
        TaskbarThumbnailCommand command,
        bool pauseGlyph,
        int pixels,
        byte red,
        byte green,
        byte blue)
    {
        if (pixels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pixels), pixels, "an icon needs at least one pixel");
        }

        var buffer = new byte[pixels * pixels * 4];
        for (var y = 0; y < pixels; y++)
        {
            for (var x = 0; x < pixels; x++)
            {
                var coverage = Coverage(command, pauseGlyph, x, y, pixels);
                if (coverage == 0)
                {
                    continue;
                }

                var i = ((y * pixels) + x) * 4;
                buffer[i + 0] = blue;
                buffer[i + 1] = green;
                buffer[i + 2] = red;
                buffer[i + 3] = (byte)Math.Round(coverage * 255.0);
            }
        }

        return buffer;
    }

    /// <summary>Fraction of one pixel the mark covers, in [0, 1].</summary>
    private static double Coverage(TaskbarThumbnailCommand command, bool pauseGlyph, int px, int py, int pixels)
    {
        var hits = 0;
        for (var sy = 0; sy < Samples; sy++)
        {
            for (var sx = 0; sx < Samples; sx++)
            {
                var u = (px + ((sx + 0.5) / Samples)) / pixels;
                var v = (py + ((sy + 0.5) / Samples)) / pixels;
                if (Contains(command, pauseGlyph, u, v))
                {
                    hits++;
                }
            }
        }

        return hits / (double)(Samples * Samples);
    }

    private static bool Contains(TaskbarThumbnailCommand command, bool pauseGlyph, double u, double v)
        => command switch
        {
            TaskbarThumbnailCommand.PlayPause => pauseGlyph ? IsPause(u, v) : IsPlay(u, v),
            // One shape, mirrored: the two marks must stay exact mirrors of each
            // other, which a second set of constants would not guarantee.
            TaskbarThumbnailCommand.Next => IsSkip(u, v),
            TaskbarThumbnailCommand.Previous => IsSkip(1 - u, v),
            _ => false,
        };

    private static bool IsPause(double u, double v)
    {
        if (v < Top || v > Bottom)
        {
            return false;
        }

        return (u >= PauseLeftNear && u <= PauseLeftFar) || (u >= PauseRightNear && u <= PauseRightFar);
    }

    private static bool IsPlay(double u, double v) => IsTriangle(u, v, PlayBase, PlayApex, pointingRight: true);

    /// <summary>Right-pointing skip mark: triangle on the left, bar against its apex.</summary>
    private static bool IsSkip(double u, double v) =>
        IsTriangle(u, v, SkipBase, SkipApex, pointingRight: true)
        || (v >= Top && v <= Bottom && u >= SkipBarNear && u <= SkipBarFar);

    /// <summary>
    /// An isosceles triangle with a vertical base at <paramref name="baseX"/> and
    /// an apex at <paramref name="apexX"/> on the mid-height line.
    /// </summary>
    private static bool IsTriangle(double u, double v, double baseX, double apexX, bool pointingRight)
    {
        if (v < Top || v > Bottom)
        {
            return false;
        }

        // 0 at the extreme rows, 1 at mid-height: how far the sloped edge has
        // travelled from the base toward the apex.
        var reach = 1.0 - Math.Abs((v - 0.5) / 0.5);
        var farX = baseX + ((apexX - baseX) * reach);

        return pointingRight
            ? u >= baseX && u <= farX
            : u >= farX && u <= baseX;
    }
}
