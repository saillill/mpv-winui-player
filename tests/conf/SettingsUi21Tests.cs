using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI21 regressions for the six desktop detail pages regrouped on the shared
/// Shell: appearance (10), input (18), playback (16), encoding (10),
/// colour/GPU (13) and configuration/scripts (19). tools/check-ui21.py proves
/// the builders render exactly these live routed key sets; these cases pin the
/// stable desktop addresses, non-advanced routing, Build projection and back
/// to the desktop overview without changing option keys or categories.
/// </summary>
[TestFixture]
public sealed class SettingsUi21Tests
{
    private static readonly (string Id, (string Key, string Section)[] Rows)[] Pages =
    [
        (SettingsBrowsePages.DesktopAppearancePage,
        [
            ("PlayerStyle", "SectionPlayerAppearance"),
            ("ThemeType", "SectionPlayerAppearance"),
            ("AccentColorMode", "SectionPlayerAppearance"),
            ("AccentColor", "SectionPlayerAppearance"),
            ("BackdropType", "SectionPlayerAppearance"),
            ("UiFont", "SectionPlayerAppearance"),
            ("ControlBarLayout", "SectionPlayerAppearance"),
            ("Mpv_backdrop_type", "SectionGenGeneralDesktop"),
            ("Mpv_osc", "SectionGenGeneralDesktop"),
            ("Mpv_force_rgba_osd_rendering", "SectionGenPlayerWindow"),
        ]),
        (SettingsBrowsePages.DesktopInputPage,
        [
            ("InputIme", "SectionProgramConfig"),
            ("Mpv_input_ar_delay", "SectionGenWindowInput"),
            ("Mpv_input_ar_rate", "SectionGenWindowInput"),
            ("Mpv_input_builtin_drag_and_drop", "SectionGenWindowInput"),
            ("Mpv_input_builtin_dragging", "SectionGenWindowInput"),
            ("Mpv_input_key_fifo_size", "SectionGenWindowInput"),
            ("Mpv_input_right_alt_gr", "SectionGenWindowInput"),
            ("Mpv_input_vo_keyboard", "SectionGenWindowInput"),
            ("Mpv_input_media_keys", "SectionGenWindowInput"),
            ("Mpv_input_cursor", "SectionGenInputBehavior"),
            ("Mpv_input_cursor_passthrough", "SectionGenInputBehavior"),
            ("Mpv_input_doubleclick_time", "SectionGenInputBehavior"),
            ("Mpv_input_dragging_deadzone", "SectionGenInputBehavior"),
            ("Mpv_input_preprocess_wheel", "SectionGenInputBehavior"),
            ("Mpv_input_tablet_emulate_mouse", "SectionGenInputBehavior"),
            ("Mpv_input_touch_emulate_mouse", "SectionGenInputBehavior"),
            ("Mpv_native_keyrepeat", "SectionGenInputBehavior"),
            ("Mpv_native_touch", "SectionGenInputBehavior"),
        ]),
        (SettingsBrowsePages.DesktopPlaybackPage,
        [
            ("Mpv_force_render", "SectionGenPlaybackBehavior"),
            ("Mpv_frames", "SectionGenPlaybackBehavior"),
            ("Mpv_hr_seek_demuxer_offset", "SectionGenPlaybackBehavior"),
            ("Mpv_keep_open_pause", "SectionGenPlaybackBehavior"),
            ("Mpv_pause", "SectionGenPlaybackBehavior"),
            ("Mpv_play_direction", "SectionGenPlaybackBehavior"),
            ("Mpv_priority", "SectionGenPlaybackBehavior"),
            ("Mpv_shuffle", "SectionGenPlaybackBehavior"),
            ("Mpv_sstep", "SectionGenPlaybackBehavior"),
            ("Mpv_stop_playback_on_init_failure", "SectionGenPlaybackBehavior"),
            ("Mpv_ignore_path_in_watch_later_config", "SectionGenHistory"),
            ("Mpv_rebase_start_time", "SectionGenHistory"),
            ("Mpv_resume_playback_check_mtime", "SectionGenHistory"),
            ("Mpv_save_watch_history", "SectionGenHistory"),
            ("Mpv_watch_history_path", "SectionGenHistory"),
            ("Mpv_write_filename_in_watch_later_config", "SectionGenHistory"),
        ]),
        (SettingsBrowsePages.DesktopEncodingPage,
        [
            ("Mpv_oac", "SectionGenGeneralEncoding"),
            ("Mpv_oacopts", "SectionGenGeneralEncoding"),
            ("Mpv_ocopy_metadata", "SectionGenGeneralEncoding"),
            ("Mpv_of", "SectionGenGeneralEncoding"),
            ("Mpv_ofopts", "SectionGenGeneralEncoding"),
            ("Mpv_orawts", "SectionGenGeneralEncoding"),
            ("Mpv_oremove_metadata", "SectionGenGeneralEncoding"),
            ("Mpv_oset_metadata", "SectionGenGeneralEncoding"),
            ("Mpv_ovc", "SectionGenGeneralEncoding"),
            ("Mpv_ovcopts", "SectionGenGeneralEncoding"),
        ]),
        (SettingsBrowsePages.DesktopColourGpuPage,
        [
            ("Mpv_allow_delayed_peak_detect", "SectionGenColourManagement"),
            ("Mpv_error_diffusion", "SectionGenColourManagement"),
            ("Mpv_sdr_adjust_gamma", "SectionGenColourManagement"),
            ("Mpv_temporal_dither", "SectionGenColourManagement"),
            ("Mpv_temporal_dither_period", "SectionGenColourManagement"),
            ("Mpv_treat_srgb_as_power22", "SectionGenColourManagement"),
            ("Mpv_use_embedded_icc_profile", "SectionGenColourManagement"),
            ("Mpv_corner_rounding", "SectionGenGpuBackend"),
            ("Mpv_d3d11va_zero_copy", "SectionGenGpuBackend"),
            ("Mpv_fbo_format", "SectionGenGpuBackend"),
            ("Mpv_libplacebo_opts", "SectionGenGpuBackend"),
            ("Mpv_scaler_resizes_only", "SectionGenGpuBackend"),
            ("Mpv_spirv_compiler", "SectionGenGpuBackend"),
        ]),
        (SettingsBrowsePages.DesktopConfigPage,
        [
            ("Mpv_config", "SectionGenConfigProfile"),
            ("Mpv_include", "SectionGenConfigProfile"),
            ("Mpv_player_operation_mode", "SectionGenConfigProfile"),
            ("Mpv_profile", "SectionGenConfigProfile"),
            ("Mpv_reset_on_next_file", "SectionGenConfigProfile"),
            ("Mpv_use_filedir_conf", "SectionGenConfigProfile"),
            ("Mpv_scripts", "SectionGenGeneralScripting"),
            ("Mpv_idle", "SectionGenWindowScripts"),
            ("Mpv_load_auto_profiles", "SectionGenWindowScripts"),
            ("Mpv_load_commands", "SectionGenWindowScripts"),
            ("Mpv_load_console", "SectionGenWindowScripts"),
            ("Mpv_load_context_menu", "SectionGenWindowScripts"),
            ("Mpv_load_positioning", "SectionGenWindowScripts"),
            ("Mpv_load_scripts", "SectionGenWindowScripts"),
            ("Mpv_load_select", "SectionGenWindowScripts"),
            ("Mpv_load_stats_overlay", "SectionGenWindowScripts"),
            ("Mpv_load_unsafe_playlists", "SectionGenWindowScripts"),
            ("Mpv_msg_level", "SectionGenWindowScripts"),
            ("Mpv_script_opts", "SectionGenWindowScripts"),
        ]),
    ];

    [Test]
    public void Ui21SixDesktopPagesKeepEveryRealKeyUniqueAndRouted()
    {
        var allKeys = new HashSet<string>(StringComparer.Ordinal);
        var widths = new List<int>();
        foreach (var (id, rows) in Pages)
        {
            widths.Add(rows.Length);
            Assert.That(SettingsBrowsePages.IsDesktopPage(id), Is.True, id);
            Assert.That(SettingsBrowsePages.DesktopPageFor(id), Is.Not.Null, id);
            Assert.That(SettingsBrowsePages.IsVideoPage(id), Is.False, id);
            Assert.That(SettingsBrowsePages.IsSemanticPage(id), Is.False, id);
            Assert.That(SettingsBrowsePages.DesktopPageOrder(id), Is.GreaterThanOrEqualTo(0), id);
            Assert.That(SettingsBrowsePages.DesktopPageOrder(id), Is.LessThan(11), id);
            foreach (var (key, section) in rows)
            {
                Assert.That(allKeys.Add(key), Is.True, $"{id}: duplicate key {key}");
                Assert.That(SettingsBrowsePages.DesktopGroupFor(key), Is.EqualTo(id),
                    $"{id}: DesktopGroupFor for {key}");
                Assert.That(SettingsBrowsePages.GroupOverride("desktop", key, section), Is.EqualTo(id),
                    $"{id}: GroupOverride for {key} / {section}");
            }
        }

        Assert.That(widths, Is.EqualTo(new[] { 10, 18, 16, 10, 13, 19 }));
        Assert.That(allKeys.Count, Is.EqualTo(86));
    }

    [Test]
    public void DesktopTableStillProjectsAllElevenPagesAndTheSixKeepTheirStableAddresses()
    {
        var allDesktopKeys = SettingsBrowsePages.DesktopPages.SelectMany(page => page.Keys).ToList();
        Assert.That(allDesktopKeys, Has.Count.EqualTo(166));
        Assert.That(allDesktopKeys.Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(166));

        var rows = allDesktopKeys
            .Select(key => new SettingsBrowseRow(
                key,
                SettingsBrowsePages.GroupOverride("desktop", key, string.Empty)!,
                "桌面",
                false))
            .ToList();
        var pages = SettingsBrowsePages.Build(rows);

        Assert.That(pages, Has.Count.EqualTo(SettingsBrowsePages.DesktopPages.Length));
        Assert.That(pages.Select(page => page.Address),
            Is.EqualTo(SettingsBrowsePages.DesktopPages.Select(page => page.Id)));
        Assert.That(pages.Select(page => page.Keys.Count), Is.EqualTo(new[]
        {
            10, 29, 7, 18, 7, 7, 16, 30, 10, 13, 19,
        }));

        foreach (var (id, expectedRows) in Pages)
        {
            var page = SettingsRouting.PageFor(pages, id);
            Assert.That(page, Is.Not.Null, id);
            Assert.That(page!.Address, Is.EqualTo(id));
            Assert.That(page.IsAdvanced, Is.False, id);
            Assert.That(page.IsDirect, Is.False, id);
            Assert.That(page.Keys, Is.EqualTo(expectedRows.Select(row => row.Key).ToArray()), id);
            Assert.That(SettingsRouting.ParentOf(pages, page), Is.Null, id);
            Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 0),
                Is.EqualTo(SettingsBreadcrumbTarget.Root), id);
            Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 1),
                Is.EqualTo(SettingsBreadcrumbTarget.None), id);
            Assert.That(SettingsRouting.Trail("桌面", "桌面", null, false, "高级设置"),
                Is.EqualTo(new[] { "桌面", "桌面" }), id);

            var history = new SettingsNavigationHistory();
            history.Visit(new("desktop", null, false, ""), 0);
            history.Visit(new("desktop", page.Address, false, ""), 0);
            Assert.That(history.Back()!.Anchor, Is.Null, id);
        }
    }
}
