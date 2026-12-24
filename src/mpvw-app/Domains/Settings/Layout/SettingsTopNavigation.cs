using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Layout;

/// <summary>One card-bearing detail page of the UI28 top-level settings map.</summary>
internal sealed record SettingsTopNavigationPage(string Id, string CategoryKey, bool DetailOnly = false);

/// <summary>
/// UI28's presentation-only top-level map. Nothing in the settings model, the
/// option keys, the layout JSON, or the stable detail page ids changes here:
/// the eleven sidebar classes and their card lists are projections over the
/// existing pages. Legacy categories and page addresses stay resolvable so a
/// remembered address or an older layout keeps working.
/// </summary>
internal static class SettingsTopNavigation
{
    internal const string GeneralCategory = "general";
    internal const string AppearanceCategory = "appearance";
    internal const string PlaybackCategory = "playback";
    internal const string VideoCategory = "video";
    internal const string AudioCategory = "audio";
    internal const string SubtitlesCategory = "subtitles";
    internal const string MusicCategory = "music";
    internal const string NetworkCategory = "network";
    internal const string ShortcutsActionsCategory = "shortcuts-actions";
    internal const string ComponentsCategory = "components";
    internal const string AboutCategory = "about";

    internal static readonly string[] CategoryOrder =
    [
        GeneralCategory, AppearanceCategory, PlaybackCategory, VideoCategory,
        AudioCategory, SubtitlesCategory, MusicCategory, NetworkCategory,
        ShortcutsActionsCategory, ComponentsCategory, AboutCategory,
    ];

    internal const string GeneralApplicationPage = "general-application";
    internal const string AboutUpdatePage = "about-update";
    internal const string MusicLibraryPage = "music-library";
    internal const string ComponentsPage = "SectionComponents";

    internal const string AssociationsPage = "file-associations";
    internal const string ControlBarPage = "control-bar";
    internal const string HomeNavigationPage = "home-navigation";
    internal const string ChannelsPage = "audio-channels";
    internal const string AudioSyncPage = "audio-sync";
    internal const string RecognitionPage = "music-recognition";
    internal const string MousePage = "mouse-input";
    internal const string TouchPage = "touch-input";

    internal static readonly SettingsTopNavigationPage[] Pages =
    [
        new(GeneralApplicationPage, GeneralCategory),
        new(MusicLibraryPage, GeneralCategory),
        new(AssociationsPage, GeneralCategory),
        new(SettingsBrowsePages.DesktopSystemPage, GeneralCategory),
        new(SettingsBrowsePages.DesktopConfigPage, GeneralCategory),
        new(SettingsBrowsePages.ToolsDiagnosticsPage, GeneralCategory),

        new(SettingsBrowsePages.DesktopAppearancePage, AppearanceCategory),
        new(ControlBarPage, AppearanceCategory),
        new(HomeNavigationPage, AppearanceCategory),
        new(SettingsBrowsePages.DesktopWindowPage, AppearanceCategory),
        new(SettingsBrowsePages.DesktopPipPage, AppearanceCategory),
        new(SettingsBrowsePages.OsdBehaviorPage, AppearanceCategory),

        new(SettingsBrowsePages.PlaybackControlsPage, PlaybackCategory),
        new(SettingsBrowsePages.PlaybackSeekingPage, PlaybackCategory),
        new(SettingsBrowsePages.PlaybackPlaylistPage, PlaybackCategory),
        new(SettingsBrowsePages.PlaybackStoragePage, PlaybackCategory),
        new(SettingsBrowsePages.PlaybackPreviewPage, PlaybackCategory),
        new(SettingsBrowsePages.PlaybackTracksPage, PlaybackCategory),
        new(SettingsBrowsePages.DesktopMediaPage, PlaybackCategory),

        new(SettingsBrowsePages.VideoDecodePage, VideoCategory),
        new(SettingsBrowsePages.VideoOutputPage, VideoCategory),
        new(SettingsBrowsePages.VideoImagePage, VideoCategory),
        new(SettingsBrowsePages.VideoScalePage, VideoCategory),
        new(SettingsBrowsePages.VideoHdrPage, VideoCategory),
        new(SettingsBrowsePages.VideoFiltersShadersGroup, VideoCategory),
        new(SettingsBrowsePages.VideoNvidiaGroup, VideoCategory),
        new(SettingsBrowsePages.VideoInterpolationGroup, VideoCategory),
        new(SettingsBrowsePages.VideoSyncPage, VideoCategory),
        new(SettingsBrowsePages.VideoScreenshotPage, VideoCategory),
        new(SettingsBrowsePages.DesktopEncodingPage, VideoCategory),
        new(SettingsBrowsePages.VideoShaderSettingsGroup, VideoCategory, DetailOnly: true),
        new(SettingsBrowsePages.VideoDlss5Group, VideoCategory, DetailOnly: true),

        new(SettingsBrowsePages.AudioOutputPage, AudioCategory),
        new(SettingsBrowsePages.AudioVolumePage, AudioCategory),
        new(ChannelsPage, AudioCategory),
        new(SettingsBrowsePages.AudioQualityPage, AudioCategory),
        new(SettingsBrowsePages.AudioExternalPage, AudioCategory),
        new(AudioSyncPage, AudioCategory),

        new(SettingsBrowsePages.SubtitlesBehaviorPage, SubtitlesCategory),
        new(SettingsBrowsePages.SubtitlesStylePage, SubtitlesCategory),
        new(SettingsBrowsePages.SubtitlesPositionPage, SubtitlesCategory),
        new(SettingsBrowsePages.SubtitlesFilterPage, SubtitlesCategory),
        new(SettingsBrowsePages.SubtitlesImagePage, SubtitlesCategory),
        new(SettingsBrowsePages.SubtitlesAssPage, SubtitlesCategory),

        new(SettingsBrowsePages.AudioOnlinePage, MusicCategory),
        new(RecognitionPage, MusicCategory),
        new(SettingsBrowsePages.AudioCoverPage, MusicCategory),

        new("connection", NetworkCategory),
        new("cache", NetworkCategory),
        new("http", NetworkCategory),
        new("stream", NetworkCategory),
        new("demuxer", NetworkCategory),

        new(SettingsBrowsePages.DesktopInputPage, ShortcutsActionsCategory),
        new(MousePage, ShortcutsActionsCategory),
        new(TouchPage, ShortcutsActionsCategory),
        new(SettingsBrowsePages.ShortcutInputPage, ShortcutsActionsCategory),

        new(ComponentsPage, ComponentsCategory),

        new(AboutUpdatePage, AboutCategory),
    ];

    // Curated by destination, independent of translated labels and option order.
    internal static string[] RelatedPagesFor(string? pageId) => AliasLegacyPage(pageId) switch
    {
        GeneralApplicationPage => [SettingsBrowsePages.DesktopConfigPage, AboutUpdatePage],
        MusicLibraryPage => [SettingsBrowsePages.AudioCoverPage, SettingsBrowsePages.PlaybackPlaylistPage],
        AssociationsPage => [MusicLibraryPage, SettingsBrowsePages.DesktopSystemPage],
        SettingsBrowsePages.DesktopSystemPage => [SettingsBrowsePages.DesktopWindowPage, SettingsBrowsePages.DesktopInputPage],
        SettingsBrowsePages.DesktopConfigPage => [SettingsBrowsePages.ToolsDiagnosticsPage, SettingsBrowsePages.ShortcutInputPage],
        SettingsBrowsePages.ToolsDiagnosticsPage => [SettingsBrowsePages.DesktopConfigPage, ComponentsPage],
        SettingsBrowsePages.DesktopAppearancePage => [HomeNavigationPage, ControlBarPage, SettingsBrowsePages.DesktopWindowPage],
        ControlBarPage => [SettingsBrowsePages.DesktopAppearancePage, HomeNavigationPage, SettingsBrowsePages.ShortcutInputPage],
        HomeNavigationPage => [SettingsBrowsePages.DesktopAppearancePage, ControlBarPage],
        SettingsBrowsePages.DesktopWindowPage => [SettingsBrowsePages.DesktopPipPage, SettingsBrowsePages.DesktopSystemPage],
        SettingsBrowsePages.DesktopPipPage => [SettingsBrowsePages.DesktopWindowPage, ControlBarPage],
        SettingsBrowsePages.OsdBehaviorPage => [SettingsBrowsePages.SubtitlesStylePage, ControlBarPage],
        SettingsBrowsePages.PlaybackControlsPage => [SettingsBrowsePages.PlaybackPlaylistPage, SettingsBrowsePages.PlaybackStoragePage],
        SettingsBrowsePages.PlaybackSeekingPage => [SettingsBrowsePages.PlaybackPreviewPage, "cache"],
        SettingsBrowsePages.PlaybackPlaylistPage => [SettingsBrowsePages.PlaybackControlsPage, MusicLibraryPage],
        SettingsBrowsePages.PlaybackStoragePage => [SettingsBrowsePages.PlaybackControlsPage, SettingsBrowsePages.DesktopConfigPage],
        SettingsBrowsePages.PlaybackPreviewPage => [SettingsBrowsePages.PlaybackSeekingPage, ControlBarPage],
        SettingsBrowsePages.PlaybackTracksPage => [SettingsBrowsePages.AudioExternalPage, SettingsBrowsePages.SubtitlesBehaviorPage],
        SettingsBrowsePages.DesktopMediaPage => [SettingsBrowsePages.PlaybackTracksPage, SettingsBrowsePages.PlaybackPlaylistPage],
        SettingsBrowsePages.VideoDecodePage => [SettingsBrowsePages.VideoOutputPage, SettingsBrowsePages.VideoFiltersShadersGroup],
        SettingsBrowsePages.VideoOutputPage => [SettingsBrowsePages.VideoDecodePage, SettingsBrowsePages.VideoHdrPage],
        SettingsBrowsePages.VideoImagePage => [SettingsBrowsePages.VideoScalePage, SettingsBrowsePages.VideoHdrPage],
        SettingsBrowsePages.VideoScalePage => [SettingsBrowsePages.VideoImagePage, SettingsBrowsePages.VideoFiltersShadersGroup],
        SettingsBrowsePages.VideoHdrPage => [SettingsBrowsePages.VideoOutputPage, SettingsBrowsePages.VideoNvidiaGroup],
        SettingsBrowsePages.VideoFiltersShadersGroup => [SettingsBrowsePages.VideoOutputPage, ComponentsPage],
        SettingsBrowsePages.VideoNvidiaGroup => [SettingsBrowsePages.VideoOutputPage, SettingsBrowsePages.VideoHdrPage, ComponentsPage],
        SettingsBrowsePages.VideoInterpolationGroup => [SettingsBrowsePages.VideoSyncPage, ComponentsPage],
        SettingsBrowsePages.VideoSyncPage => [AudioSyncPage, SettingsBrowsePages.VideoInterpolationGroup],
        SettingsBrowsePages.VideoScreenshotPage => [SettingsBrowsePages.VideoOutputPage, SettingsBrowsePages.ShortcutInputPage],
        SettingsBrowsePages.DesktopEncodingPage => [SettingsBrowsePages.VideoOutputPage, SettingsBrowsePages.AudioOutputPage],
        SettingsBrowsePages.VideoShaderSettingsGroup => [SettingsBrowsePages.VideoFiltersShadersGroup, SettingsBrowsePages.VideoOutputPage],
        SettingsBrowsePages.VideoDlss5Group => [SettingsBrowsePages.VideoNvidiaGroup, ComponentsPage],
        SettingsBrowsePages.AudioOutputPage => [ChannelsPage, SettingsBrowsePages.AudioQualityPage],
        SettingsBrowsePages.AudioVolumePage => [SettingsBrowsePages.AudioQualityPage, SettingsBrowsePages.AudioOutputPage],
        ChannelsPage => [SettingsBrowsePages.AudioOutputPage, SettingsBrowsePages.AudioQualityPage],
        SettingsBrowsePages.AudioQualityPage => [SettingsBrowsePages.AudioOutputPage, SettingsBrowsePages.AudioVolumePage],
        SettingsBrowsePages.AudioExternalPage => [SettingsBrowsePages.PlaybackTracksPage, AudioSyncPage],
        AudioSyncPage => [SettingsBrowsePages.VideoSyncPage, SettingsBrowsePages.SubtitlesFilterPage],
        SettingsBrowsePages.SubtitlesBehaviorPage => [SettingsBrowsePages.PlaybackTracksPage, SettingsBrowsePages.SubtitlesStylePage],
        SettingsBrowsePages.SubtitlesStylePage => [SettingsBrowsePages.SubtitlesPositionPage, SettingsBrowsePages.SubtitlesAssPage],
        SettingsBrowsePages.SubtitlesPositionPage => [SettingsBrowsePages.SubtitlesStylePage, SettingsBrowsePages.SubtitlesBehaviorPage],
        SettingsBrowsePages.SubtitlesFilterPage => [SettingsBrowsePages.SubtitlesPositionPage, AudioSyncPage],
        SettingsBrowsePages.SubtitlesImagePage => [SettingsBrowsePages.SubtitlesPositionPage, SettingsBrowsePages.VideoHdrPage],
        SettingsBrowsePages.SubtitlesAssPage => [SettingsBrowsePages.SubtitlesStylePage, SettingsBrowsePages.SubtitlesPositionPage],
        SettingsBrowsePages.AudioOnlinePage => [RecognitionPage, SettingsBrowsePages.AudioCoverPage],
        RecognitionPage => [SettingsBrowsePages.AudioOnlinePage, ComponentsPage],
        SettingsBrowsePages.AudioCoverPage => [MusicLibraryPage, SettingsBrowsePages.AudioOnlinePage],
        "connection" => ["http", "cache"],
        "cache" => ["connection", "demuxer"],
        "http" => ["connection", "stream"],
        "stream" => ["http", "cache"],
        "demuxer" => ["cache", "stream"],
        SettingsBrowsePages.DesktopInputPage => [SettingsBrowsePages.ShortcutInputPage, MousePage],
        MousePage => [TouchPage, SettingsBrowsePages.ShortcutInputPage],
        TouchPage => [MousePage, SettingsBrowsePages.DesktopInputPage],
        SettingsBrowsePages.ShortcutInputPage => [SettingsBrowsePages.DesktopInputPage, MousePage],
        ComponentsPage => [SettingsBrowsePages.VideoNvidiaGroup, SettingsBrowsePages.VideoFiltersShadersGroup],
        AboutUpdatePage => [SettingsBrowsePages.ToolsDiagnosticsPage, ComponentsPage],
        _ => [],
    };

    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.Ordinal)
    {
        [GeneralCategory] = "\uE713",
        [AppearanceCategory] = "\uE7F8",
        [PlaybackCategory] = "\uE768",
        [VideoCategory] = "\uE714",
        [AudioCategory] = "\uE767",
        [SubtitlesCategory] = "\uED1F",
        [MusicCategory] = "\uE8D6",
        [NetworkCategory] = "\uE774",
        [ShortcutsActionsCategory] = "\uE765",
        [ComponentsCategory] = "\uE943",
        [AboutCategory] = "\uE946",
    };

    internal static bool IsTopCategory(string? key) =>
        !string.IsNullOrEmpty(key) && Array.IndexOf(CategoryOrder, key) >= 0;

    internal static string GlyphFor(string key) => Glyphs.GetValueOrDefault(key, "\uE8B7");

    /// <summary>The top-level class that succeeds a legacy category key.</summary>
    internal static string? PrimaryCategoryForLegacy(string? legacy) => legacy switch
    {
        "program" or "desktop" => GeneralCategory,
        "window" => AppearanceCategory,
        "input" or "osd" or "shortcuts" => ShortcutsActionsCategory,
        "screenshot" => VideoCategory,
        "tools" => AboutCategory,
        "playback" => PlaybackCategory,
        "video" => VideoCategory,
        "audio" => AudioCategory,
        "subtitles" => SubtitlesCategory,
        "network" => NetworkCategory,
        _ => null,
    };

    /// <summary>
    /// Old category-rename entries to consult when a UI28 class has no direct
    /// rename of its own. The shared-key classes already read their own name;
    /// the split classes inherit the rename of their primary old class. Showing
    /// it is read-only compatibility; the old entry is never modified on load.
    /// </summary>
    internal static IReadOnlyList<string> LegacyAliasesFor(string? key) => key switch
    {
        GeneralCategory => new[] { "desktop", "program" },
        AppearanceCategory => new[] { "window" },
        ShortcutsActionsCategory => new[] { "shortcuts", "osd", "input" },
        AboutCategory => new[] { "tools" },
        _ => Array.Empty<string>(),
    };

    /// <summary>Maps an old stored category key to its UI28 home; new/custom keys pass through.</summary>
    internal static string? NormalizeStoredCategoryKey(string? key) =>
        string.IsNullOrEmpty(key) ? null : PrimaryCategoryForLegacy(key) ?? key;

    internal static string? AliasLegacyPage(string? pageId) =>
        pageId switch
        {
            SettingsBrowsePages.DesktopApplicationPage => GeneralApplicationPage,
            SettingsBrowsePages.DesktopPlaybackPage => SettingsBrowsePages.PlaybackControlsPage,
            SettingsBrowsePages.PlaybackReversePage => SettingsBrowsePages.PlaybackControlsPage,
            SettingsBrowsePages.DesktopColourGpuPage => SettingsBrowsePages.VideoOutputPage,
            SettingsBrowsePages.ToolsConfigPage => SettingsBrowsePages.DesktopConfigPage,
            SettingsBrowsePages.OsdAppearancePage => SettingsBrowsePages.OsdBehaviorPage,
            SettingsBrowsePages.OsdPositionPage => SettingsBrowsePages.OsdBehaviorPage,
            SettingsBrowsePages.OsdTextPage => SettingsBrowsePages.OsdBehaviorPage,
            SettingsBrowsePages.OsdMetadataPage => SettingsBrowsePages.OsdBehaviorPage,
            SettingsBrowsePages.OsdOptionsPage => SettingsBrowsePages.OsdBehaviorPage,
            SettingsBrowsePages.ShortcutPlaybackPage => SettingsBrowsePages.ShortcutInputPage,
            SettingsBrowsePages.ShortcutMediaPage => SettingsBrowsePages.ShortcutInputPage,
            SettingsBrowsePages.ShortcutToolsPage => SettingsBrowsePages.ShortcutInputPage,
            _ => pageId,
        };

    internal static string? CategoryForLegacy(string? legacy)
    {
        if (string.IsNullOrEmpty(legacy))
        {
            return null;
        }

        // A custom section replaces SectionId, so OSD can no longer infer a leaf.
        // Stored sidebar renames/order use the historical aliases independently.
        return legacy switch
        {
            "osd" => AppearanceCategory,
            "tools" => GeneralCategory,
            _ => IsTopCategory(legacy) ? legacy : PrimaryCategoryForLegacy(legacy) ?? legacy,
        };
    }

    /// <summary>The UI28 root class for a detail page, or null for an unknown page.</summary>
    internal static string? CategoryForPage(string? pageId)
    {
        pageId = AliasLegacyPage(pageId);
        foreach (var page in Pages)
        {
            if (string.Equals(page.Id, pageId, StringComparison.Ordinal))
            {
                return page.CategoryKey;
            }
        }

        return null;
    }

    internal static SettingsTopNavigationPage? PageFor(string? pageId)
    {
        pageId = AliasLegacyPage(pageId);
        foreach (var page in Pages)
        {
            if (string.Equals(page.Id, pageId, StringComparison.Ordinal))
            {
                return page;
            }
        }

        return null;
    }

    internal static int PageOrder(string? category, string? pageId)
    {
        for (var index = 0; index < Pages.Length; index++)
        {
            var page = Pages[index];
            if (string.Equals(page.CategoryKey, category, StringComparison.Ordinal)
                && string.Equals(AliasLegacyPage(page.Id), AliasLegacyPage(pageId), StringComparison.Ordinal))
            {
                return index;
            }
        }

        return int.MaxValue;
    }

    /// <summary>The stable detail page for a built-in row in its legacy source class.</summary>
    internal static string? PageForLegacy(string? legacyCategory, string key, string? sectionId)
    {
        var source = SourcePageFor(legacyCategory, key, sectionId);
        if (source is null) return null;
        return key switch
        {
            "ActionUnassociateFiles" or "FileAssociationCheckList" => AssociationsPage,
            "Mpv_show_in_taskbar" => SettingsBrowsePages.DesktopSystemPage,
            "InputIpcServer" or "Mpv_msg_level" or "TestSignal" => SettingsBrowsePages.ToolsDiagnosticsPage,
            "CursorAutohideFsOnly" or "Mpv_fs_screen" or "Mpv_fs_screen_name" => SettingsBrowsePages.DesktopPipPage,
            "StartFullscreen" => SettingsBrowsePages.DesktopPipPage,
            "ControlBarLayout" or "PlayerStyle" => ControlBarPage,
            "Mpv_ignore_path_in_watch_later_config" or "Mpv_resume_playback_check_mtime" or "Mpv_save_watch_history" => SettingsBrowsePages.PlaybackStoragePage,
            "Mpv_watch_history_path" or "Mpv_write_filename_in_watch_later_config" or "ResumePlayback" => SettingsBrowsePages.PlaybackStoragePage,
            "SavePositionOnQuit" => SettingsBrowsePages.PlaybackStoragePage,
            "LoopPlaylist" or "Mpv_playlist_exts" or "Mpv_playlist_inherit_options" => SettingsBrowsePages.PlaybackPlaylistPage,
            "Mpv_playlist_start" or "Mpv_shuffle" => SettingsBrowsePages.PlaybackPlaylistPage,
            "Mpv_error_diffusion" or "Mpv_scaler_resizes_only" or "Mpv_temporal_dither" => SettingsBrowsePages.VideoScalePage,
            "Mpv_temporal_dither_period" => SettingsBrowsePages.VideoScalePage,
            "Mpv_allow_delayed_peak_detect" or "Mpv_sdr_adjust_gamma" or "Mpv_treat_srgb_as_power22" => SettingsBrowsePages.VideoHdrPage,
            "Mpv_use_embedded_icc_profile" => SettingsBrowsePages.VideoHdrPage,
            "Mpv_d3d11va_zero_copy" => SettingsBrowsePages.VideoDecodePage,
            "Mpv_vo_image_avif_encoder" or "Mpv_vo_image_avif_opts" or "Mpv_vo_image_avif_pixfmt" => SettingsBrowsePages.VideoOutputPage,
            "Mpv_vo_image_format" or "Mpv_vo_image_high_bit_depth" or "Mpv_vo_image_jpeg_quality" => SettingsBrowsePages.VideoOutputPage,
            "Mpv_vo_image_jpeg_source_chroma" or "Mpv_vo_image_jxl_distance" or "Mpv_vo_image_jxl_effort" => SettingsBrowsePages.VideoOutputPage,
            "Mpv_vo_image_outdir" or "Mpv_vo_image_png_compression" or "Mpv_vo_image_png_filter" => SettingsBrowsePages.VideoOutputPage,
            "Mpv_vo_image_tag_colorspace" or "Mpv_vo_image_webp_compression" or "Mpv_vo_image_webp_lossless" => SettingsBrowsePages.VideoOutputPage,
            "Mpv_vo_image_webp_quality" => SettingsBrowsePages.VideoOutputPage,
            "AdLavcDownmix" or "AudioChannels" or "AudioNormalizeDownmix" => ChannelsPage,
            "AudioDelay" or "Mpv_autosync" or "Mpv_initial_audio_sync" => AudioSyncPage,
            "SecondarySubDelay" or "SubDelay" or "SubFixTiming" => SettingsBrowsePages.SubtitlesFilterPage,
            "SubFixTimingThreshold" => SettingsBrowsePages.SubtitlesFilterPage,
            "Mpv_cover_art_auto" or "Mpv_cover_art_files" or "Mpv_cover_art_whitelist" => SettingsBrowsePages.AudioCoverPage,
            "ActionMusicRecognitionAppKey" or "ActionMusicRecognitionUserKey" or "MusicFingerprintTool" => RecognitionPage,
            "Mpv_input_tablet_emulate_mouse" or "Mpv_input_touch_emulate_mouse" or "Mpv_native_touch" => TouchPage,
            "Mpv_input_builtin_drag_and_drop" or "Mpv_input_builtin_dragging" or "Mpv_input_cursor" => MousePage,
            "Mpv_input_cursor_passthrough" or "Mpv_input_doubleclick_time" or "Mpv_input_dragging_deadzone" => MousePage,
            "Mpv_input_preprocess_wheel" => MousePage,
            "ActionDlss5PickRuntime" or "ActionDlss5Reprobe" => ComponentsPage,
            _ => AliasLegacyPage(source),
        };
    }

    // The original page selects the existing editor groups and localized search aliases.
    internal static string? SourcePageFor(string? legacyCategory, string key, string? sectionId)
    {
        switch (legacyCategory)
        {
            case "video":
                return SettingsBrowsePages.GroupOverride("video", key, sectionId);
            case "playback":
            case "audio":
            case "subtitles":
                return SettingsBrowsePages.SemanticGroupFor(legacyCategory, key);
            case "network":
                return SettingsBrowsePages.GroupOverride("network", key, sectionId);
            case "osd":
                return SettingsBrowsePages.OsdPageForSection(sectionId);
            case "shortcuts":
                return key.StartsWith("Shortcut:", StringComparison.Ordinal)
                    ? null
                    : SettingsBrowsePages.ShortcutInputPage;
            case "desktop":
            {
                var page = SettingsBrowsePages.GroupOverride("desktop", key, sectionId);
                if (page != SettingsBrowsePages.DesktopApplicationPage)
                {
                    return page;
                }

                return key switch
                {
                    "CheckForUpdates" => AboutUpdatePage,
                    "VideoLibraryFolders" or "MusicLibraryFolders" => MusicLibraryPage,
                    _ => GeneralApplicationPage,
                };
            }
            case "tools":
                return SettingsBrowsePages.GroupOverride("tools", key, sectionId);
            default:
                return null;
        }
    }

    /// <summary>
    /// Legacy route aliases. A caller or old history entry names a pre-UI28
    /// category and/or page; this keeps it landing on the same real detail, now
    /// under its UI28 top-level class.
    /// </summary>
    internal static (string Category, string? Section) ResolveRoute(string category, string? section)
    {
        if (IsTopCategory(category))
        {
            if (section is null)
            {
                return (category, null);
            }

            var alias = AliasLegacyPage(section);
            return (CategoryForPage(alias) ?? category, alias);
        }

        var mapped = category switch
        {
            "program" or "window" or "input" or "desktop" or "osd" or "shortcuts" or "tools" or "screenshot" => category,
            _ => null,
        };
        if (mapped is null)
        {
            return (category, section);
        }

        if (section is null)
        {
            return (CategoryForLegacy(mapped) ?? category, null);
        }

        var targetPage = mapped == "tools" && (section is "ComponentCenter" or ComponentsPage)
            ? ComponentsPage
            : AliasLegacyPage(section);
        var targetCategory = CategoryForPage(targetPage)
            ?? PrimaryCategoryForLegacy(mapped)
            ?? category;
        return (targetCategory, targetPage);
    }

    /// <summary>
    /// Projects old or new sidebar customization onto UI28's eleven built-ins
    /// plus the user's own categories. STORAGE IS NEVER REWRITTEN HERE. A
    /// legacy order key ranks its successor class; unranked (new) classes keep
    /// their canonical relative order after the ranked entries. A hidden legacy
    /// key hides its successor class; a hidden new/custom key hides directly.
    /// </summary>
    internal static List<string> ProjectVisibleCategories(
        IReadOnlyList<string> builtInOrder,
        IReadOnlyList<string> customIds,
        IReadOnlyList<string> storedOrder,
        IReadOnlyCollection<string> hiddenKeys)
    {
        var all = builtInOrder.Concat(customIds).Distinct(StringComparer.Ordinal).ToList();
        var hidden = hiddenKeys
            .Select(NormalizeStoredCategoryKey)
            .Where(key => !string.IsNullOrEmpty(key))
            .ToHashSet(StringComparer.Ordinal);
        var visible = all.Where(key => !hidden.Contains(key)).ToList();
        if (storedOrder.Count == 0)
        {
            return visible;
        }

        var custom = customIds.ToHashSet(StringComparer.Ordinal);
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < storedOrder.Count; index++)
        {
            var token = storedOrder[index];
            string? key;
            if (builtInOrder.Contains(token, StringComparer.Ordinal) || custom.Contains(token))
            {
                key = token;
            }
            else
            {
                key = PrimaryCategoryForLegacy(token);
            }

            if (key is not null && !rank.ContainsKey(key))
            {
                rank[key] = index;
            }
        }

        return visible
            .Select((key, index) => (key, index, rank: rank.TryGetValue(key, out var r) ? r : int.MaxValue))
            .OrderBy(item => item.rank)
            .ThenBy(item => item.index)
            .Select(item => item.key)
            .ToList();
    }

    /// <summary>
    /// Remembers a valid category or falls back to General first. Used by the
    /// navigation pane after a rebuild and by pure regression tests.
    /// </summary>
    internal static string? ResolveInitialCategory(string? remembered, IReadOnlyList<string> available)
    {
        if (!string.IsNullOrEmpty(remembered) && available.Contains(remembered, StringComparer.Ordinal))
        {
            return remembered;
        }

        if (available.Contains(GeneralCategory, StringComparer.Ordinal))
        {
            return GeneralCategory;
        }

        return available.FirstOrDefault();
    }
}
