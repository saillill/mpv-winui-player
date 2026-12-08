using System;

namespace mpv_winui.Infrastructure.Common;

/// <summary>A theme-independent accent ramp with readable light/dark foreground steps.</summary>
internal static class AccentPalette
{
    internal static uint[] Create(uint rgb) =>
    [
        0xFF000000 | rgb,
        Light(rgb, .22), Light(rgb, .45), Light(rgb, .72),
        Dark(rgb, .22), Dark(rgb, .45), Dark(rgb, .72),
    ];

    internal static double Luminance(uint rgb)
    {
        static double Linear(uint value)
        {
            var s = value / 255.0;
            return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
        }
        return .2126 * Linear((rgb >> 16) & 255) + .7152 * Linear((rgb >> 8) & 255) + .0722 * Linear(rgb & 255);
    }

    private static uint Light(uint rgb, double amount)
    {
        var result = Mix(rgb, 255, amount);
        while ((Luminance(result) + .05) / .05 < 4.5 && amount < 1)
            result = Mix(rgb, 255, amount = Math.Min(1, amount + .01));
        return result;
    }

    private static uint Dark(uint rgb, double amount)
    {
        var result = Mix(rgb, 0, amount);
        while (1.05 / (Luminance(result) + .05) < 4.5 && amount < 1)
            result = Mix(rgb, 0, amount = Math.Min(1, amount + .01));
        return result;
    }

    private static uint Mix(uint rgb, int target, double amount)
    {
        uint Channel(int shift)
        {
            var value = (rgb >> shift) & 255;
            return (uint)Math.Round(value + (target - value) * amount);
        }
        return 0xFF000000 | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }
}
