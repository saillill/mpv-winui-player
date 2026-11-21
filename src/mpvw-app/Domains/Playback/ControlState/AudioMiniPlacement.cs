using System;
using System.Globalization;

namespace mpv_winui.Domains.Playback;

internal readonly record struct AudioMiniBounds(int X, int Y, int Width, int Height)
{
    internal AudioMiniBounds FitInside(AudioMiniBounds workArea, int minimumWidth, int minimumHeight)
    {
        var width = Math.Min(Math.Max(Width, minimumWidth), workArea.Width);
        var height = Math.Min(Math.Max(Height, minimumHeight), workArea.Height);
        return new(
            Math.Clamp(X, workArea.X, workArea.X + workArea.Width - width),
            Math.Clamp(Y, workArea.Y, workArea.Y + workArea.Height - height),
            width, height);
    }
}

internal readonly record struct AudioMiniSettings(AudioMiniBounds? Bounds, bool IsPinned, bool MeterEnabled)
{
    internal static AudioMiniSettings Default => new(null, true, false);

    internal static AudioMiniSettings Parse(string? text)
    {
        var parts = text?.Split(',');
        if (parts is not { Length: 6 }
            || !bool.TryParse(parts[4], out var pinned) || !bool.TryParse(parts[5], out var meter))
        {
            return Default;
        }

        AudioMiniBounds? bounds = null;
        if (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)
            && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var width)
            && int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var height)
            && width > 0 && height > 0)
        {
            bounds = new(x, y, width, height);
        }

        return new(bounds, pinned, meter);
    }

    internal string Serialize() => FormattableString.Invariant(
        $"{Bounds?.X},{Bounds?.Y},{Bounds?.Width},{Bounds?.Height},{IsPinned},{MeterEnabled}");
}
