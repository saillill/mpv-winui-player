using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The words and glyph of a 桌面 semantic page, resolved from the current
/// language on demand. Kept out of <see cref="SettingsBrowsePages"/> so the pure
/// page-ownership table can be tested without the WinUI language graph.
/// </summary>
internal static class SettingsDesktopText
{
    internal static string Caption(string group)
    {
        var lang = AppContext.AppLang;
        return group switch
        {
            SettingsBrowsePages.DesktopAppearancePage => lang.SettingsAppearanceGroup,
            SettingsBrowsePages.DesktopWindowPage => lang.ShellDesktopWindowCaption,
            SettingsBrowsePages.DesktopPipPage => lang.SectionWindowPiP,
            SettingsBrowsePages.DesktopInputPage => lang.SectionGenWindowInput,
            SettingsBrowsePages.DesktopSystemPage => lang.ShellDesktopSystemCaption,
            SettingsBrowsePages.DesktopApplicationPage => lang.ShellDesktopApplicationCaption,
            SettingsBrowsePages.DesktopPlaybackPage => lang.ShellDesktopPlaybackCaption,
            SettingsBrowsePages.DesktopMediaPage => lang.ShellDesktopMediaCaption,
            SettingsBrowsePages.DesktopEncodingPage => lang.SectionGenGeneralEncoding,
            SettingsBrowsePages.DesktopColourGpuPage => lang.ShellDesktopColourGpuCaption,
            SettingsBrowsePages.DesktopConfigPage => lang.ShellDesktopConfigCaption,
            _ => string.Empty,
        };
    }

    internal static string Description(string group)
    {
        var lang = AppContext.AppLang;
        return group switch
        {
            SettingsBrowsePages.DesktopAppearancePage => lang.SectionDescPlayerAppearance,
            SettingsBrowsePages.DesktopWindowPage => lang.ShellDesktopWindowDescription,
            SettingsBrowsePages.DesktopPipPage => lang.SectionDescWindowPiP,
            SettingsBrowsePages.DesktopInputPage => lang.SectionDescGenInputBehavior,
            SettingsBrowsePages.DesktopSystemPage => lang.ShellDesktopSystemDescription,
            SettingsBrowsePages.DesktopApplicationPage => lang.ShellDesktopApplicationDescription,
            SettingsBrowsePages.DesktopPlaybackPage => lang.ShellDesktopPlaybackDescription,
            SettingsBrowsePages.DesktopMediaPage => lang.ShellDesktopMediaDescription,
            SettingsBrowsePages.DesktopEncodingPage => lang.SectionDescGenGeneralEncoding,
            SettingsBrowsePages.DesktopColourGpuPage => lang.ShellDesktopColourGpuDescription,
            SettingsBrowsePages.DesktopConfigPage => lang.ShellDesktopConfigDescription,
            _ => string.Empty,
        };
    }

    internal static string Glyph(string group) =>
        SettingsBrowsePages.DesktopPageFor(group)?.Glyph ?? SettingsSections.FallbackIcon;
}
