using System;

namespace mpv_winui.Domains.MpvConf;

/// <summary>
/// Screenshot settings have documented defaults in the shipped mpv.conf body.
/// A non-default choice made in the settings window still needs a managed-block
/// line; otherwise the later body line wins again on the next launch. An
/// unchanged default stays in the body alone, and a hand-written override is
/// filtered by the existing user-owned check before this policy is consulted.
/// </summary>
internal static class ManagedScreenshotPolicy
{
    internal static bool RequiresManagedOverride(
        string optionName, string desiredValue, string? bodyValue)
    {
        if (!optionName.StartsWith("screenshot-", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (bodyValue is null)
        {
            return false;
        }

        return !string.Equals(desiredValue, bodyValue, StringComparison.Ordinal);
    }
}
