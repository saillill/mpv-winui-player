using System;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Maps mpv's live <c>video-aspect-override</c> readback onto the four zoom
/// menu presets. This is the only rule that decides which — if any — entry is
/// ticked; nothing here remembers what was clicked last.
///
/// <para>The shipped libmpv reports this float option through
/// <c>MPV_FORMAT_STRING</c> with six decimal places. The constants below are
/// exactly what its own <c>mpv_set_property_string</c> readback produces for
/// the four tags the menu sends. Comparison is deliberately exact: an
/// arbitrary override (2.35:1, 1.85, 1.7777, 0, -1, …) or an unreadable /
/// unknown value must not light up a preset it is not. A different mpv string
/// format can only make the menu tick less (none), never tick wrongly.</para>
/// </summary>
internal static class AspectRatioOverrideMenuState
{
    public const string PropertyName = "video-aspect-override";

    public const string AutoTag = "no";
    public const string Ratio43Tag = "4:3";
    public const string Ratio169Tag = "16:9";
    public const string Ratio1610Tag = "16:10";

    private const string AutoReadback = "-2.000000";
    private const string Ratio43Readback = "1.333333";
    private const string Ratio169Readback = "1.777778";
    private const string Ratio1610Readback = "1.600000";

    /// <summary>
    /// Returns the preset tag whose effective value mpv is reporting, or null
    /// when the readback is unavailable, unrecognised, or a custom override.
    /// </summary>
    public static string? MatchTag(string? readback)
    {
        if (string.IsNullOrWhiteSpace(readback))
        {
            return null;
        }

        return readback.Trim() switch
        {
            AutoReadback => AutoTag,
            Ratio43Readback => Ratio43Tag,
            Ratio169Readback => Ratio169Tag,
            Ratio1610Readback => Ratio1610Tag,
            _ => null,
        };
    }

    /// <summary>True only for the one preset mpv's live readback matches.</summary>
    public static bool IsChecked(string? readback, string tag) =>
        string.Equals(MatchTag(readback), tag, StringComparison.Ordinal);
}
