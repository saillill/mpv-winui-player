using System.Collections.Generic;
using System.Linq;
namespace mpv_winui.Domains.Settings.Layout;
internal static class SettingsPreviewPolicy
{
    internal static string? Resolve(string? category, IEnumerable<string>? keys)
    {
        if (keys is null) return null;
        var names = keys.ToHashSet(System.StringComparer.Ordinal);
        bool Has(params string[] candidates) => candidates.Any(names.Contains);
        return category switch
        {
            "desktop" or "appearance" when Has("ThemeType", "BackdropType", "UiFont") => "desktop",
            "desktop" or "appearance" when Has("ControlBarLayout", "PlayerStyle") => "controls",
            "subtitles" when Has("SubPos", "SubAlignX", "SubAlignY", "SubMarginX", "SubMarginY", "SubMarginYOffset") => "subtitle-position",
            "subtitles" when Has("SubFont", "SubFontSize", "SubColor", "SubOutlineSize", "SubOutlineColor", "SubBold", "SubItalic", "SubScale") => "subtitle-style",
            "osd" or "shortcuts-actions" or "appearance" when Has("OsdAlignX", "OsdAlignY", "OsdMarginX", "OsdMarginY", "OsdMarginYOffset") => "osd-position",
            "osd" or "shortcuts-actions" or "appearance" when Has("OsdFont", "OsdFontSize", "OsdColor", "OsdOutlineColor", "OsdOutlineSize", "OsdScale", "OsdBold", "OsdItalic") => "osd-style",
            _ => null,
        };
    }
}
