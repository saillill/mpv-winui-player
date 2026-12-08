using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Dispatching;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace mpv_winui.Infrastructure.Common.View;

/// <summary>Owns the application accent ramp; contrast themes keep the system palette.</summary>
internal static class AccentColorManager
{
    private static readonly UISettings SystemColors = new();
    private static readonly AccessibilitySettings Accessibility = new();
    private static readonly HashSet<FrameworkElement> Roots = [];
    private static readonly string[] Keys = ["SystemAccentColor", "SystemAccentColorLight1",
        "SystemAccentColorLight2", "SystemAccentColorLight3", "SystemAccentColorDark1",
        "SystemAccentColorDark2", "SystemAccentColorDark3"];
    private static bool _initialized;
    private static DispatcherQueue? _dispatcher;

    internal static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        SystemColors.ColorValuesChanged += (_, _) => DispatchRefresh();
        Apply();
    }

    internal static void Register(FrameworkElement root) => Roots.Add(root);
    internal static void Unregister(FrameworkElement root) => Roots.Remove(root);

    private static void DispatchRefresh() => _dispatcher?.TryEnqueue(Apply);

    internal static Color Current => AppContext.AppSetting.AccentColorMode == "custom"
        && TryParse(AppContext.AppSetting.AccentColor, out var custom)
            ? custom : SystemColors.GetColorValue(UIColorType.Accent);

    internal static bool TryParse(string? value, out Color color)
    {
        var hex = value?.Trim().TrimStart('#') ?? string.Empty;
        if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            color = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }
        color = default;
        return false;
    }

    internal static void Apply()
    {
        var resources = Application.Current.Resources;
        var accent = Current;
        var ramp = AccentPalette.Create((uint)((accent.R << 16) | (accent.G << 8) | accent.B));
        for (var i = 0; i < Keys.Length; i++)
        {
            if (Accessibility.HighContrast) resources.Remove(Keys[i]);
            else resources[Keys[i]] = Color.FromArgb(255,
                (byte)(ramp[i] >> 16), (byte)(ramp[i] >> 8), (byte)ramp[i]);
        }

        // ThemeResource expressions are re-evaluated on a theme change. Refresh
        // each window in one dispatcher turn, preserving its requested theme.
        foreach (var root in new List<FrameworkElement>(Roots))
        {
            var requested = root.RequestedTheme;
            root.RequestedTheme = root.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            root.RequestedTheme = requested;
        }
    }

}
