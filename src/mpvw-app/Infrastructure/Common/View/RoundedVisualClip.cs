using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using System;
using System.Numerics;

namespace mpv_winui.Infrastructure.Common.View;

/// <summary>Clips rendered child content, including DirectX video, to rounded bounds.</summary>
internal static class RoundedVisualClip
{
    internal static void Apply(FrameworkElement target, double radius)
    {
        if (target.ActualWidth <= 0 || target.ActualHeight <= 0) return;
        var visual = ElementCompositionPreview.GetElementVisual(target);
        var shape = visual.Compositor.CreateRoundedRectangleGeometry();
        shape.Size = new Vector2((float)target.ActualWidth, (float)target.ActualHeight);
        var corner = (float)Math.Min(radius, Math.Min(target.ActualWidth, target.ActualHeight) / 2);
        shape.CornerRadius = new Vector2(corner);
        visual.Clip = visual.Compositor.CreateGeometricClip(shape);
    }
}
