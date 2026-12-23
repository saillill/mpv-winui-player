using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// Names, glyphs and one-line descriptions for the playback/audio/subtitle
/// semantic pages. Every value already exists in the nine language files; UI15
/// adds no copy and therefore keeps every existing translation untouched.
/// </summary>
internal static class SettingsSemanticText
{
    internal static string Caption(string group)
    {
        var lang = AppContext.AppLang;
        return group switch
        {
            SettingsBrowsePages.PlaybackControlsPage => lang.SettingsPlaybackControlsSection,
            SettingsBrowsePages.PlaybackSeekingPage => lang.SectionPlaybackSeeking,
            SettingsBrowsePages.PlaybackPreviewPage => lang.SectionPlaybackSeekPreview,
            SettingsBrowsePages.PlaybackPlaylistPage => lang.SectionDemuxerPlaylist,
            SettingsBrowsePages.PlaybackStoragePage => lang.SectionWatchLaterStorage,
            SettingsBrowsePages.PlaybackReversePage => lang.SectionReversePlayback,
            SettingsBrowsePages.PlaybackTracksPage => lang.SectionGenTracks,
            SettingsBrowsePages.AudioVolumePage => lang.SettingsGroupAudioVolume,
            SettingsBrowsePages.AudioOutputPage => lang.SettingsGroupAudioOutput,
            SettingsBrowsePages.AudioExternalPage => lang.SectionAudioExternal,
            SettingsBrowsePages.AudioQualityPage => lang.PanelQuality,
            SettingsBrowsePages.AudioCoverPage => lang.SectionAudioCoverArt,
            SettingsBrowsePages.AudioOnlinePage => lang.MusicOnlineSourceOrder,
            SettingsBrowsePages.SubtitlesBehaviorPage => lang.SectionSubtitleBehavior,
            SettingsBrowsePages.SubtitlesStylePage => lang.SectionSubtitleStyle,
            SettingsBrowsePages.SubtitlesPositionPage => lang.SectionSubtitlePosition,
            SettingsBrowsePages.SubtitlesImagePage => lang.SettingsGroupSubtitleImage,
            SettingsBrowsePages.SubtitlesAssPage => lang.SectionSubtitleAss,
            SettingsBrowsePages.SubtitlesFilterPage => lang.SectionSubtitleFilter,
            _ => string.Empty,
        };
    }

    internal static string Description(string group) =>
        Anchor(group) is { } section
            ? section.Description(AppContext.AppLang)
            : string.Empty;

    internal static string Glyph(string group) =>
        Anchor(group)?.Icon ?? SettingsSections.FallbackIcon;

    private static SettingsSections.Section? Anchor(string group) => SettingsSections.ForId(group switch
    {
        SettingsBrowsePages.PlaybackControlsPage => "SectionPlayback",
        SettingsBrowsePages.PlaybackSeekingPage => "SectionPlaybackSeeking",
        SettingsBrowsePages.PlaybackPreviewPage => "SectionPlaybackSeekPreview",
        SettingsBrowsePages.PlaybackPlaylistPage => "SectionDemuxerPlaylist",
        SettingsBrowsePages.PlaybackStoragePage => "SectionWatchLaterStorage",
        SettingsBrowsePages.PlaybackReversePage => "SectionReversePlayback",
        SettingsBrowsePages.PlaybackTracksPage => "SectionGenTracks",
        SettingsBrowsePages.AudioVolumePage => "SectionAudioVolume",
        SettingsBrowsePages.AudioOutputPage => "SectionAudioOutput",
        SettingsBrowsePages.AudioExternalPage => "SectionAudioExternal",
        SettingsBrowsePages.AudioQualityPage => "SectionGenAudio",
        SettingsBrowsePages.AudioCoverPage => "SectionAudioCoverArt",
        SettingsBrowsePages.AudioOnlinePage => "SectionMusicOnline",
        SettingsBrowsePages.SubtitlesBehaviorPage => "SectionSubtitleBehavior",
        SettingsBrowsePages.SubtitlesStylePage => "SectionSubtitleStyle",
        SettingsBrowsePages.SubtitlesPositionPage => "SectionSubtitlePosition",
        SettingsBrowsePages.SubtitlesImagePage => "SectionGenSubtitles",
        SettingsBrowsePages.SubtitlesAssPage => "SectionSubtitleAss",
        SettingsBrowsePages.SubtitlesFilterPage => "SectionSubtitleFilter",
        _ => string.Empty,
    });
}
