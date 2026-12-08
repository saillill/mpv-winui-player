using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace mpv_winui.Infrastructure.Common.View;

internal static class DescriptiveMenuItem
{
    internal static void Configure(MenuFlyoutItem item, string icon, string title, string description)
    {
        // Keep the native menu item so its hit target, arrow keys and focus work across themes.
        item.Text = $"{title}\n{description}";
        const double size = 20;
        var geometry = FluentIcons.Geometry(icon);
        geometry.Transform = new ScaleTransform { ScaleX = size / 24, ScaleY = size / 24 };
        item.Icon = new PathIcon
        {
            Data = geometry,
            Width = size,
            Height = size,
        };
        AutomationProperties.SetName(item, title);
        AutomationProperties.SetHelpText(item, description);
    }
}
