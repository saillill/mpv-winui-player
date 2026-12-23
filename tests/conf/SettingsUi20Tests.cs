using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI20 regressions for the five video detail pages that moved to the shared
/// Shell. The 114 key/section pairs below are the live routed rows (26 + 25 +
/// 17 + 11 + 35); tools/check-ui20.py proves the builders render exactly this
/// set and the live inventory routes it. These compiled cases prove every key
/// still routes to its stable ordinary page, builds without an advanced split,
/// and returns to the video category root.
/// </summary>
[TestFixture]
public sealed class SettingsUi20Tests
{
    private static readonly (string Id, (string Key, string Section)[] Rows)[] Pages =
    [
        (SettingsBrowsePages.VideoDecodePage,
        [
            ("VideoDecodeDirect", "SectionVideoDecode"),
            ("Hwdec", "SectionVideoDecode"),
            ("HwdecCodecs", "SectionVideoDecode"),
            ("Mpv_gpu_hwdec_interop", "SectionGenVideoDecode"),
            ("Mpv_gpu_tex_pad_x", "SectionGenVideoDecode"),
            ("Mpv_gpu_tex_pad_y", "SectionGenVideoDecode"),
            ("Mpv_hwdec_extra_frames", "SectionGenVideoDecode"),
            ("Mpv_hwdec_image_format", "SectionGenVideoDecode"),
            ("Mpv_hwdec_software_fallback", "SectionGenVideoDecode"),
            ("Mpv_hwdec_threads", "SectionGenVideoDecode"),
            ("Mpv_vd_apply_cropping", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_assume_old_x264", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_bitexact", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_check_hw_profile", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_fast", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_film_grain", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_framedrop", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_show_all", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_skipframe", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_skipidct", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_skiploopfilter", "SectionGenVideoDecode"),
            ("Mpv_vd_lavc_threads", "SectionGenVideoDecode"),
            ("Mpv_vd_queue_enable", "SectionGenVideoDecode"),
            ("Mpv_vd_queue_max_bytes", "SectionGenVideoDecode"),
            ("Mpv_vd_queue_max_samples", "SectionGenVideoDecode"),
            ("Mpv_vd_queue_max_secs", "SectionGenVideoDecode"),
        ]),
        (SettingsBrowsePages.VideoOutputPage,
        [
            ("D3d11OutputFormat", "SectionGpuD3d11"),
            ("D3d11ExclusiveFs", "SectionGpuD3d11"),
            ("D3d11Flip", "SectionGpuD3d11"),
            ("D3d11Adapter", "SectionGpuD3d11"),
            ("D3d11SyncInterval", "SectionGpuD3d11"),
            ("D3d11Warp", "SectionGpuD3d11"),
            ("GpuApi", "SectionGpuD3d11"),
            ("GpuContext", "SectionGpuD3d11"),
            ("Mpv_background", "SectionGenVideoOutput"),
            ("Mpv_background_blur_radius", "SectionGenVideoOutput"),
            ("Mpv_background_color", "SectionGenVideoOutput"),
            ("Mpv_d3d11_composition_size", "SectionGenVideoOutput"),
            ("Mpv_d3d11_feature_level", "SectionGenVideoOutput"),
            ("Mpv_d3d11_output_mode", "SectionGenVideoOutput"),
            ("Mpv_display_tags", "SectionGenVideoOutput"),
            ("Mpv_image_lut", "SectionGenVideoOutput"),
            ("Mpv_image_lut_type", "SectionGenVideoOutput"),
            ("Mpv_lut", "SectionGenVideoOutput"),
            ("Mpv_lut_type", "SectionGenVideoOutput"),
            ("Mpv_vo_direct3d_disable_texture_align", "SectionGenVideoOutput"),
            ("Mpv_vo_direct3d_exact_backbuffer", "SectionGenVideoOutput"),
            ("Mpv_vo_direct3d_force_power_of_2", "SectionGenVideoOutput"),
            ("Mpv_vo_direct3d_swap_discard", "SectionGenVideoOutput"),
            ("Mpv_vo_direct3d_texture_memory", "SectionGenVideoOutput"),
            ("Mpv_vo_mmcss_profile", "SectionGenVideoOutput"),
        ]),
        (SettingsBrowsePages.VideoScalePage,
        [
            ("ScaleAntiring", "SectionGpuScaling"),
            ("CscaleAntiring", "SectionGpuScaling"),
            ("CorrectDownscaling", "SectionGpuScaling"),
            ("Scale", "SectionGpuScaling"),
            ("DScale", "SectionGpuScaling"),
            ("Cscale", "SectionGpuScaling"),
            ("Tscale", "SectionGpuScaling"),
            ("LinearUpscaling", "SectionGpuScaling"),
            ("Dither", "SectionGpuScaling"),
            ("LinearDownscaling", "SectionGpuScaling"),
            ("SigmoidUpscaling", "SectionGpuScaling"),
            ("DitherDepth", "SectionGpuScaling"),
            ("Mpv_correct_pts", "SectionGenVideoScale"),
            ("Mpv_mf_fps", "SectionGenVideoScale"),
            ("Mpv_mf_type", "SectionGenVideoScale"),
            ("Mpv_video_scale_x", "SectionGenVideoScale"),
            ("Mpv_video_scale_y", "SectionGenVideoScale"),
        ]),
        (SettingsBrowsePages.VideoSyncPage,
        [
            ("Interpolation", "SectionVideoSync"),
            ("VideoSync", "SectionVideoSync"),
            ("VideoSyncMaxVideoChange", "SectionVideoSync"),
            ("OverrideDisplayFps", "SectionVideoSync"),
            ("Mpv_container_fps_override", "SectionGenFrameSync"),
            ("Mpv_display_fps_override", "SectionGenFrameSync"),
            ("Mpv_framedrop", "SectionGenFrameSync"),
            ("Mpv_swapchain_depth", "SectionGenFrameSync"),
            ("Mpv_video_sync_max_audio_change", "SectionGenFrameSync"),
            ("Mpv_video_sync_max_factor", "SectionGenFrameSync"),
            ("Mpv_video_timing_offset", "SectionGenFrameSync"),
        ]),
        (SettingsBrowsePages.VideoScreenshotPage,
        [
            ("ScreenshotDirectory", "SectionScreenshotLocation"),
            ("ScreenshotTemplate", "SectionScreenshotLocation"),
            ("ScreenshotFormat", "SectionScreenshotLocation"),
            ("ScreenshotJpegQuality", "SectionScreenshotQuality"),
            ("ScreenshotJpegSourceChroma", "SectionScreenshotQuality"),
            ("ScreenshotPngCompression", "SectionScreenshotQuality"),
            ("ScreenshotPngFilter", "SectionScreenshotQuality"),
            ("ScreenshotWebpQuality", "SectionScreenshotQuality"),
            ("ScreenshotWebpLossless", "SectionScreenshotQuality"),
            ("ScreenshotWebpCompression", "SectionScreenshotQuality"),
            ("ScreenshotJxlDistance", "SectionScreenshotQuality"),
            ("ScreenshotJxlEffort", "SectionScreenshotQuality"),
            ("ScreenshotAvifEncoder", "SectionScreenshotQuality"),
            ("ScreenshotHighBitDepth", "SectionScreenshotQuality"),
            ("ScreenshotTagColorspace", "SectionScreenshotQuality"),
            ("ScreenshotSw", "SectionScreenshotQuality"),
            ("Mpv_screenshot_avif_opts", "SectionGenScreenshot"),
            ("Mpv_screenshot_avif_pixfmt", "SectionGenScreenshot"),
            ("Mpv_screenshot_dir", "SectionGenScreenshot"),
            ("Mpv_vo_image_avif_encoder", "SectionGenScreenshot"),
            ("Mpv_vo_image_avif_opts", "SectionGenScreenshot"),
            ("Mpv_vo_image_avif_pixfmt", "SectionGenScreenshot"),
            ("Mpv_vo_image_format", "SectionGenScreenshot"),
            ("Mpv_vo_image_high_bit_depth", "SectionGenScreenshot"),
            ("Mpv_vo_image_jpeg_quality", "SectionGenScreenshot"),
            ("Mpv_vo_image_jpeg_source_chroma", "SectionGenScreenshot"),
            ("Mpv_vo_image_jxl_distance", "SectionGenScreenshot"),
            ("Mpv_vo_image_jxl_effort", "SectionGenScreenshot"),
            ("Mpv_vo_image_outdir", "SectionGenScreenshot"),
            ("Mpv_vo_image_png_compression", "SectionGenScreenshot"),
            ("Mpv_vo_image_png_filter", "SectionGenScreenshot"),
            ("Mpv_vo_image_tag_colorspace", "SectionGenScreenshot"),
            ("Mpv_vo_image_webp_compression", "SectionGenScreenshot"),
            ("Mpv_vo_image_webp_lossless", "SectionGenScreenshot"),
            ("Mpv_vo_image_webp_quality", "SectionGenScreenshot"),
        ]),
    ];

    [Test]
    public void Ui20VideoDetailPagesKeepEveryLiveKeyUniqueAndRouted()
    {
        var allKeys = new HashSet<string>(StringComparer.Ordinal);
        var widths = new List<int>();
        foreach (var (id, rows) in Pages)
        {
            widths.Add(rows.Length);
            Assert.That(SettingsBrowsePages.IsVideoPage(id), Is.True, id);
            Assert.That(SettingsBrowsePages.VideoPageFor(id), Is.Not.Null, id);
            Assert.That(SettingsBrowsePages.IsDetailGroup(id), Is.False, id);
            Assert.That(SettingsBrowsePages.IsSemanticPage(id), Is.False, id);
            Assert.That(SettingsBrowsePages.VideoPageOrder(id), Is.LessThan(10), id);
            foreach (var (key, section) in rows)
            {
                Assert.That(allKeys.Add(key), Is.True, $"{id}: duplicate key {key}");
                Assert.That(SettingsBrowsePages.VideoLeafFor(key), Is.Null,
                    $"{id}: {key} belongs to VideoLeaves instead of this page");
                Assert.That(SettingsBrowsePages.VideoPageForSection(section), Is.EqualTo(id),
                    $"{id}: section routing for {key} / {section}");
                Assert.That(SettingsBrowsePages.GroupOverride("video", key, section), Is.EqualTo(id),
                    $"{id}: GroupOverride for {key} / {section}");
            }
        }

        Assert.That(widths, Is.EqualTo(new[] { 26, 25, 17, 11, 35 }));
        Assert.That(allKeys.Count, Is.EqualTo(114));
    }

    [Test]
    public void Ui20VideoDetailRowsBuildOneOrdinaryPagePerStableIdAndReturnToRoot()
    {
        // IsAdvanced=true here is deliberate: every video page must coerce its
        // rows back to ordinary (no #advanced address or hidden branch).
        var rows = Pages
            .SelectMany(page => page.Rows.Select(row => new SettingsBrowseRow(
                row.Key,
                SettingsBrowsePages.GroupOverride("video", row.Key, row.Section)!,
                "视频", true)))
            .ToList();
        var pages = SettingsBrowsePages.Build(rows);

        Assert.That(pages, Has.Count.EqualTo(Pages.Length));
        Assert.That(pages.Select(page => page.Address),
            Is.EquivalentTo(Pages.Select(page => page.Id)));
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
            Assert.That(SettingsRouting.Trail("视频", page.Caption, null, false, "高级设置"),
                Is.EqualTo(new[] { "视频", page.Caption }), id);

            var history = new SettingsNavigationHistory();
            history.Visit(new("video", null, false, ""), 0);
            history.Visit(new("video", page.Address, false, ""), 0);
            Assert.That(history.Back()!.Anchor, Is.Null, id);
        }
    }
}
