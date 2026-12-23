using System;
using System.IO;

namespace mpv_winui.Domains.Interpolation;

/// <summary>Filter-chain arithmetic and the small facts the card reports.</summary>
internal static class InterpolationSupport
{
    internal const string FilterLabel = "mpvw-rife";

    /// <summary>The only rate this product offers: the one measured in stage 4A7.</summary>
    internal const int Factor = 2;

    internal const string Model = "v4_10";

    internal static string BuildFilter(string vpyPath)
    {
        // The option layer rejects an escaped drive colon; the unescaped
        // forward-slash form is what stage 4A5 proved mounts. `vf pre` is used
        // by the controller so the graph sees the source resolution, not the
        // RTX Video 4K output that follows it.
        var path = vpyPath.Replace('\\', '/');
        return $"@{FilterLabel}:vapoursynth=file={path}:buffered-frames=4:concurrent-frames=2";
    }

    internal static bool IsMounted(string? vf) =>
        !string.IsNullOrEmpty(vf)
        && (vf.Contains("@" + FilterLabel + ":", StringComparison.Ordinal)
            || vf.Contains(FilterLabel + ":", StringComparison.Ordinal));

    /// <summary>
    /// True only when mpv both keeps the label and lists a live vapoursynth
    /// filter. A filter whose script failed stays in <c>vf</c> long enough to
    /// read back, so the label alone would report a failed attach as success.
    /// </summary>
    internal static bool FilterIsActive(string? vf, string? filters) =>
        IsMounted(vf)
        && !string.IsNullOrEmpty(filters)
        && filters.Contains("vapoursynth", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The runtime signal that the graph is actually producing doubled frames.
    /// `filters` is not always populated for a user filter even after it runs,
    /// so the output rate is checked as well: a mounted label plus at least
    /// 1.5x the source rate can only come from interpolation.
    /// </summary>
    internal static bool FilterIsActive(string? vf, string? filters, double? outputFps, double? sourceFps) =>
        FilterIsActive(vf, filters)
        || (IsMounted(vf)
            && outputFps is { } output
            && ((sourceFps is { } source && source > 0 && output >= source * 1.5)
                // The card can be read before `container-fps` is published; the
                // only rates this chain accepts are 24/30, so a mounted filter
                // reporting at least 40 output frames/s is interpolating.
                || output >= 40));

    internal static bool CoreSupportsVapourSynth(string? optionInfoVf) =>
        !string.IsNullOrEmpty(optionInfoVf)
        && optionInfoVf.Contains("\"vapoursynth\"", StringComparison.OrdinalIgnoreCase);

    internal static string DescribeCore(string? actualPath, string? mpvVersion)
    {
        var version = string.IsNullOrWhiteSpace(mpvVersion) ? "mpv" : mpvVersion.Trim();
        if (string.IsNullOrWhiteSpace(actualPath))
        {
            return version;
        }

        return $"{version} · {actualPath}";
    }

    internal static string ShortHash(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
            return hash[..12];
        }
        catch
        {
            return "?";
        }
    }
}
