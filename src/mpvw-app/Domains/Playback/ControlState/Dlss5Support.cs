using System;
using System.Collections.Generic;
using System.Globalization;

namespace mpv_winui.Domains.Playback;

/// <summary>What the display-adapter read produced.</summary>
internal enum Dlss5AdapterRead
{
    /// <summary>An NVIDIA adapter was found and named.</summary>
    Found,

    /// <summary>The adapters were read, and none of them is an NVIDIA one.</summary>
    NotFound,

    /// <summary>The adapters could not be read at all, so absence is not a finding.</summary>
    Unreadable,
}

/// <summary>Why DLSS 5 cannot be used for playback on this machine.</summary>
internal enum Dlss5Block
{
    /// <summary>
    /// NVIDIA has not published the SDK. Access is by developer partnership, so
    /// there is no license under which an application may integrate or ship it.
    /// </summary>
    SdkNotPublic,

    /// <summary>The official support matrix names the RTX 50 series, and this is not one.</summary>
    NotRtx50,

    /// <summary>Neural Rendering asks for driver 615.64 or newer.</summary>
    DriverTooOld,

    /// <summary>The driver version could not be read, so the minimum cannot be checked.</summary>
    DriverUnreadable,

    /// <summary>No NVIDIA display adapter was enumerated at all.</summary>
    NoNvidiaAdapter,

    /// <summary>The display adapters could not be read, which is not the same as there being none.</summary>
    AdapterUnreadable,

    /// <summary>
    /// The official contract cannot be satisfied by a decoder: Neural Rendering
    /// is guided by per-frame depth and by the motion vectors a 3D engine writes.
    ///
    /// <para>**Scope, corrected.** This is a fact about NVIDIA's official input
    /// contract, not about every possible path. Community bridges keep the same
    /// kernel and *synthesise* both guides from the decoded frame (estimated
    /// depth plus optical flow), which is why this block must never again be
    /// presented as the reason the feature is impossible. The card reports it as
    /// a property of the official route; the bridge is a separate capability with
    /// its own probed state.</para>
    /// </summary>
    NoEngineMotionVectors,
}

/// <summary>
/// What the card could read about the machine. Values, not a live query: the
/// verdict is a pure function of these, so it can be tested without a GPU.
/// </summary>
internal readonly record struct Dlss5Machine(
    Dlss5AdapterRead Adapter,
    string? AdapterName,
    int? DriverMajor,
    int? DriverMinor)
{
    /// <summary>True only when an NVIDIA adapter was actually read.</summary>
    internal bool NvidiaAdapterFound => Adapter == Dlss5AdapterRead.Found;

    /// <summary>The NVIDIA numbering (<c>621.47</c>), or null when it was not read.</summary>
    internal string? DriverVersion => DriverMajor is { } major && DriverMinor is { } minor
        ? string.Format(CultureInfo.InvariantCulture, "{0}.{1:00}", major, minor)
        : null;
}

/// <summary>
/// The requirements the *official* DLSS 5 route imposes, as a pure function.
///
/// <para>**What this type is, after the correction.** It is the answer to "what
/// does NVIDIA's own integration need", not the answer to "can this player show
/// Neural Rendering at all". The second question is answered by
/// <see cref="Dlss5BridgeSupport"/> from a probe of a real payload, because a
/// community bridge can run the same kernel on a card the official matrix does
/// not name by synthesising the guides a decoder cannot produce. Keeping the two
/// apart is the whole point of the split: the previous round collapsed them and
/// shipped a constant as if it were a measurement.</para>
/// </summary>
internal static class Dlss5Support
{
    /// <summary>The driver Neural Rendering asks for, from NVIDIA's own requirement.</summary>
    internal const int MinimumDriverMajor = 615;

    /// <summary>The minor half of <see cref="MinimumDriverMajor"/>.</summary>
    internal const int MinimumDriverMinor = 64;

    /// <summary>
    /// The blocks that hold for this machine, most fundamental first.
    ///
    /// A driver that could not be read is reported as unreadable rather than as
    /// too old: the row never claims a fact it did not observe.
    /// </summary>
    internal static IReadOnlyList<Dlss5Block> Evaluate(Dlss5Machine machine, bool sdkPubliclyAvailable)
    {
        var blocks = new List<Dlss5Block>(5);

        if (!sdkPubliclyAvailable)
        {
            blocks.Add(Dlss5Block.SdkNotPublic);
        }

        switch (machine.Adapter)
        {
            case Dlss5AdapterRead.Found when !IsRtx50Series(machine.AdapterName):
                blocks.Add(Dlss5Block.NotRtx50);
                break;
            case Dlss5AdapterRead.NotFound:
                blocks.Add(Dlss5Block.NoNvidiaAdapter);
                break;
            case Dlss5AdapterRead.Unreadable:
                // A failed read is not an absence. Saying "no NVIDIA adapter" here
                // would be a claim the machine never made.
                blocks.Add(Dlss5Block.AdapterUnreadable);
                break;
        }

        if (machine.DriverMajor is not { } major || machine.DriverMinor is not { } minor)
        {
            blocks.Add(Dlss5Block.DriverUnreadable);
        }
        else if (major < MinimumDriverMajor
            || (major == MinimumDriverMajor && minor < MinimumDriverMinor))
        {
            blocks.Add(Dlss5Block.DriverTooOld);
        }

        blocks.Add(Dlss5Block.NoEngineMotionVectors);
        return blocks;
    }

    /// <summary>
    /// Whether an adapter name is an RTX 50 series card.
    ///
    /// Read from the name because nothing reports the architecture: DXGI gives a
    /// description and the display class gives the same string, and neither
    /// carries a compute capability. "GeForce" is part of the test on purpose --
    /// <c>Quadro RTX 5000</c> and <c>RTX 5000 Ada Generation</c> both contain
    /// "RTX 50" and neither is a 50 series GeForce card.
    /// </summary>
    internal static bool IsRtx50Series(string? adapterName) =>
        adapterName is { Length: > 0 }
        && adapterName.Contains("GeForce RTX 50", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The driver version in NVIDIA's numbering, from the UMD version DXGI and WMI
/// report.
///
/// <c>32.0.16.2147</c> is <c>621.47</c>: the last five digits of the two
/// trailing components, split 3 + 2. The Windows build number in front is not
/// part of it, which is why the conversion is here and not in the caller.
/// </summary>
internal static class NvidiaDriverVersion
{
    /// <summary>The NVIDIA numbering, or null when the text is not a UMD version.</summary>
    internal static (int Major, int Minor)? Parse(string? umdVersion)
    {
        if (string.IsNullOrWhiteSpace(umdVersion))
        {
            return null;
        }

        var parts = umdVersion.Trim().Split('.');
        if (parts.Length < 4)
        {
            return null;
        }

        // The two trailing components carry the five digits; anything shorter is
        // a different versioning scheme, and guessing at it would invent a
        // driver number the machine never reported.
        var digits = parts[^2] + parts[^1];
        if (digits.Length < 5
            || !int.TryParse(digits[^5..^2], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || !int.TryParse(digits[^2..], NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
        {
            return null;
        }

        return (major, minor);
    }
}
