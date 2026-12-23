using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// Pure v10.8.0 field table for the RenoDX keys the app exposes. Kept separate
/// from the file writer so conf tests can pin the exact ranges and defaults
/// without touching the Windows/UI layers.
/// </summary>
internal static class Dlss5RenoDxSpec
{
    internal sealed record Field(string Key, double Default, double Min, double Max);

    internal static readonly Field[] ManagedFields =
    [
        new("NRIntensity", 1.0, 0.0, 1.0),
        new("NRAutoMask", 1.0, 0.0, 1.0),
        new("NRSkinStructure", -1.0, -1.0, 1.0),
        new("NRLocalTone", 1.0, 0.0, 2.0),
        new("NRLocalStructure", 1.0, 0.0, 2.0),
        new("NRTransferStrength", 1.0, 0.0, 1.0),
        new("NRColorStrength", 1.0, 0.0, 1.0),
        new("NRDetailStability", 0.0, 0.0, 2.0),
        new("NRPasses", 1.0, 1.0, 4.0),
        new("NRResolutionScale", 1.0, 0.33, 1.0),
    ];

    private static readonly Dictionary<string, Field> Index =
        ManagedFields.ToDictionary(field => field.Key, System.StringComparer.OrdinalIgnoreCase);

    internal static Field FieldFor(string key) => Index[key];
}
