using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui.Domains.Settings;

/// <summary>Shared names for cards, breadcrumbs, search and reset scopes.</summary>
internal static class SettingsTopNavigationText
{
    internal static string Caption(string key)
    {
        var lang = AppContext.AppLang;
        return key switch
        {
            SettingsTopNavigation.GeneralCategory => lang.ShellUi28CategoryGeneral,
            SettingsTopNavigation.AppearanceCategory => lang.ShellUi28CategoryAppearance,
            SettingsTopNavigation.PlaybackCategory => lang.ShellUi28CategoryPlayback,
            SettingsTopNavigation.VideoCategory => lang.ShellUi28CategoryVideo,
            SettingsTopNavigation.AudioCategory => lang.ShellUi28CategoryAudio,
            SettingsTopNavigation.SubtitlesCategory => lang.ShellUi28CategorySubtitles,
            SettingsTopNavigation.MusicCategory => lang.ShellUi28CategoryMusic,
            SettingsTopNavigation.NetworkCategory => lang.ShellUi28CategoryNetwork,
            SettingsTopNavigation.ShortcutsActionsCategory => lang.ShellUi28CategoryShortcutsActions,
            SettingsTopNavigation.ComponentsCategory => lang.ShellUi28CategoryComponents,
            SettingsTopNavigation.AboutCategory => lang.ShellUi28CategoryAbout,
            _ => string.Empty,
        };
    }

    internal static (string Caption, string Description, string Glyph) NewPageMeta(string pageId)
    {
        var lang = AppContext.AppLang;
        return pageId switch
        {
            SettingsTopNavigation.GeneralApplicationPage => (lang.BrowseApp, lang.BrowseAppHint, "\uE8E5"),
            SettingsTopNavigation.AssociationsPage => (lang.BrowseAssociations, lang.BrowseAssociationsHint, "\uE8A5"),
            SettingsBrowsePages.DesktopSystemPage => (lang.BrowseSystem, lang.BrowseSystemHint, "\uE7F8"),
            SettingsBrowsePages.DesktopConfigPage => (lang.BrowseConfig, lang.BrowseConfigHint, "\uE713"),
            SettingsBrowsePages.ToolsDiagnosticsPage => (lang.BrowseDiagnostics, lang.BrowseDiagnosticsHint, "\uE9D9"),
            SettingsBrowsePages.DesktopAppearancePage => (lang.BrowseTheme, lang.BrowseThemeHint, "\uE790"),
            SettingsTopNavigation.ControlBarPage => (lang.BrowseControls, lang.BrowseControlsHint, "\uE90F"),
            SettingsTopNavigation.HomeNavigationPage => (lang.BrowseHomeNavigation, lang.BrowseHomeNavigationHint, "\uE80F"),
            SettingsBrowsePages.DesktopWindowPage => (lang.BrowseWindow, lang.BrowseWindowHint, "\uE737"),
            SettingsBrowsePages.DesktopPipPage => (lang.BrowseFullscreen, lang.BrowseFullscreenHint, "\uE740"),
            SettingsBrowsePages.OsdBehaviorPage => (lang.BrowseOsd, lang.BrowseOsdHint, "\uE7F4"),
            SettingsBrowsePages.PlaybackControlsPage => (lang.BrowseBehavior, lang.BrowseBehaviorHint, "\uE768"),
            SettingsBrowsePages.PlaybackPlaylistPage => (lang.BrowseQueue, lang.BrowseQueueHint, "\uE8FD"),
            SettingsBrowsePages.PlaybackStoragePage => (lang.BrowseHistory, lang.BrowseHistoryHint, "\uE81C"),
            SettingsBrowsePages.DesktopMediaPage => (lang.BrowseChapters, lang.BrowseChaptersHint, "\uE8F1"),
            SettingsBrowsePages.VideoOutputPage => (lang.BrowseOutput, lang.BrowseOutputHint, "\uE7F4"),
            SettingsBrowsePages.VideoScreenshotPage => (lang.BrowseScreenshot, lang.BrowseScreenshotHint, "\uE722"),
            SettingsTopNavigation.ChannelsPage => (lang.BrowseChannels, lang.BrowseChannelsHint, "\uE995"),
            SettingsTopNavigation.AudioSyncPage => (lang.BrowseAudioSync, lang.BrowseAudioSyncHint, "\uE823"),
            SettingsBrowsePages.SubtitlesPositionPage => (lang.BrowsePosition, lang.BrowsePositionHint, "\uE8E3"),
            SettingsBrowsePages.SubtitlesFilterPage => (lang.BrowseTiming, lang.BrowseTimingHint, "\uE823"),
            SettingsBrowsePages.AudioOnlinePage => (lang.BrowseInfo, lang.BrowseInfoHint, "\uE8F1"),
            SettingsTopNavigation.RecognitionPage => (lang.BrowseRecognition, lang.BrowseRecognitionHint, "\uE721"),
            SettingsBrowsePages.AudioCoverPage => (lang.BrowseCover, lang.BrowseCoverHint, "\uEB9F"),
            SettingsBrowsePages.DesktopInputPage => (lang.BrowseKeyboard, lang.BrowseKeyboardHint, "\uE765"),
            SettingsTopNavigation.MousePage => (lang.BrowseMouse, lang.BrowseMouseHint, "\uE962"),
            SettingsTopNavigation.TouchPage => (lang.BrowseTouch, lang.BrowseTouchHint, "\uE815"),
            SettingsBrowsePages.ShortcutInputPage => (lang.BrowseBindings, lang.BrowseBindingsHint, "\uE765"),
            SettingsTopNavigation.AboutUpdatePage => (lang.BrowseUpdates, lang.BrowseUpdatesHint, "\uE895"),
            SettingsTopNavigation.MusicLibraryPage => (
                lang.SectionLibraryFolders,
                lang.SectionDescLibraryFolders,
                "\uE8B7"),
            _ => (string.Empty, string.Empty, "\uE8B7"),
        };
    }
}
