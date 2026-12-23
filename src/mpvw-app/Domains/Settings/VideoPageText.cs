using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The words and the glyph a video page shows, resolved from the current
/// language on demand.
///
/// <para>Split from <see cref="SettingsBrowsePages"/> on purpose: the browse
/// table is a projection of the option tree and is exercised by the conf test
/// project, which does not link AppLang. Keeping the strings here leaves the
/// table pure data and keeps this file out of that compile, so a test can assert
/// "which page does this row land on" without dragging the whole language into a
/// plain net10.0 project.</para>
///
/// <para>Every caption is the short function word the page is about. The
/// descriptions are one clause; the long explanation of what a filter does
/// belongs on the row, in the option's own help text, not on the card that opens
/// the page.</para>
/// </summary>
internal static class VideoPageText
{
    internal static string Caption(string group)
    {
        var lang = AppContext.AppLang;
        return group switch
        {
            SettingsBrowsePages.VideoDecodePage => lang.SectionVideoDecode,
            SettingsBrowsePages.VideoOutputPage => lang.SectionGenVideoOutput,
            SettingsBrowsePages.VideoImagePage => lang.SectionVideoImage,
            SettingsBrowsePages.VideoScalePage => lang.SectionGenVideoScale,
            SettingsBrowsePages.VideoHdrPage => lang.SectionGenColourHdr,
            SettingsBrowsePages.VideoFiltersShadersGroup => lang.SettingsFiltersShadersSection,
            SettingsBrowsePages.VideoNvidiaGroup => lang.ShellNvidiaTitle,
            SettingsBrowsePages.VideoInterpolationGroup => lang.SectionInterpolation,
            SettingsBrowsePages.VideoSyncPage => lang.SectionVideoSync,
            SettingsBrowsePages.VideoScreenshotPage => lang.SectionGenScreenshot,
            SettingsBrowsePages.VideoShaderSettingsGroup => lang.ShellShaderSettingsTitle,
            SettingsBrowsePages.VideoDlss5Group => lang.ShellDlss5Name,
            _ => string.Empty,
        };
    }

    internal static string Description(string group)
    {
        var lang = AppContext.AppLang;
        return group switch
        {
            SettingsBrowsePages.VideoDecodePage => lang.SectionDescVideoDecode,
            SettingsBrowsePages.VideoOutputPage => lang.SectionDescGenVideoOutput,
            SettingsBrowsePages.VideoImagePage => lang.SectionDescVideoImage,
            SettingsBrowsePages.VideoScalePage => lang.SectionDescGenVideoScale,
            SettingsBrowsePages.VideoHdrPage => lang.SectionDescGenColourHdr,
            SettingsBrowsePages.VideoFiltersShadersGroup => lang.SettingsFiltersShadersSectionDesc,
            SettingsBrowsePages.VideoNvidiaGroup => lang.ShellNvidiaDescription,
            SettingsBrowsePages.VideoInterpolationGroup => lang.ShellInterpolationDescription,
            SettingsBrowsePages.VideoSyncPage => lang.SectionDescVideoSync,
            SettingsBrowsePages.VideoScreenshotPage => lang.SectionDescGenScreenshot,
            SettingsBrowsePages.VideoShaderSettingsGroup => lang.ShellShaderSettingsDescription,
            SettingsBrowsePages.VideoDlss5Group => lang.ShellDlss5PageDescription,
            _ => string.Empty,
        };
    }

    internal static string Glyph(string group) =>
        SettingsBrowsePages.VideoPageFor(group)?.Glyph ?? SettingsSections.FallbackIcon;
}
