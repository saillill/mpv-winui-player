using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Settings.Layout;

internal enum SettingDestination
{
    SettingsPage,
    ConfigurationFile,
    Compatibility,
}

internal sealed record SettingDescriptor(string Key, string? CategoryOverride, string? MpvName)
{
    internal SettingDestination Destination => Key switch
    {
        // UI15 publishes every row of all nine card-based categories. Generated
        // mpv-backed rows are designed settings too (OSD options, demuxer,
        // shortcut config, audio volume and more); leaving the legacy filter in
        // force drops those rows at runtime even though the browse tables own them.
        _ when SettingsBrowsePages.IsDesignedSettingKey(Key) => SettingDestination.SettingsPage,
        "TestSignal" => SettingDestination.Compatibility,
        _ when Key.StartsWith("Mpv_", StringComparison.Ordinal) && CategoryOverride is null
            => SettingDestination.ConfigurationFile,
        _ => SettingDestination.SettingsPage,
    };

    internal bool IsGraphical => Destination == SettingDestination.SettingsPage;

    internal static readonly string[] BrowseCategoryOrder =
        ["desktop", "playback", "video", "audio", "subtitles", "osd", "network", "shortcuts", "tools"];

    // Keep persisted source category IDs intact; merge only the browse projection.
    internal static string BrowseCategoryKey(string key) => key is "program" or "window" or "input" ? "desktop" : key;

    internal static SettingDescriptor Describe(string key, string? mpvName) =>
        new(key, key.StartsWith("Shortcut:", StringComparison.Ordinal)
            ? "shortcuts"
            : CategoryOverrides.GetValueOrDefault(key), mpvName);

    private static readonly Dictionary<string, string> CategoryOverrides = new(StringComparer.Ordinal)
    {
        ["CurrentLanguage"] = "program",
        ["CheckForUpdates"] = "program",
        ["MusicLibraryFolders"] = "program",
        ["VideoLibraryFolders"] = "program",
        ["ResumePlayback"] = "playback",
        ["SavePositionOnQuit"] = "playback",
        ["KeepOpen"] = "playback",
        ["LoopPlaylist"] = "playback",
        ["LoopFile"] = "playback",
        ["Speed"] = "playback",
        ["AutoCreatePlaylist"] = "playback",
        ["EnableVideoPreview"] = "playback",
        ["AudioLanguage"] = "audio",
        ["AudioDevice"] = "audio",
        ["AudioChannels"] = "audio",
        ["VolumeMax"] = "audio",
        ["AudioDelay"] = "audio",
        ["AudioPitchCorrection"] = "audio",
        ["Replaygain"] = "audio",
        ["Hwdec"] = "video",
        ["Deinterlace"] = "video",
        ["AspectRatio"] = "video",
        ["PictureBrightness"] = "video",
        ["PictureContrast"] = "video",
        ["PictureSaturation"] = "video",
        ["Interpolation"] = "video",
        ["SubtitleLanguage"] = "subtitles",
        ["SubAuto"] = "subtitles",
        ["SubFont"] = "subtitles",
        ["SubFontSize"] = "subtitles",
        ["SubScaleByWindow"] = "subtitles",
        ["SubColor"] = "subtitles",
        ["SubPos"] = "subtitles",
        ["SubDelay"] = "subtitles",
        ["OsdLevel"] = "osd",
        ["OsdDuration"] = "osd",
        ["OsdFontSize"] = "osd",
        ["ThemeType"] = "window",
        ["BackdropType"] = "window",
        ["UiFont"] = "window",
        ["AccentColorMode"] = "window",
        ["AccentColor"] = "window",
        ["ControlBarLayout"] = "window",
        ["PlayerStyle"] = "window",
        ["AlwaysOnTop"] = "window",
        ["TitleBar"] = "window",
        ["WindowRememberSize"] = "window",
        ["WindowStartMaximized"] = "window",
        ["FileAssociationCheckList"] = "program",
        ["ActionUnassociateFiles"] = "program",
        ["ComponentCenter"] = "tools",
        ["ActionOpenMpvConf"] = "tools",
        ["ActionImportConfig"] = "tools",
        ["ActionExportConfig"] = "tools",
        ["EnableDebugLog"] = "tools",
        ["InputIpcServer"] = "tools",
        ["TestMpvCommandLog"] = "tools",
        ["InputIme"] = "window",
        ["TestOsdMessage"] = "osd",
        ["StartFullscreen"] = "window",
        ["SubFilePaths"] = "subtitles",
        ["SubOutlineColor"] = "subtitles",
        ["SubOutlineSize"] = "subtitles",
        ["GlslShaders"] = "video",
        ["GlslShadersAppend"] = "video",
        ["PictureGamma"] = "video",
        ["Mpv_video_crop"] = "video",
        ["Mpv_sub_border_style"] = "subtitles",
        ["Mpv_sub_speed"] = "subtitles",
        ["Mpv_cookies"] = "network",
        ["Mpv_curl_enabled"] = "network",
        ["Mpv_curl_http_version"] = "network",
        ["Mpv_hls_bitrate"] = "network",
        ["Mpv_rtsp_transport"] = "network",
        ["Mpv_stream_buffer_size"] = "network",
        ["Mpv_tls_ca_file"] = "network",
        ["Mpv_tls_cert_file"] = "network",
        ["Mpv_tls_key_file"] = "network",
        ["Mpv_demuxer_seekable_cache"] = "network",
    };
}
