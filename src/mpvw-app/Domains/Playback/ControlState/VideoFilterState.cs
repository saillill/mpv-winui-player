using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace mpv_winui.Domains.Playback;

internal enum VideoFilterMode
{
    None,
    Sharpen,
    Blur,
    SharpenAndBlur,
}

/// <summary>
/// The two quick-panel video effects inside mpv's single <c>vf</c> filter
/// chain. Other filters in the chain are preserved.
/// </summary>
internal readonly record struct VideoFilterSnapshot(
    VideoFilterMode Mode,
    IReadOnlyList<string> PreservedFilters)
{
    private const string SharpenLabel = "@mpvw-sharpen:";
    private const string BlurLabel = "@mpvw-blur:";
    private const string SharpenGraph = "unsharp=5:5:1.0";
    private const string BlurGraph = "gblur=sigma=1.0";

    public static VideoFilterSnapshot Parse(string? vf)
    {
        if (string.IsNullOrWhiteSpace(vf))
        {
            return new VideoFilterSnapshot(VideoFilterMode.None, []);
        }

        var sharpen = false;
        var blur = false;
        var preserved = new List<string>();

        foreach (var filter in MpvFilterChain.Split(vf))
        {
            if (IsOwned(filter, SharpenLabel, SharpenGraph))
            {
                sharpen |= !filter.StartsWith($"{SharpenLabel}!", StringComparison.Ordinal);
                continue;
            }

            if (IsOwned(filter, BlurLabel, BlurGraph))
            {
                blur |= !filter.StartsWith($"{BlurLabel}!", StringComparison.Ordinal);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                preserved.Add(filter.Trim());
            }
        }

        var mode = (sharpen, blur) switch
        {
            (true, true) => VideoFilterMode.SharpenAndBlur,
            (true, false) => VideoFilterMode.Sharpen,
            (false, true) => VideoFilterMode.Blur,
            _ => VideoFilterMode.None,
        };

        return new VideoFilterSnapshot(mode, preserved);
    }

    private static bool IsOwned(string filter, string label, string legacyGraph) =>
        filter.StartsWith(label, StringComparison.Ordinal)
        || (filter.StartsWith("lavfi=", StringComparison.Ordinal) && MpvFilterChain.Graph(filter) == legacyGraph);

    /// <summary>
    /// Resolve one toggle without allowing both effect buttons to remain on.
    /// When the live chain already contains both, turning one off leaves the
    /// other on; turning one on selects that effect alone.
    /// </summary>
    public VideoFilterMode Toggle(VideoFilterMode clicked, bool isOn)
    {
        if (isOn)
        {
            return clicked;
        }

        if (Mode == clicked)
        {
            return VideoFilterMode.None;
        }

        if (Mode == VideoFilterMode.SharpenAndBlur)
        {
            return clicked == VideoFilterMode.Sharpen
                ? VideoFilterMode.Blur
                : VideoFilterMode.Sharpen;
        }

        return Mode;
    }

    public string Compose(VideoFilterMode mode)
    {
        var filters = new List<string>(PreservedFilters);
        if (mode is VideoFilterMode.Sharpen or VideoFilterMode.SharpenAndBlur)
        {
            filters.Add($"{SharpenLabel}lavfi=[{SharpenGraph}]");
        }

        if (mode is VideoFilterMode.Blur or VideoFilterMode.SharpenAndBlur)
        {
            filters.Add($"{BlurLabel}lavfi=[{BlurGraph}]");
        }

        return string.Join(",", filters);
    }

}

internal static class MpvFilterChain
{
    public static string Graph(string filter)
    {
        var bracket = filter.IndexOf("lavfi=[", StringComparison.Ordinal);
        if (bracket >= 0 && filter.EndsWith(']'))
        {
            return filter[(bracket + "lavfi=[".Length)..^1];
        }
        var graph = filter.IndexOf("lavfi=graph=", StringComparison.Ordinal);
        if (graph >= 0)
        {
            var argument = filter[(graph + "lavfi=graph=".Length)..];
            return QuotedEnd(argument, 0, out _) ? argument[(argument.IndexOf('%', 1) + 1)..] : argument;
        }
        return filter;
    }

    private static bool QuotedEnd(string value, int start, out int end)
    {
        end = start;
        if (start >= value.Length || value[start] != '%')
        {
            return false;
        }
        var separator = value.IndexOf('%', start + 1);
        if (separator < 0 || !int.TryParse(value.AsSpan(start + 1, separator - start - 1), out var bytes)
            || bytes < 0 || bytes > 3L * (value.Length - separator - 1))
        {
            return false;
        }
        end = separator;
        while (bytes > 0 && end + 1 < value.Length)
        {
            var width = char.IsSurrogatePair(value, end + 1) ? 2 : 1;
            bytes -= Encoding.UTF8.GetByteCount(value.AsSpan(end + 1, width));
            end += width;
        }
        return bytes == 0;
    }

    /// <summary>
    /// Splits a filter string on <paramref name="separator"/> at the top level
    /// only: a <c>%N%</c>-quoted lavfi graph and a quoted string are skipped
    /// whole, so neither can be mistaken for a separator. The default split is
    /// the comma between filters; <c>:</c> splits one filter's parameters with
    /// the same quoting rules.
    /// </summary>
    public static IEnumerable<string> Split(string value, char separator = ',')
    {
        var depth = 0;
        var start = 0;
        var quote = '\0';

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (quote != '\0')
            {
                if (c == quote && (i == 0 || value[i - 1] != '\\'))
                {
                    quote = '\0';
                }
                continue;
            }

            // libmpv emits graph=%<UTF-8 byte count>%<argument> on readback.
            if (c == '%' && QuotedEnd(value, i, out var end))
            {
                i = end;
                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
                continue;
            }

            if (c is '[' or '(' or '{')
            {
                depth++;
                continue;
            }

            if (c is ']' or ')' or '}')
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (c == separator && depth == 0)
            {
                yield return value[start..i];
                start = i + 1;
            }
        }

        yield return value[start..];
    }
}
