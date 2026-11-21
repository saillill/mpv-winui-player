using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Settings.Layout;

internal enum SettingDestination
{
    CommonCard,
    AdvancedCard,
    CurrentPlayback,
    ConfigurationFile,
    Compatibility,
}

internal sealed record SettingDescriptor(string Key, string? BasicCategory, string? MpvName)
{
    internal bool IsBasic => Destination == SettingDestination.CommonCard;

    internal SettingDestination Destination => BasicCategory is not null
        ? SettingDestination.CommonCard
        : Key.StartsWith("Mpv_", StringComparison.Ordinal)
            ? SettingDestination.ConfigurationFile
            : Key == "TestSignal"
                ? SettingDestination.Compatibility
                : SettingDestination.AdvancedCard;

    internal bool IsGraphical => Destination is SettingDestination.CommonCard or SettingDestination.AdvancedCard;

    internal static readonly string[] BasicCategories =
        ["program", "playback", "video", "audio", "subtitles", "window", "shortcuts", "tools"];

    internal static SettingDescriptor Describe(string key, string? mpvName) =>
        new(key, key.StartsWith("Shortcut:", StringComparison.Ordinal)
            ? "shortcuts"
            : BasicKeys.GetValueOrDefault(key), mpvName);

    private static readonly Dictionary<string, string> BasicKeys = new(StringComparer.Ordinal)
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
        ["OsdLevel"] = "window",
        ["OsdDuration"] = "window",
        ["OsdFontSize"] = "window",
        ["ThemeType"] = "window",
        ["BackdropType"] = "window",
        ["UiFont"] = "window",
        ["ControlBarLayout"] = "window",
        ["PlayerStyle"] = "window",
        ["AlwaysOnTop"] = "window",
        ["TitleBar"] = "window",
        ["WindowRememberSize"] = "window",
        ["WindowStartMaximized"] = "window",
        ["FileAssociationCheckList"] = "program",
        ["ActionUnassociateFiles"] = "program",
        ["ActionOpenMpvConf"] = "tools",
        ["ActionImportConfig"] = "tools",
        ["ActionExportConfig"] = "tools",
        ["EnableDebugLog"] = "tools",
        ["StartFullscreen"] = "window",
        ["SubFilePaths"] = "subtitles",
        ["SubOutlineColor"] = "subtitles",
        ["SubOutlineSize"] = "subtitles",
        ["GlslShaders"] = "video",
        ["GlslShadersAppend"] = "video",
        ["PictureGamma"] = "video",
    };
}
