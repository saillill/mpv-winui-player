using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Layout;

internal sealed record SettingsBrowseRow(string Key, string GroupId, string Caption, bool IsAdvanced, bool KeepPage = false, bool IsApplicable = true);

internal sealed record SettingsBrowsePage(string Caption, bool IsAdvanced, IReadOnlyList<string> Keys, bool IsDirect = false, string GroupId = "")
{
    internal string AnchorKey => Keys[0];

    /// <summary>
    /// The stable address of this page: its browse group when it has one, else
    /// its first row's key.
    ///
    /// <para>A group id is a projection id (never localized, never a row key),
    /// so a page addressed by it keeps resolving after the user reorders its
    /// rows and after a language switch. The same section can be projected twice
    /// -- once as its ordinary page and once behind the advanced branch -- so the
    /// advanced projection carries its own suffix; otherwise the two would share
    /// an address and the branch would open the wrong one.</para>
    ///
    /// <para>A page without a group -- a user's own folder -- is addressed by its
    /// anchor key, which is what the layout already stores.</para>
    /// </summary>
    internal string Address => string.IsNullOrEmpty(GroupId)
        ? AnchorKey
        : IsAdvanced ? GroupId + "#advanced" : GroupId;
}

/// <summary>
/// One navigation entry of the 视频 category: a stable id, its glyph, its
/// localized caption and description, and the sections it collects.
///
/// <para>The video category used to project one page per <em>section</em> (and
/// folded most hand-written rows into a single "画面" page through a caption
/// map), which is why the category read as seven uneven entries: one 100-row
/// wall, four real leaves, and a few generated sections whose icons came from
/// their folder glyphs. This table is the projection the design actually wants:
/// ten entries named after what a user changes, each collecting the technical
/// sections that belong to it -- including the ones that used to be behind the
/// 高级设置 branch. No row, key, section id or stored order changes; only which
/// page a row is shown on.</para>
///
/// <para><see cref="Sections"/> is checked against the option tree by
/// <c>tools/check-settings-shell.py</c>: every video row has to land in exactly
/// one of these pages, or it would become unreachable when the advanced branch
/// is no longer offered.</para>
/// </summary>
internal sealed record VideoPage(
    string Id,
    string Glyph,
    string[] Sections,
    bool DetailOnly = false);

/// <summary>One semantic page of the 桌面 category. Keys are the option tree's
/// stable row keys; no section, caption or stored order is changed by moving a
/// row into one of these presentation pages.</summary>
internal sealed record DesktopPage(string Id, string Glyph, string[] Keys);

/// <summary>A semantic detail page of a non-desktop redesigned category. The
/// id is the stable browse address and the keys are its rows in display order.
/// The four categories whose roots used to be walls of controls (playback,
/// audio, subtitles) publish every row through one of these tables.</summary>
internal sealed record SemanticPage(string Id, string[] Keys);

/// <summary>A presentation-only partition. Stable option keys keep an open page
/// addressable after localization, reordering or a layout rebuild.</summary>
internal static class SettingsBrowsePages
{
    /// <summary>The browse group of the 视频 → 滤镜与着色器 leaf.</summary>
    internal const string VideoFiltersShadersGroup = "filters-shaders";

    /// <summary>The browse group of 视频 → NVIDIA 增强.</summary>
    internal const string VideoNvidiaGroup = "nvidia-enhanced";

    /// <summary>The browse group of 视频 → DLSS 5 (reached from the NVIDIA page's arrow).</summary>
    internal const string VideoDlss5Group = "dlss5";

    /// <summary>The browse group of 视频 → 补帧.</summary>
    internal const string VideoInterpolationGroup = "interpolation";

    /// <summary>The browse group of 视频 → 滤镜与着色器 → 着色器设置 (a detail page).</summary>
    internal const string VideoShaderSettingsGroup = "shader-settings";

    internal const string VideoDecodePage = "video-decode";
    internal const string VideoOutputPage = "video-output";
    internal const string VideoImagePage = "video-image";
    internal const string VideoScalePage = "video-scale";
    internal const string VideoHdrPage = "video-hdr";
    internal const string VideoSyncPage = "video-sync";
    internal const string VideoScreenshotPage = "video-screenshot";

    // The 桌面 category's semantic pages. "appearance" keeps the id the old
    // appearance-only override used, so stored navigation addresses survive.
    internal const string DesktopAppearancePage = "appearance";
    internal const string DesktopWindowPage = "desktop-window";
    internal const string DesktopPipPage = "desktop-pip";
    internal const string DesktopInputPage = "desktop-input";
    internal const string DesktopSystemPage = "desktop-system";
    internal const string DesktopApplicationPage = "desktop-application";
    internal const string DesktopPlaybackPage = "desktop-playback";
    internal const string DesktopMediaPage = "desktop-media";
    internal const string DesktopEncodingPage = "desktop-encoding";
    internal const string DesktopColourGpuPage = "desktop-colour-gpu";
    internal const string DesktopConfigPage = "desktop-config";

    // UI18 screen-display and shortcut detail addresses. These are stable page
    // ids; the old localized captions remain resolvable through Find's caption
    // fallback so navigation history captured before the redesign still lands.
    internal const string OsdBehaviorPage = "osd-behavior";
    internal const string OsdAppearancePage = "osd-appearance";
    internal const string OsdTextPage = "osd-text";
    internal const string OsdPositionPage = "osd-position";
    internal const string OsdMetadataPage = "osd-metadata";
    internal const string OsdOptionsPage = "osd-options";
    internal const string ShortcutInputPage = "shortcuts-input";
    internal const string ShortcutPlaybackPage = "shortcuts-playback";
    internal const string ShortcutMediaPage = "shortcuts-media";
    internal const string ShortcutToolsPage = "shortcuts-tools";

    // UI19 configuration & tools detail addresses. The component centre keeps
    // its existing stable key ("ComponentCenter") and the classic component
    // control path; these two addresses replace the localized captions the
    // short config/diagnostic pages used to be addressed by, so a language
    // switch or stored history entry still lands on the same page.
    internal const string ToolsConfigPage = "tools-config";
    internal const string ToolsDiagnosticsPage = "tools-diagnostics";

    /// <summary>
    /// The 桌面 overview's entries, in user-facing order: the high-frequency
    /// appearance, window, PiP, input, integration and application work first,
    /// then the advanced mpv groups. Every desktop row belongs to exactly one
    /// entry; the inventory check owns the exhaustive comparison.
    /// </summary>
    internal static readonly DesktopPage[] DesktopPages =
    [
        new(DesktopAppearancePage, "\uE7F8",
        [
            "PlayerStyle", "ThemeType", "AccentColorMode", "AccentColor",
            "BackdropType", "UiFont", "ControlBarLayout",
            "Mpv_backdrop_type", "Mpv_osc", "Mpv_force_rgba_osd_rendering",
        ]),
        new(DesktopWindowPage, "\uE745",
        [
            "StartFullscreen", "AutoWindowResize", "WindowTitle", "WindowAspectRatioLock",
            "WindowStartMaximized", "WindowRememberSize", "AlwaysOnTop",
            "CursorAutohide", "CursorAutohideFsOnly", "WindowBorder", "TitleBar",
            "Mpv_autofit", "Mpv_autofit_larger", "Mpv_autofit_smaller",
            "Mpv_border_background", "Mpv_force_window", "Mpv_force_window_position",
            "Mpv_fs_screen", "Mpv_fs_screen_name", "Mpv_geometry", "Mpv_show_in_taskbar",
            "Mpv_window_affinity", "Mpv_window_corners", "Mpv_window_dragging",
            "Mpv_window_maximized", "Mpv_window_minimized", "Mpv_window_scale",
            "Mpv_hidpi_window_scale", "Mpv_title",
        ]),
        new(DesktopPipPage, "\uEE49",
        [
            "WindowPiP", "WindowPiPSize", "WindowPiPAspectRatioLock", "WindowPiPAnchor",
            "WindowPiPShowTopButtons", "WindowPiPShowControls", "WindowPiPOpacity",
        ]),
        new(DesktopInputPage, "\uE90F",
        [
            "InputIme", "Mpv_input_ar_delay", "Mpv_input_ar_rate",
            "Mpv_input_builtin_drag_and_drop", "Mpv_input_builtin_dragging",
            "Mpv_input_key_fifo_size", "Mpv_input_right_alt_gr", "Mpv_input_vo_keyboard",
            "Mpv_input_media_keys", "Mpv_input_cursor", "Mpv_input_cursor_passthrough",
            "Mpv_input_doubleclick_time", "Mpv_input_dragging_deadzone",
            "Mpv_input_preprocess_wheel", "Mpv_input_tablet_emulate_mouse",
            "Mpv_input_touch_emulate_mouse", "Mpv_native_keyrepeat", "Mpv_native_touch",
        ]),
        new(DesktopSystemPage, "\uE8C8",
        [
            "Mpv_drag_and_drop", "Mpv_media_controls", "Mpv_snap_window",
            "Mpv_stop_screensaver", "Mpv_taskbar_progress",
            "Mpv_clipboard_backends", "Mpv_clipboard_monitor",
        ]),
        new(DesktopApplicationPage, "\uE8E5",
        [
            "CurrentLanguage", "CheckForUpdates", "VideoLibraryFolders", "MusicLibraryFolders",
            "FileAssociationCheckList", "ActionUnassociateFiles", "TestSignal",
        ]),
        new(DesktopPlaybackPage, "\uE768",
        [
            "Mpv_force_render", "Mpv_frames", "Mpv_hr_seek_demuxer_offset",
            "Mpv_keep_open_pause", "Mpv_pause", "Mpv_play_direction", "Mpv_priority",
            "Mpv_shuffle", "Mpv_sstep", "Mpv_stop_playback_on_init_failure",
            "Mpv_ignore_path_in_watch_later_config", "Mpv_rebase_start_time",
            "Mpv_resume_playback_check_mtime", "Mpv_save_watch_history",
            "Mpv_watch_history_path", "Mpv_write_filename_in_watch_later_config",
        ]),
        new(DesktopMediaPage, "\uE736",
        [
            "Mpv_chapter_merge_threshold", "Mpv_chapter_seek_threshold", "Mpv_chapters_file",
            "Mpv_edition", "Mpv_flatten_editions", "Mpv_index", "Mpv_merge_files",
            "Mpv_ordered_chapters", "Mpv_ordered_chapters_files",
            "Mpv_bluray_angle", "Mpv_bluray_device", "Mpv_dvd_angle", "Mpv_dvd_device",
            "Mpv_dvd_speed", "Mpv_end", "Mpv_force_media_title", "Mpv_force_seekable",
            "Mpv_length", "Mpv_playlist_exts", "Mpv_playlist_inherit_options",
            "Mpv_playlist_start", "Mpv_start",
            "Mpv_archive_exts", "Mpv_autoload_files", "Mpv_external_files", "Mpv_untimed",
            "Mpv_rar_list_all_volumes",
            "Mpv_cover_art_auto", "Mpv_cover_art_files", "Mpv_cover_art_whitelist",
        ]),
        new(DesktopEncodingPage, "\uE718",
        [
            "Mpv_oac", "Mpv_oacopts", "Mpv_ocopy_metadata", "Mpv_of", "Mpv_ofopts",
            "Mpv_orawts", "Mpv_oremove_metadata", "Mpv_oset_metadata", "Mpv_ovc",
            "Mpv_ovcopts",
        ]),
        new(DesktopColourGpuPage, "\uE765",
        [
            "Mpv_allow_delayed_peak_detect", "Mpv_error_diffusion", "Mpv_sdr_adjust_gamma",
            "Mpv_temporal_dither", "Mpv_temporal_dither_period",
            "Mpv_treat_srgb_as_power22", "Mpv_use_embedded_icc_profile",
            "Mpv_corner_rounding", "Mpv_d3d11va_zero_copy", "Mpv_fbo_format",
            "Mpv_libplacebo_opts", "Mpv_scaler_resizes_only", "Mpv_spirv_compiler",
        ]),
        new(DesktopConfigPage, "\uEA37",
        [
            "Mpv_config", "Mpv_include", "Mpv_player_operation_mode", "Mpv_profile",
            "Mpv_reset_on_next_file", "Mpv_use_filedir_conf", "Mpv_scripts",
            "Mpv_idle", "Mpv_load_auto_profiles", "Mpv_load_commands", "Mpv_load_console",
            "Mpv_load_context_menu", "Mpv_load_positioning", "Mpv_load_scripts",
            "Mpv_load_select", "Mpv_load_stats_overlay", "Mpv_load_unsafe_playlists",
            "Mpv_msg_level", "Mpv_script_opts",
        ]),
    ];

    internal const string PlaybackControlsPage = "playback-controls";
    internal const string PlaybackSeekingPage = "playback-seeking";
    internal const string PlaybackPreviewPage = "playback-preview";
    internal const string PlaybackPlaylistPage = "playback-playlist";
    internal const string PlaybackStoragePage = "playback-storage";
    internal const string PlaybackReversePage = "playback-reverse";
    internal const string PlaybackTracksPage = "playback-tracks";

    internal const string AudioVolumePage = "audio-volume";
    internal const string AudioOutputPage = "audio-output";
    internal const string AudioExternalPage = "audio-external";
    internal const string AudioQualityPage = "audio-quality";
    internal const string AudioCoverPage = "audio-cover";
    internal const string AudioOnlinePage = "audio-online";

    internal const string SubtitlesBehaviorPage = "subtitles-behavior";
    internal const string SubtitlesStylePage = "subtitles-style";
    internal const string SubtitlesPositionPage = "subtitles-position";
    internal const string SubtitlesImagePage = "subtitles-image";
    internal const string SubtitlesAssPage = "subtitles-ass";
    internal const string SubtitlesFilterPage = "subtitles-filter";

    /// <summary>The playlist's seven detail pages, in the order its overview shows
    /// them. Every one collects related controls; no page owns a single switch.</summary>
    internal static readonly SemanticPage[] PlaybackPages =
    [
        new(PlaybackControlsPage,
        [
            "LoopPlaylist", "LoopFile", "KeepOpen", "Speed", "SavePositionOnQuit",
            "ResumePlayback", "AbLoopA", "AbLoopB", "AbLoopCount",
        ]),
        new(PlaybackSeekingPage, ["SeekHoldEnabled", "HrSeek", "HrSeekFramedrop"]),
        new(PlaybackPreviewPage,
            ["EnableVideoPreview", "ThumbnailPreviewWidth", "ThumbnailUpdateInterval"]),
        new(PlaybackPlaylistPage,
        [
            "AutoCreatePlaylist", "DirectoryMode", "DirectoryFilterTypes", "VideoExts",
            "ImageExts", "ImageDisplayDuration",
        ]),
        new(PlaybackStoragePage, ["WatchLaterDir", "WatchLaterOptions"]),
        new(PlaybackReversePage, ["VideoReversalBuffer", "AudioReversalBuffer"]),
        new(PlaybackTracksPage,
        [
            "Mpv_aid", "Mpv_show_dependent_tracks", "Mpv_sid", "Mpv_track_auto_selection",
            "Mpv_vid", "Mpv_vlang",
        ]),
    ];

    /// <summary>The audio category's six purpose-built detail pages. The four
    /// online-service action rows are options too (they are created at runtime)
    /// and therefore belong in this table alongside the inventory rows.</summary>
    internal static readonly SemanticPage[] AudioPages =
    [
        new(AudioVolumePage,
        [
            "Replaygain", "AudioDelay", "AudioPitchCorrection", "VolumeMax", "Mpv_volume",
            "Mpv_volume_max", "Mpv_volume_gain", "Mpv_volume_gain_max", "Mpv_volume_gain_min",
            "Mpv_mute", "Mpv_replaygain_clip", "Mpv_replaygain_fallback", "Mpv_replaygain_preamp",
            "Mpv_pitch", "Mpv_autosync", "Mpv_initial_audio_sync",
        ]),
        new(AudioOutputPage,
        [
            "AudioDevice", "AudioExclusive", "AudioChannels", "AudioFormat", "AudioSampleRate",
            "AudioSpdif", "AudioStreamSilence", "Mpv_wasapi_exclusive_buffer",
            "Mpv_audio_client_name", "Mpv_audio_set_media_role",
        ]),
        new(AudioExternalPage,
            ["AudioLanguage", "AudioFileAuto", "AudioFilePaths", "AudioDisplay", "AudioExts", "Mpv_audio_files"]),
        new(AudioQualityPage,
        [
            "AudioBuffer", "AudioWaitOpen", "AudioGapless", "AudioNormalizeDownmix",
            "AdLavcDownmix", "Mpv_ad_lavc_ac3drc", "Mpv_ad_lavc_threads",
            "Mpv_audio_fallback_to_null", "Mpv_audio_resample_cutoff",
            "Mpv_audio_resample_filter_size", "Mpv_audio_resample_linear",
            "Mpv_audio_resample_max_output_size", "Mpv_audio_resample_phase_shift",
            "Mpv_ad_queue_enable", "Mpv_ad_queue_max_bytes", "Mpv_ad_queue_max_samples",
            "Mpv_ad_queue_max_secs", "Mpv_audio_demuxer",
        ]),
        new(AudioCoverPage,
        [
            "CoverArtPreferEmbedded", "CoverArtAlwaysScan", "CoverArtLoadFromFilesystem",
            "CoverArtPreload", "CoverArtNames", "CoverArtImageExts",
        ]),
        new(AudioOnlinePage,
        [
            "MusicAutoLookup", "MusicMetadataSources", "MusicFingerprintTool",
            "ActionMusicOnlineLastFmKey", "ActionMusicOnlineCache",
            "ActionMusicRecognitionAppKey", "ActionMusicRecognitionUserKey",
        ]),
    ];

    /// <summary>The subtitle category's six detail pages: behavior/source,
    /// typography, placement, bitmap image subtitles, ASS overrides and filtering.</summary>
    internal static readonly SemanticPage[] SubtitlesPages =
    [
        new(SubtitlesBehaviorPage,
        [
            "SubtitleLanguage", "SubAuto", "SubFilePaths", "SubFallback", "SubsMatchOsLanguage",
            "SubsWithMatchingAudio", "SubsFallbackForced", "SubVisibility",
            "SecondarySubVisibility", "SubClearOnSeek", "SubCodePage", "SubForcedEventsOnly",
            "SubFilterSdh", "SubFilterSdhEnclosures", "SubFilterSdhHarder", "Mpv_secondary_sid",
            "Mpv_teletext_page", "Mpv_sub_auto_exts", "Mpv_sub_create_cc_track",
            "Mpv_sub_demuxer", "Mpv_sub_files",
        ]),
        new(SubtitlesStylePage,
        [
            "SubFontSize", "SubScaleByWindow", "SubLineSpacing", "SubHinting", "SubBold",
            "SubItalic", "SubFont", "SubFontFile", "SubFontProvider", "SubColor",
            "SubBackColor", "SubBorderColor", "SubOutlineColor", "SubOutlineSize",
            "SubShadowOffset", "SubBlur", "SubGauss", "SubSpacing", "SubScale",
            "SubScaleSigns", "SubShaper", "Mpv_sub_border_style", "Mpv_sub_glyph_limit",
            "Mpv_sub_gray", "Mpv_sub_scale_with_window",
        ]),
        new(SubtitlesPositionPage,
        [
            "SubDelay", "SubPos", "SubJustify", "SubAlignX", "SubAlignY", "SubMarginX",
            "SubMarginY", "SubMarginYOffset", "SubUseMargins", "SecondarySubDelay",
            "SecondarySubPos", "SecondarySubScale", "SubFixTiming", "SubFixTimingThreshold",
        ]),
        new(SubtitlesImagePage,
        [
            "SubHdrPeak", "ImageSubsHdrPeak", "ImageSubsVideoResolution",
            "StretchImageSubsToScreen", "SubBitmapMaxSize", "Mpv_stretch_dvd_subs",
        ]),
        new(SubtitlesAssPage,
        [
            "SubAssOverride", "SubAssUseVideoData", "SubAssVideoAspectOverride",
            "SubAssVsfilterColorCompat", "SubAssStyleOverrides", "SubAssForceMargins",
            "SubAssScaleWithWindow", "SubEmbeddedFonts", "BlendSubtitles", "SubAssJustify",
            "SubAssPruneDelay", "SecondarySubAssOverride", "Mpv_sub_ass",
            "Mpv_sub_ass_styles",
        ]),
        new(SubtitlesFilterPage,
        [
            "Mpv_sub_filter_jsre", "Mpv_sub_filter_regex", "Mpv_sub_filter_regex_enable",
            "Mpv_sub_filter_regex_plain", "Mpv_sub_filter_regex_warn", "Mpv_sub_speed",
            "Mpv_sub_stretch_durations", "Mpv_sub_fix_timing_keep", "Mpv_sub_fps",
            "Mpv_sub_past_video_end", "Mpv_sub_vsfilter_bidi_compat",
        ]),
    ];

    internal static readonly SemanticPage[] SemanticPages =
        PlaybackPages.Concat(AudioPages).Concat(SubtitlesPages).ToArray();

    /// <summary>
    /// Every row the 播放 detail pages render, in design order, flattened for the
    /// graphical-row filter and the regression checks. Kept beside the desktop
    /// table because both are published graphical settings: SettingDescriptor
    /// uses <see cref="IsDesignedSettingKey"/> so generated mpv-backed rows in
    /// these categories survive the graphical-row filter. Other categories keep
    /// their existing ConfigurationFile/Compatibility classification.
    /// </summary>
    internal static readonly string[] PlaybackKeys =
        PlaybackPages.SelectMany(page => page.Keys).ToArray();

    /// <summary>
    /// The video category's ten navigation entries, in the order the page shows
    /// them. The four enhancement leaves are in the same table because they are
    /// navigation entries too; their rows come from <see cref="VideoLeaves"/>.
    /// </summary>
    internal static readonly VideoPage[] VideoPages =
    [
        // Glyphs are semantic on purpose. The previous table inherited the
        // section folder glyphs, so decode was a flag (E7C1), HDR was Wi-Fi
        // (E701), NVIDIA was a smart card (E964) and scaling was "Movies"
        // (E8B2): an icon that names a different subject than its caption.
        new(VideoDecodePage, "\uE8B2", ["SectionGenVideoDecode", "SectionVideoDecode"]),
        new(VideoOutputPage, "\uE7F4", ["SectionGenVideoOutput", "SectionGpuD3d11"]),
        new(VideoImagePage, "\uE8B9",
            [
                "SectionVideoImage", "SectionGenVideoProcess", "SectionVideoGeometry",
                "SectionGenGeometry", "SectionGpuBackground",
            ]),
        new(VideoScalePage, "\uE71E", ["SectionGenVideoScale", "SectionGpuScaling"]),
        new(VideoHdrPage, "\uE706",
            [
                "SectionGenColourHdr", "SectionColorManagement", "SectionGenColourManagement",
                "SectionToneMapping",
                "SectionTargetColorspace",
            ]),
        new(VideoFiltersShadersGroup, "\uE71C", ["SectionGpuShaders"]),
        new(VideoNvidiaGroup, "\uE7FC", ["SectionVideoFilters"]),
        new(VideoInterpolationGroup, "\uE8B1", ["SectionInterpolation"]),
        new(VideoSyncPage, "\uE895", ["SectionGenFrameSync", "SectionVideoSync"]),
        new(VideoScreenshotPage, "\uE722",
            ["SectionGenScreenshot", "SectionScreenshotLocation", "SectionScreenshotQuality"]),
        // A detail page: the shader parameters, the extra list and the cache.
        // They used to be rows on the 滤镜与着色器 page itself, which made a
        // management surface read as a wall of paths.
        new(VideoShaderSettingsGroup, "\uE943", ["SectionGpuShaders"], DetailOnly: true),
        new(VideoDlss5Group, "\uE7FC", ["SectionVideoFilters"], DetailOnly: true),
    ];

    /// <summary>
    /// The video category's four enhancement leaves, as the rows each one owns.
    ///
    /// <para>One table, because three things have to agree about it: the browse
    /// projection (which leaf a row lands in), the designed pages (which keys
    /// each one renders) and the coverage check
    /// (<c>tools/check-settings-shell.py</c>). The rows used to be one leaf that
    /// mixed the RTX switches, the shader chain and the interpolation controls,
    /// which is why the page read as a list of unrelated switches.</para>
    ///
    /// <para>The 视频滤镜 rows are real settings: <c>deband</c>, the sharpen
    /// amount, <c>deinterlace</c> and the <c>lavfi-complex</c> graph. They are
    /// the app's actual video-filter controls, and they live with the shader
    /// chain because both answer "what happens to the picture".</para>
    /// </summary>
    internal static readonly (string Group, string[] Keys)[] VideoLeaves =
    [
        (VideoNvidiaGroup,
        [
            "VsrAutoEnabled", "HdrAutoMode", "HdrAutoLog", "NvidiaEnhanceStatus",
        ]),
        (VideoDlss5Group,
        [
            // The switch owns the page it enables: it is the row on the NVIDIA
            // page and the enable group on this one, which is why the NVIDIA
            // design may render a key it does not own.
            "ActionDlss5Preview",
            "NvidiaDlss5Status", "ActionDlss5PickRuntime", "ActionDlss5Reprobe",
            "ActionDlss5Strength", "ActionDlss5Rate",
            "ActionDlss5CharacterMask", "ActionDlss5Skin", "ActionDlss5Compare",
            "ActionDlss5RenoDxReset", "ActionDlss5RenoDxTone", "ActionDlss5RenoDxStructure",
            "ActionDlss5RenoDxDetail", "ActionDlss5RenoDxColour", "ActionDlss5RenoDxStability",
            "ActionDlss5RenoDxPasses", "ActionDlss5RenoDxResolution",
        ]),
        (VideoFiltersShadersGroup,
        [
            "GlslShaders", "Deband", "PictureSharpen", "Deinterlace", "Mpv_lavfi_complex",
        ]),
        (VideoShaderSettingsGroup,
        [
            "GlslShaderOpts", "GlslShadersAppend", "GpuShaderCache", "GpuShaderCacheDir",
        ]),
        (VideoInterpolationGroup,
        [
            "InterpStatus", "ActionInterpEnable", "ActionInterpRuntime", "ActionInterpCore",
            "ActionInterpUseCore", "InterpModel", "ActionInterpReprobe",
        ]),
    ];

    /// <summary>True for a group that is one of the video category's leaves.</summary>
    internal static bool IsVideoLeaf(string? group) =>
        group is VideoNvidiaGroup or VideoDlss5Group or VideoFiltersShadersGroup
            or VideoInterpolationGroup or VideoShaderSettingsGroup;

    /// <summary>True for any page of this category, leaf or collected section.</summary>
    internal static bool IsVideoPage(string? group) => VideoPageFor(group) is not null;

    /// <summary>The table entry for a video page id, or null.</summary>
    internal static VideoPage? VideoPageFor(string? group)
    {
        if (string.IsNullOrEmpty(group))
        {
            return null;
        }

        foreach (var page in VideoPages)
        {
            if (string.Equals(page.Id, group, StringComparison.Ordinal))
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>The page a section belongs to, or null when the section is not ours.</summary>
    internal static string? VideoPageForSection(string? sectionId)
    {
        if (string.IsNullOrEmpty(sectionId))
        {
            return null;
        }

        foreach (var page in VideoPages)
        {
            if (page.Sections.Contains(sectionId, StringComparer.Ordinal))
            {
                return page.Id;
            }
        }

        return null;
    }

    /// <summary>The navigation order of a video page (int.MaxValue for everything else).</summary>
    internal static int VideoPageOrder(string? group)
    {
        for (var index = 0; index < VideoPages.Length; index++)
        {
            if (string.Equals(VideoPages[index].Id, group, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return int.MaxValue;
    }

    /// <summary>
    /// A leaf that is only reachable from another page's arrow, never from the
    /// category overview: the DLSS 5 detail (from the NVIDIA row) and the shader
    /// settings (from the 滤镜与着色器 page). A card for either would offer a
    /// second way in beside the row that already owns it.
    /// </summary>
    internal static bool IsDetailGroup(string? group) =>
        VideoPageFor(group)?.DetailOnly is true;

    /// <summary>The page a detail page goes back to, or null.</summary>
    internal static string? DetailParent(string? group) => group switch
    {
        VideoDlss5Group => VideoNvidiaGroup,
        VideoShaderSettingsGroup => VideoFiltersShadersGroup,
        _ => null,
    };

    /// <summary>The video leaf a row belongs to, or null when the row is elsewhere.</summary>
    internal static string? VideoLeafFor(string key)
    {
        foreach (var (group, keys) in VideoLeaves)
        {
            if (Array.IndexOf(keys, key) >= 0)
            {
                return group;
            }
        }

        return null;
    }

    /// <summary>The rows that leaf owns, in table order.</summary>
    internal static IReadOnlyList<string> VideoLeafKeys(string group) =>
        VideoLeaves.FirstOrDefault(leaf => leaf.Group == group).Keys ?? [];

    /// <summary>
    /// Rows that leaf owns, in table order. Kept as a set for the callers that
    /// ask "is this key in the shader leaf", which is a membership question.
    /// </summary>
    internal static readonly HashSet<string> VideoFiltersShadersKeys =
        new(VideoLeafKeys(VideoFiltersShadersGroup), StringComparer.Ordinal);

    /// <summary>The desktop page table entry with this id, or null.</summary>
    internal static DesktopPage? DesktopPageFor(string? group)
    {
        if (string.IsNullOrEmpty(group))
        {
            return null;
        }

        foreach (var page in DesktopPages)
        {
            if (string.Equals(page.Id, group, StringComparison.Ordinal))
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>The desktop page that owns a row key, or null for a runtime-only row.</summary>
    internal static string? DesktopGroupFor(string key)
    {
        foreach (var page in DesktopPages)
        {
            if (Array.IndexOf(page.Keys, key) >= 0)
            {
                return page.Id;
            }
        }

        return null;
    }

    /// <summary>The overview order of a desktop page (int.MaxValue for custom pages).</summary>
    internal static int DesktopPageOrder(string? group)
    {
        for (var index = 0; index < DesktopPages.Length; index++)
        {
            if (string.Equals(DesktopPages[index].Id, group, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return int.MaxValue;
    }

    /// <summary>True for one of the designed desktop detail pages.</summary>
    internal static bool IsDesktopPage(string? group) => DesktopPageFor(group) is not null;

    /// <summary>True for a row owned by the designed 播放 page.</summary>
    internal static bool IsPlaybackKey(string key) => Array.IndexOf(PlaybackKeys, key) >= 0;

    /// <summary>The semantic detail page with this browse address, or null.</summary>
    internal static SemanticPage? SemanticPageFor(string? group)
    {
        if (string.IsNullOrEmpty(group))
        {
            return null;
        }

        foreach (var page in SemanticPages)
        {
            if (string.Equals(page.Id, group, StringComparison.Ordinal))
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>True for one of the redesigned playback/audio/subtitle detail pages.</summary>
    internal static bool IsSemanticPage(string? group) => SemanticPageFor(group) is not null;

    /// <summary>The semantic page a row belongs to, or null for every other category.</summary>
    internal static string? SemanticGroupFor(string? category, string key)
    {
        var pages = category switch
        {
            "playback" => PlaybackPages,
            "audio" => AudioPages,
            "subtitles" => SubtitlesPages,
            _ => null,
        };
        if (pages is null)
        {
            return null;
        }

        foreach (var page in pages)
        {
            if (Array.IndexOf(page.Keys, key) >= 0)
            {
                return page.Id;
            }
        }

        return null;
    }

    /// <summary>The display order of a semantic detail page (int.MaxValue for others).</summary>
    internal static int SemanticPageOrder(string? group)
    {
        for (var index = 0; index < SemanticPages.Length; index++)
        {
            if (string.Equals(SemanticPages[index].Id, group, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return int.MaxValue;
    }

    /// <summary>
    /// True for a row the designed browsing surface publishes. UI15 makes all
    /// nine categories card-based, so the legacy graphical-row filter must let
    /// every generated mpv-backed row through, not only the first two tables.
    /// Leaving generated rows out drops whole cards (OSD options, demuxer,
    /// shortcut config) and silently shortens audio/video/subtitle detail pages.
    /// </summary>
    internal static bool IsDesignedSettingKey(string key) =>
        key.StartsWith("Mpv_", StringComparison.Ordinal)
        || DesktopGroupFor(key) is not null
        || IsPlaybackKey(key);

    /// <summary>
    /// Partitions rows into browse leaves.
    ///
    /// A page is one group, and a group that the user has to reach through the
    /// advanced branch is a separate page from the same group's ordinary rows.
    /// The 滤镜与着色器 leaf is the one exception, and it is stated here rather
    /// than left to whichever row happens to sort first: its shader half is
    /// filed under an advanced section, and splitting the leaf on that flag is
    /// what turned one page into a card plus a hidden advanced page with no way
    /// to reach it. The rows keep their own <c>AdvancedSection</c> flag -- that
    /// is what the advanced row grouping inside the leaf is -- but the leaf
    /// itself is one ordinary page.
    ///
    /// The same holds for every page of the video category: its technical
    /// sections are part of the page, not a second section behind 高级设置.
    /// </summary>
    internal static List<SettingsBrowsePage> Build(IEnumerable<SettingsBrowseRow> rows) => rows
        .Select(leaf => IsVideoPage(leaf.GroupId) || IsSemanticPage(leaf.GroupId)
            ? leaf with { IsAdvanced = false }
            : leaf)
        .GroupBy(row => (row.GroupId, row.IsAdvanced))
        .Where(group => group.Any(row => row.IsApplicable))
        .Select(group =>
        {
            var keys = group.Select(row => row.Key).ToList();
            // Every group is a page, including a section that currently holds
            // one applicable row. The overview renders only whole-card
            // navigation; flattening a singleton there is the regression UI15
            // removes. Custom folders and advanced leaves keep the same shape.
            const bool direct = false;
            return new SettingsBrowsePage(group.First().Caption, group.Key.IsAdvanced, keys,
                direct, group.Key.GroupId);
        })
        .ToList();

    internal static string? GroupOverride(string? category, string key, string? sectionId) => category switch
    {
        "playback" or "audio" or "subtitles" => SemanticGroupFor(category, key),
        // The video category's pages: one entry per thing a user changes,
        // instead of one leaf that mixed the RTX switches, the shader chain and
        // the interpolation controls, plus a 高级设置 branch for the technical
        // sections that belong beside them.
        "video" when VideoLeafFor(key) is { } leaf => leaf,
        "video" when VideoPageForSection(sectionId) is { } page => page,
        "desktop" => DesktopGroupFor(key),
        "network" => key switch
        {
            "CacheEnabled" or "CacheSecs" or "CacheOnDisk" or "CachePause" or "CachePauseInitial"
                or "CachePauseWait" or "DemuxerReadahead" or "DemuxerMaxBytes" or "DemuxerMaxBackBytes"
                or "DemuxerHysteresisSecs" or "DemuxerCacheDir" or "PrefetchPlaylist"
                or "Mpv_demuxer_seekable_cache" or "Mpv_stream_buffer_size" => "cache",
            "UserAgent" or "Referrer" or "HttpHeaderFields" or "CookiesFile" or "TlsVerify"
                or "Mpv_cookies" or "Mpv_tls_ca_file" or "Mpv_tls_cert_file" or "Mpv_tls_key_file" => "http",
            "HttpProxy" or "NetworkTimeout" or "CurlMaxRedirects" or "CurlMaxRetries"
                or "CurlConnectTimeout" or "CurlBufferSize" or "CurlMaxRequestSize"
                or "Mpv_curl_enabled" or "Mpv_curl_http_version" => "connection",
            "Mpv_hls_bitrate" or "Mpv_rtsp_transport" => "stream",
            // Generated rows in the same functional section as an explicit
            // key must land on the same card. Before UI15 the unmapped half
            // became a second page with the same caption (cache, stream) or a
            // generic section leaf. Keeping all rows of a purpose together is
            // what makes the overview's five network cards exhaustive.
            _ when sectionId == "SectionGenStreamCache" => "cache",
            _ when sectionId == "SectionGenStreamNetwork" => "stream",
            _ when sectionId == "SectionGenStreamDemuxer" => "demuxer",
            _ => null,
        },
        // UI19 configuration & tools: the 4-row configuration page and the
        // 2-row diagnostics page get stable ids instead of being addressed by
        // their localized captions. The component centre's custom page key
        // continues to resolve through the classic component control.
        "tools" when key == SettingsComponentCenter.PageKey => "SectionComponents",
        "tools" when key is "EnableDebugLog" or "TestMpvCommandLog" => ToolsDiagnosticsPage,
        "tools" => ToolsConfigPage,
        _ => null,
    };

    /// <summary>The stable screen-display page for one real OSD section.</summary>
    internal static string? OsdPageForSection(string? sectionId) => sectionId switch
    {
        "SectionOsdBehavior" => OsdBehaviorPage,
        "SectionOsdAppearance" => OsdAppearancePage,
        "SectionOsdText" => OsdTextPage,
        "SectionOsdPosition" => OsdPositionPage,
        "SectionOsdMetadata" => OsdMetadataPage,
        "SectionGenOsd" => OsdOptionsPage,
        _ => null,
    };

    /// <summary>
    /// The same four dynamic shortcut pages the old caption projection made,
    /// keyed by the parsed input.conf group instead of a localized caption.
    /// </summary>
    internal static string ShortcutPageForGroup(string? groupKey) => groupKey switch
    {
        "playback" or "navigation" or "speed" or "volume" => ShortcutPlaybackPage,
        "video" or "audio" or "subtitle" or "filters" => ShortcutMediaPage,
        _ => ShortcutToolsPage,
    };

    internal static bool ChangesCategory(string? currentKey, string? selectedKey) =>
        selectedKey is not null && !string.Equals(currentKey, selectedKey, StringComparison.Ordinal);

    /// <summary>
    /// The page a stored address or a row key points at.
    ///
    /// A page is addressed by its group id, but the navigation history and the
    /// search index can still hold a row key (that is how the previous round
    /// stored "the page whose first row is X"). Both resolve here, so a page
    /// that has been reordered is still found by the key it used to start with.
    /// </summary>
    internal static SettingsBrowsePage? Find(IEnumerable<SettingsBrowsePage> pages, string? optionKey) =>
        optionKey is null
            ? null
            : pages.FirstOrDefault(page => string.Equals(page.Address, optionKey, StringComparison.Ordinal))
                ?? pages.FirstOrDefault(page => page.Keys.Contains(optionKey, StringComparer.Ordinal))
                ?? pages.FirstOrDefault(page => string.Equals(page.Caption, optionKey, StringComparison.Ordinal));
}
