using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>One child's desired size, as the flow panel measured it.</summary>
internal readonly record struct FlowSize(double Width, double Height);

/// <summary>Where one child landed in the flow panel.</summary>
internal readonly record struct FlowRect(double X, double Y, double Width, double Height);

/// <summary>The placed children and the size the flow actually needs.</summary>
internal sealed record FlowResult(IReadOnlyList<FlowRect> Rects, double Width, double Height);

/// <summary>
/// Left-to-right wrapping arithmetic for button rows. Kept as pure functions so
/// the narrow-window cases can be asserted without a XAML tree: a row that
/// overflows must wrap to a second line rather than clip its last action, and an
/// unconstrained pass must never divide the width by zero or report infinity.
/// </summary>
internal static class FlowLayout
{
    internal static FlowResult Arrange(
        IReadOnlyList<FlowSize> items,
        double availableWidth,
        double horizontalSpacing,
        double verticalSpacing)
    {
        var rects = new List<FlowRect>(items.Count);
        if (items.Count == 0)
        {
            return new FlowResult(rects, 0, 0);
        }

        var finiteWidth = !double.IsNaN(availableWidth)
            && !double.IsInfinity(availableWidth)
            && availableWidth > 0;
        double x = 0, y = 0, rowHeight = 0, widest = 0;
        foreach (var item in items)
        {
            var width = Math.Max(0, item.Width);
            var height = Math.Max(0, item.Height);
            if (finiteWidth && x > 0 && x + width > availableWidth + 0.01)
            {
                x = 0;
                y += rowHeight + Math.Max(0, verticalSpacing);
                rowHeight = 0;
            }

            rects.Add(new FlowRect(x, y, width, height));
            x += width + Math.Max(0, horizontalSpacing);
            rowHeight = Math.Max(rowHeight, height);
            widest = Math.Max(widest, x - Math.Max(0, horizontalSpacing));
        }

        var neededWidth = finiteWidth ? Math.Min(widest, availableWidth) : widest;
        return new FlowResult(rects, neededWidth, y + rowHeight);
    }
}
