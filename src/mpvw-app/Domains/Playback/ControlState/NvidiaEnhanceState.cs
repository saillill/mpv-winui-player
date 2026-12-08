using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace mpv_winui.Domains.Playback;

/// <summary>What the NVIDIA card can honestly say about the moment it was read.</summary>
internal enum NvidiaStatus
{
    /// <summary>Nothing is loaded, so neither script has an opinion yet.</summary>
    NoVideo,

    /// <summary>The user turned this feature off.</summary>
    Off,

    /// <summary>The filter is in mpv's chain, and enabled.</summary>
    Mounted,

    /// <summary>The filter is in the chain but toggled off (<c>@label:!filter</c>).</summary>
    MountedDisabled,

    /// <summary>The script stepped aside because another video filter is active.</summary>
    Yielded,

    /// <summary>VSR only: the source is already at or above 4K.</summary>
    Above4K,

    /// <summary>RTX Video HDR only: the source is HDR, and the script never doubles it.</summary>
    SourceIsHdr,

    /// <summary>RTX Video HDR only: the display is not in HDR output, so auto mode declines.</summary>
    DisplayNotHdr,

    /// <summary>Video parameters were not readable yet, or the mount has not landed.</summary>
    Pending,

    /// <summary>A hand-written <c>vf</c> line owns the chain, so the row does not apply.</summary>
    ConfigOwned,
}

/// <summary>Which RTX Video HDR mode a row asks for.</summary>
internal enum NvidiaHdrRequest
{
    Off,
    Auto,
    On,
}

/// <summary>Everything one status evaluation needs, as values.</summary>
internal readonly record struct NvidiaSnapshot(
    string? FilterChain,
    bool VideoLoaded,
    int? Width,
    int? Height,
    string? SourceGamma,
    double? SourceSigPeak,
    double? SourceMaxLuma,
    string? TargetGamma,
    string? DisplayColorKind,
    bool FilterChainOwnedByConfig,
    bool VsrRequested,
    NvidiaHdrRequest HdrRequest);

/// <summary>The two verdicts, one per row.</summary>
internal readonly record struct NvidiaReport(NvidiaStatus Vsr, double? VsrScale, NvidiaStatus Hdr)
{
    internal static NvidiaReport Evaluate(NvidiaSnapshot snapshot)
    {
        var chain = NvidiaFilterChain.Parse(snapshot.FilterChain);
        return new NvidiaReport(
            EvaluateVsr(snapshot, chain),
            chain.VsrScale,
            EvaluateHdr(snapshot, chain));
    }

    /// <summary>
    /// VSR, in the order <c>vsr_auto.lua</c> decides it.
    ///
    /// The chain comes first on purpose. A switch is a request; the chain is
    /// the result, and a result outranks a preference in both directions: a
    /// mounted filter is reported mounted even when the row is now off or when
    /// a hand-written <c>vf</c> line owns the chain, because either claim
    /// ("off", "config-owned") contradicts what mpv is visibly doing.
    /// </summary>
    private static NvidiaStatus EvaluateVsr(NvidiaSnapshot snapshot, NvidiaFilterChain chain)
    {
        // A chain left over from the previous file is not a mount for this one:
        // both scripts run on file-loaded, and mpv clears vf when playback stops.
        if (!snapshot.VideoLoaded)
        {
            return NvidiaStatus.NoVideo;
        }

        if (chain.VsrPresent)
        {
            return chain.VsrEnabled ? NvidiaStatus.Mounted : NvidiaStatus.MountedDisabled;
        }

        if (snapshot.FilterChainOwnedByConfig)
        {
            return NvidiaStatus.ConfigOwned;
        }

        if (!snapshot.VsrRequested)
        {
            return NvidiaStatus.Off;
        }

        // The script removes @vsr when another filter appears, before it looks
        // at the resolution, so "yielded" is the truer answer than "wrong
        // resolution" while both are true. RTX Video HDR is not another filter.
        if (chain.OtherFiltersPresent)
        {
            return NvidiaStatus.Yielded;
        }

        if (snapshot.Width is not { } width || snapshot.Height is not { } height)
        {
            return NvidiaStatus.Pending;
        }

        if (width >= 3840 || height >= 2160)
        {
            return NvidiaStatus.Above4K;
        }

        // The script should have mounted it; it has not landed yet (the vf list
        // updates asynchronously, and a seek removes it temporarily).
        return NvidiaStatus.Pending;
    }

    /// <summary>
    /// RTX Video HDR: <c>hdr_auto.lua</c> refuses HDR sources outright, and in
    /// auto mode also refuses while the display is not in HDR output.
    /// </summary>
    private static NvidiaStatus EvaluateHdr(NvidiaSnapshot snapshot, NvidiaFilterChain chain)
    {
        if (!snapshot.VideoLoaded)
        {
            return NvidiaStatus.NoVideo;
        }

        if (chain.HdrPresent)
        {
            return chain.HdrEnabled ? NvidiaStatus.Mounted : NvidiaStatus.MountedDisabled;
        }

        if (snapshot.FilterChainOwnedByConfig)
        {
            return NvidiaStatus.ConfigOwned;
        }

        if (snapshot.HdrRequest == NvidiaHdrRequest.Off)
        {
            return NvidiaStatus.Off;
        }

        switch (SourceKind(snapshot))
        {
            case true:
                return NvidiaStatus.SourceIsHdr;
            case null:
                return NvidiaStatus.Pending;
        }

        if (snapshot.HdrRequest == NvidiaHdrRequest.Auto && !DisplayIsHdr(snapshot))
        {
            return NvidiaStatus.DisplayNotHdr;
        }

        return NvidiaStatus.Pending;
    }

    /// <summary>True = HDR source, false = SDR, null = not enough information.</summary>
    private static bool? SourceKind(NvidiaSnapshot snapshot)
    {
        var known = false;
        var hdr = false;

        if (snapshot.SourceGamma is { Length: > 0 } gamma)
        {
            known = true;
            var normalised = gamma.ToLowerInvariant();
            if (normalised is "pq" or "st2084" or "hlg")
            {
                hdr = true;
            }
        }

        if (snapshot.SourceSigPeak is { } peak)
        {
            known = true;
            if (peak > 1.001)
            {
                hdr = true;
            }
        }

        if (snapshot.SourceMaxLuma is { } maxLuma)
        {
            known = true;
            if (maxLuma > 203)
            {
                hdr = true;
            }
        }

        return known ? hdr : null;
    }

    /// <summary>
    /// The display rule <c>hdr_auto.lua</c> uses: a definite SDR target means no,
    /// anything unrecognised falls back to the monitor kind the app publishes,
    /// because in composition mode mpv cannot read the monitor itself.
    /// </summary>
    private static bool DisplayIsHdr(NvidiaSnapshot snapshot)
    {
        if (snapshot.TargetGamma is { Length: > 0 } gamma)
        {
            var normalised = gamma.ToLowerInvariant();
            if (normalised is "pq" or "st2084" or "hlg")
            {
                return true;
            }

            if (normalised is "srgb" or "bt.709" or "709")
            {
                return false;
            }
        }

        return string.Equals(snapshot.DisplayColorKind, "HDR", StringComparison.Ordinal);
    }
}

/// <summary>
/// The parts of mpv's <c>vf</c> text this feature has to recognise.
///
/// Quoting is not re-implemented here: <see cref="MpvFilterChain.Split"/> already
/// skips <c>%N%</c>-quoted lavfi graphs and quoted strings whole, and it takes
/// the separator as an argument so one implementation covers both the comma
/// between filters and the colon between a filter's parameters.
/// </summary>
internal readonly record struct NvidiaFilterChain(
    bool VsrPresent,
    bool VsrEnabled,
    bool HdrPresent,
    bool HdrEnabled,
    bool OtherFiltersPresent,
    double? VsrScale)
{
    private const string VsrLabel = "vsr";
    private const string FilterName = "d3d11vpp";
    private const string VsrScalingMode = "scaling-mode";
    private const string NvidiaScaling = "nvidia";
    private const string HdrParameter = "nvidia-true-hdr";

    internal static NvidiaFilterChain Parse(string? chain)
    {
        var vsrPresent = false;
        var vsrEnabled = false;
        var hdrPresent = false;
        var hdrEnabled = false;
        var other = false;
        double? scale = null;

        foreach (var entry in MpvFilterChain.Split(chain ?? string.Empty))
        {
            var filter = entry.Trim();
            if (filter.Length == 0)
            {
                continue;
            }

            var disabled = false;
            var label = string.Empty;
            var body = filter;

            if (body.StartsWith('@'))
            {
                var colon = body.IndexOf(':');
                if (colon < 0)
                {
                    // A bare "@label" carries no filter, which is how a filter
                    // with an empty parameter list reads back.
                    continue;
                }

                label = body[1..colon];
                body = body[(colon + 1)..];
                if (body.StartsWith('!'))
                {
                    disabled = true;
                    body = body[1..];
                }
            }

            var equals = body.IndexOf('=');
            var name = equals < 0 ? body : body[..equals];
            var parameters = equals < 0 ? string.Empty : body[(equals + 1)..];

            // `vsr_auto.lua` skips anything labelled @vsr when it asks "is some
            // other filter active", so this branch has to skip it too -- even
            // when it is not the NVIDIA upscale, in which case it is simply not
            // VSR rather than a conflict.
            if (string.Equals(label, VsrLabel, StringComparison.Ordinal))
            {
                if (string.Equals(name, FilterName, StringComparison.Ordinal)
                    && HasNvidiaScaling(parameters))
                {
                    vsrPresent = true;
                    vsrEnabled |= !disabled;
                    scale ??= ReadScale(parameters);
                }

                continue;
            }

            // RTX Video HDR is recognised by its parameter, not by a label:
            // vsr_auto.lua does the same, so an unlabelled or differently
            // labelled nvidia-true-hdr pass still stacks with VSR.
            if (string.Equals(name, FilterName, StringComparison.Ordinal)
                && HasHdrParameter(parameters))
            {
                hdrPresent = true;
                hdrEnabled |= !disabled;
                continue;
            }

            other = true;
        }

        return new NvidiaFilterChain(vsrPresent, vsrEnabled, hdrPresent, hdrEnabled, other, scale);
    }

    private static bool HasNvidiaScaling(string parameters)
    {
        foreach (var pair in Parameters(parameters))
        {
            if (string.Equals(pair.Key, VsrScalingMode, StringComparison.Ordinal))
            {
                return string.Equals(pair.Value, NvidiaScaling, StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    private static bool HasHdrParameter(string parameters)
    {
        foreach (var pair in Parameters(parameters))
        {
            if (!string.Equals(pair.Key, HdrParameter, StringComparison.Ordinal))
            {
                continue;
            }

            // A flag parameter reads back as `nvidia-true-hdr=` (empty) or with
            // an explicit value; an empty value means on. The value may arrive
            // quoted, which is the same on/off question.
            var value = NvidiaUserData.Unquote(pair.Value).Trim().ToLowerInvariant();
            return value is not ("no" or "false" or "0");
        }

        return false;
    }

    /// <summary>
    /// <c>scale=</c> as mpv prints it, in the invariant culture: the bundled
    /// right-click menu mounts 1.5x, which a locale-aware parse would turn into
    /// nothing on a comma-decimal machine.
    /// </summary>
    private static double? ReadScale(string parameters)
    {
        foreach (var pair in Parameters(parameters))
        {
            if (string.Equals(pair.Key, "scale", StringComparison.Ordinal))
            {
                return double.TryParse(pair.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                    ? value
                    : null;
            }
        }

        return null;
    }

    private static IEnumerable<(string Key, string Value)> Parameters(string parameters)
    {
        foreach (var pair in MpvFilterChain.Split(parameters, ':'))
        {
            var part = pair.Trim();
            if (part.Length == 0)
            {
                continue;
            }

            var equals = part.IndexOf('=');
            yield return equals < 0
                ? (part, string.Empty)
                : (part[..equals], part[(equals + 1)..]);
        }
    }
}

/// <summary>
/// The <c>user-data</c> values the card reads, as values.
///
/// A string read of a <c>user-data</c> key comes back quoted
/// (<c>"HDR"</c>), which <c>hdr_auto.lua</c> records as the reason RTX Video
/// HDR never engaged when the published monitor kind was compared without
/// stripping the quotes. Both spellings are accepted here, so the answer does
/// not depend on which read path produced it.
/// </summary>
internal static class NvidiaUserData
{
    /// <summary>Strips one surrounding pair of double quotes and their escapes.</summary>
    internal static string Unquote(string? value)
    {
        if (value is not { Length: >= 2 } || value[0] != '"' || value[^1] != '"')
        {
            return value ?? string.Empty;
        }

        var inner = value[1..^1];
        if (inner.IndexOf('\\') < 0)
        {
            return inner;
        }

        var builder = new StringBuilder(inner.Length);
        for (var i = 0; i < inner.Length; i++)
        {
            if (inner[i] == '\\' && i + 1 < inner.Length && inner[i + 1] is '"' or '\\')
            {
                builder.Append(inner[i + 1]);
                i++;
                continue;
            }

            builder.Append(inner[i]);
        }

        return builder.ToString();
    }

    /// <summary>A <c>yes/no</c> flag, or null when the value is missing or not a flag.</summary>
    internal static bool? Flag(string? value) => Unquote(value).Trim().ToLowerInvariant() switch
    {
        "yes" or "true" or "1" => true,
        "no" or "false" or "0" => false,
        _ => null,
    };

    /// <summary>The session HDR mode (<c>user-data/hdr-auto/mode</c>), or null.</summary>
    internal static NvidiaHdrRequest? HdrMode(string? value) => Unquote(value).Trim().ToLowerInvariant() switch
    {
        "auto" => NvidiaHdrRequest.Auto,
        "on" => NvidiaHdrRequest.On,
        "off" => NvidiaHdrRequest.Off,
        _ => null,
    };
}
