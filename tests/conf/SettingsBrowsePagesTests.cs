using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

[TestFixture]
public sealed class SettingsBrowsePagesTests
{
    [TestCase("program", "program", false)]
    [TestCase("program", null, false)]
    [TestCase("program", "video", true)]
    [TestCase(null, "program", true)]
    public void OnlyAStableCategoryChangeLeavesTheCurrentPage(string? current, string? selected, bool expected)
    {
        Assert.That(SettingsBrowsePages.ChangesCategory(current, selected), Is.EqualTo(expected));
    }

    [Test]
    public void OrdinaryAndAdvancedRowsInOneSectionHaveSeparateLeaves()
    {
        var pages = SettingsBrowsePages.Build([
            new("Hwdec", "decode", "Decode", false),
            new("HwdecCodecs", "decode", "Decode", true),
            new("Speed", "playback", "Playback", false),
        ]);
        Assert.That(pages, Has.Count.EqualTo(3));
        Assert.That(pages.SelectMany(page => page.Keys), Is.EquivalentTo(new[] { "Hwdec", "HwdecCodecs", "Speed" }));
        Assert.That(SettingsBrowsePages.Find(pages, "Hwdec")!.IsAdvanced, Is.False);
        Assert.That(SettingsBrowsePages.Find(pages, "HwdecCodecs")!.IsAdvanced, Is.True);
    }

    [Test]
    public void CustomFoldersWithTheSameLabelKeepTheirOwnMembers()
    {
        var pages = SettingsBrowsePages.Build([
            new("first", "sec:one", "Same name", false),
            new("second", "sec:two", "Same name", false),
        ]);
        Assert.That(pages, Has.Count.EqualTo(2));
        Assert.That(SettingsBrowsePages.Find(pages, "first")!.Keys, Is.EqualTo(new[] { "first" }));
    }

    [Test]
    public void OpenPageSurvivesLanguageAndOrderChangesThroughItsOptionKey()
    {
        var before = SettingsBrowsePages.Build([
            new("first", "应用", "应用", false),
            new("second", "应用", "应用", false),
        ]);
        var anchor = before.Single().AnchorKey;
        var after = SettingsBrowsePages.Build([
            new("second", "Application", "Application", false),
            new("first", "Application", "Application", false),
        ]);
        Assert.That(SettingsBrowsePages.Find(after, anchor)!.Caption, Is.EqualTo("Application"));
        Assert.That(SettingsBrowsePages.Find(after, anchor)!.Keys, Is.EqualTo(new[] { "second", "first" }));
    }

    [Test]
    public void RemovedOrHiddenOptionHasNoStalePageTarget()
    {
        var pages = SettingsBrowsePages.Build([new("visible", "group", "Group", false)]);
        Assert.That(SettingsBrowsePages.Find(pages, "hidden"), Is.Null);
        Assert.That(SettingsBrowsePages.Find(pages, null), Is.Null);
        Assert.That(SettingsBrowsePages.Build([]), Is.Empty);
    }

    [Test]
    public void EverySingletonIsANavigationPageIncludingDefaultAndTechnicalGroups()
    {
        var pages = SettingsBrowsePages.Build([
            new("Speed", "playback", "Playback", false),
            new("custom", "sec:user", "My folder", false, true),
            new("technical", "advanced", "Advanced", true),
        ]);
        Assert.Multiple(() =>
        {
            Assert.That(SettingsBrowsePages.Find(pages, "Speed")!.IsDirect, Is.False);
            Assert.That(SettingsBrowsePages.Find(pages, "custom")!.IsDirect, Is.False);
            Assert.That(SettingsBrowsePages.Find(pages, "technical")!.IsDirect, Is.False);
        });
    }

    [Test]
    public void SemanticTablesOwnEveryRedesignedRowOnceAndNoPageIsASingleSwitch()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SettingsBrowsePages.PlaybackPages, Has.Length.EqualTo(7));
            Assert.That(SettingsBrowsePages.AudioPages, Has.Length.EqualTo(6));
            Assert.That(SettingsBrowsePages.SubtitlesPages, Has.Length.EqualTo(6));
            Assert.That(SettingsBrowsePages.PlaybackPages.SelectMany(page => page.Keys).Count(), Is.EqualTo(31));
            Assert.That(SettingsBrowsePages.AudioPages.SelectMany(page => page.Keys).Count(), Is.EqualTo(63));
            Assert.That(SettingsBrowsePages.SubtitlesPages.SelectMany(page => page.Keys).Count(), Is.EqualTo(91));
        });

        var ids = SettingsBrowsePages.SemanticPages.Select(page => page.Id).ToList();
        var keys = SettingsBrowsePages.SemanticPages.SelectMany(page => page.Keys).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(ids, Is.Unique);
            Assert.That(keys, Is.Unique);
            Assert.That(SettingsBrowsePages.SemanticPages.All(page => page.Keys.Length >= 2), Is.True,
                "one switch must be merged into a purpose-built detail page, not given a page of its own");
        });
    }

    [Test]
    public void PlaybackKeysAreDerivedFromItsDetailPagesInDisplayOrder()
    {
        Assert.That(SettingsBrowsePages.PlaybackKeys,
            Is.EqualTo(SettingsBrowsePages.PlaybackPages.SelectMany(page => page.Keys)));
    }

    [TestCase("playback", "Speed", "playback-controls")]
    [TestCase("playback", "Mpv_vid", "playback-tracks")]
    [TestCase("audio", "Mpv_volume", "audio-volume")]
    [TestCase("audio", "AudioDevice", "audio-output")]
    [TestCase("audio", "ActionMusicOnlineCache", "audio-online")]
    [TestCase("subtitles", "SubAuto", "subtitles-behavior")]
    [TestCase("subtitles", "SubAssOverride", "subtitles-ass")]
    [TestCase("subtitles", "Mpv_sub_speed", "subtitles-filter")]
    public void RedesignedRowsLandOnTheirPurposeBuiltDetailPage(string category, string key, string page)
    {
        Assert.That(SettingsBrowsePages.SemanticGroupFor(category, key), Is.EqualTo(page));
        Assert.That(SettingsBrowsePages.GroupOverride(category, key, null), Is.EqualTo(page));
        Assert.That(SettingsBrowsePages.IsSemanticPage(page), Is.True);
    }

    [Test]
    public void SemanticPageIdsCannotResolveAcrossAnotherCategory()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SettingsBrowsePages.SemanticGroupFor("playback", "AudioDevice"), Is.Null);
            Assert.That(SettingsBrowsePages.SemanticGroupFor("audio", "Mpv_vid"), Is.Null);
            Assert.That(SettingsBrowsePages.SemanticGroupFor("shortcuts", "Speed"), Is.Null);
            Assert.That(SettingsBrowsePages.GroupOverride("video", "Speed", null), Is.Null);
        });
    }

    [Test]
    public void EverySemanticDetailRemainsAPageEvenWhenOnlyOneRowIsApplicable()
    {
        foreach (var page in SettingsBrowsePages.SemanticPages)
        {
            var pages = SettingsBrowsePages.Build([
                new(page.Keys[0], page.Id, "title", false),
            ]);
            Assert.That(pages, Has.Count.EqualTo(1), page.Id);
            Assert.That(pages[0].IsDirect, Is.False, page.Id);
            Assert.That(pages[0].Address, Is.EqualTo(page.Id), page.Id);
        }
    }

    [TestCase("ThemeType")]
    [TestCase("BackdropType")]
    [TestCase("UiFont")]
    [TestCase("AccentColorMode")]
    [TestCase("AccentColor")]
    [TestCase("ControlBarLayout")]
    [TestCase("PlayerStyle")]
    public void AppearanceAndPlaybackControlsShareOneStablePage(string key)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("desktop", key, null), Is.EqualTo("appearance"));
        Assert.That(SettingsBrowsePages.GroupOverride("video", key, null), Is.Null);
    }

    [TestCase("ThemeType", SettingsBrowsePages.DesktopAppearancePage)]
    [TestCase("WindowPiP", SettingsBrowsePages.DesktopPipPage)]
    [TestCase("Mpv_input_touch_emulate_mouse", SettingsBrowsePages.DesktopInputPage)]
    [TestCase("Mpv_taskbar_progress", SettingsBrowsePages.DesktopSystemPage)]
    [TestCase("FileAssociationCheckList", SettingsBrowsePages.DesktopApplicationPage)]
    [TestCase("Mpv_shuffle", SettingsBrowsePages.DesktopPlaybackPage)]
    [TestCase("Mpv_cover_art_whitelist", SettingsBrowsePages.DesktopMediaPage)]
    [TestCase("Mpv_ovcopts", SettingsBrowsePages.DesktopEncodingPage)]
    [TestCase("Mpv_spirv_compiler", SettingsBrowsePages.DesktopColourGpuPage)]
    [TestCase("Mpv_load_unsafe_playlists", SettingsBrowsePages.DesktopConfigPage)]
    public void DesktopRowsLandOnTheirSemanticPage(string key, string group)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("desktop", key, null), Is.EqualTo(group));
        Assert.That(SettingsBrowsePages.DesktopPageFor(group)!.Keys, Does.Contain(key));
    }

    [Test]
    public void DesktopPageTableOwnsEveryDesktopRowExactlyOnceInDisplayOrder()
    {
        Assert.That(SettingsBrowsePages.DesktopPages, Has.Length.EqualTo(11));
        var owner = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var page in SettingsBrowsePages.DesktopPages)
        {
            Assert.That(page.Keys, Is.Not.Empty, page.Id);
            Assert.That(page.Glyph, Is.Not.Empty, page.Id);
            foreach (var key in page.Keys)
            {
                Assert.That(owner.TryAdd(key, page.Id), Is.True,
                    $"{key} appears in both {owner.GetValueOrDefault(key)} and {page.Id}");
            }
        }

        Assert.That(owner, Has.Count.EqualTo(166));
        Assert.That(SettingsBrowsePages.DesktopPageOrder(SettingsBrowsePages.DesktopAppearancePage), Is.EqualTo(0));
        Assert.That(SettingsBrowsePages.DesktopPageOrder(SettingsBrowsePages.DesktopConfigPage), Is.EqualTo(10));
        Assert.That(SettingsBrowsePages.DesktopPageOrder("custom-runtime-page"), Is.EqualTo(int.MaxValue));
    }

    [Test]
    public void ADirectDesktopPageRemainsAPageSoTheOverviewCardCanRouteToIt()
    {
        var pages = SettingsBrowsePages.Build([
            new("WindowPiP", SettingsBrowsePages.DesktopPipPage, "PiP", false),
        ]);
        Assert.That(pages, Has.Count.EqualTo(1));
        Assert.That(pages[0].IsDirect, Is.False);
        Assert.That(pages[0].Address, Is.EqualTo(SettingsBrowsePages.DesktopPipPage));
    }

    [Test]
    public void EveryDesignRowAndGeneratedMpvRowSurvivesTheGraphicalFilter()
    {
        var designed = SettingsBrowsePages.DesktopPages
            .SelectMany(page => page.Keys)
            .Concat(SettingsBrowsePages.PlaybackKeys)
            .ToList();
        Assert.That(designed, Has.Count.EqualTo(166 + 31));
        Assert.That(designed, Is.Unique);
        foreach (var key in designed)
        {
            var descriptor = SettingDescriptor.Describe(key, mpvName: null);
            Assert.That(descriptor.IsGraphical, Is.True, key);
        }

        // UI15 publishes generated rows in audio, subtitles, video, network,
        // OSD and shortcuts too. Dropping them here removes whole cards such as
        // OSD 选项 / 解复用细节 / 输入与交互 and leaves audio detail pages short.
        var generated = new[]
        {
            "Mpv_volume", "Mpv_osd_bar", "Mpv_demuxer", "Mpv_input_builtin_bindings",
            "Mpv_allow_delayed_peak_detect", "Mpv_sub_filter_regex", "Mpv_vo",
        };
        Assert.That(generated, Is.Unique);
        foreach (var key in generated)
        {
            var descriptor = SettingDescriptor.Describe(key, mpvName: null);
            Assert.That(descriptor.IsGraphical, Is.True, key);
        }
    }

    [TestCase("HttpProxy", "connection")]
    [TestCase("NetworkTimeout", "connection")]
    [TestCase("Mpv_curl_http_version", "connection")]
    [TestCase("Mpv_tls_ca_file", "http")]
    [TestCase("Mpv_cookies", "http")]
    [TestCase("PrefetchPlaylist", "cache")]
    [TestCase("DemuxerMaxBytes", "cache")]
    [TestCase("Mpv_demuxer_seekable_cache", "cache")]
    [TestCase("Mpv_stream_buffer_size", "cache")]
    [TestCase("Mpv_hls_bitrate", "stream")]
    [TestCase("Mpv_rtsp_transport", "stream")]
    public void NetworkOptionsGroupByPurpose(string key, string group)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("network", key, null), Is.EqualTo(group));
    }

    [TestCase("Mpv_demuxer_backward_playback_step", "SectionGenStreamCache", "cache")]
    [TestCase("Mpv_demuxer_termination_timeout", "SectionGenStreamCache", "cache")]
    [TestCase("Mpv_stream_dump", "SectionGenStreamNetwork", "stream")]
    [TestCase("Mpv_ytdl", "SectionGenStreamNetwork", "stream")]
    [TestCase("Mpv_demuxer", "SectionGenStreamDemuxer", "demuxer")]
    [TestCase("Mpv_demuxer_rawvideo_fps", "SectionGenStreamDemuxer", "demuxer")]
    public void GeneratedNetworkRowsUseTheSamePurposeCardAsTheirSection(string key, string section, string group)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("network", key, section), Is.EqualTo(group));
    }

    [Test]
    public void ConditionalRowsKeepStablePageMembershipWithoutEmptyPages()
    {
        var pages = SettingsBrowsePages.Build([
            new("AccentColorMode", "appearance", "Appearance", false),
            new("AccentColor", "appearance", "Appearance", false, IsApplicable: false),
            new("NotApplicable", "empty", "Empty", false, IsApplicable: false),
        ]);
        Assert.That(pages, Has.Count.EqualTo(1));
        Assert.That(pages.Single().Keys, Does.Contain("AccentColor"));
        Assert.That(SettingsBrowsePages.Find(pages, "AccentColorMode")!.IsDirect, Is.False);
    }

    // ---------- the video category's pages ----------

    [TestCase("VsrAutoEnabled", "nvidia-enhanced")]
    [TestCase("HdrAutoMode", "nvidia-enhanced")]
    [TestCase("HdrAutoLog", "nvidia-enhanced")]
    [TestCase("NvidiaEnhanceStatus", "nvidia-enhanced")]
    [TestCase("ActionDlss5Preview", "dlss5")]
    [TestCase("NvidiaDlss5Status", "dlss5")]
    [TestCase("ActionDlss5Strength", "dlss5")]
    [TestCase("ActionDlss5Rate", "dlss5")]
    [TestCase("GlslShaders", "filters-shaders")]
    [TestCase("Deband", "filters-shaders")]
    [TestCase("PictureSharpen", "filters-shaders")]
    [TestCase("Deinterlace", "filters-shaders")]
    [TestCase("Mpv_lavfi_complex", "filters-shaders")]
    [TestCase("GlslShaderOpts", "shader-settings")]
    [TestCase("GlslShadersAppend", "shader-settings")]
    [TestCase("GpuShaderCache", "shader-settings")]
    [TestCase("GpuShaderCacheDir", "shader-settings")]
    [TestCase("InterpStatus", "interpolation")]
    [TestCase("InterpModel", "interpolation")]
    public void EachVideoLeafOwnsItsRows(string key, string group)
    {
        // The page this row belongs to. The rows used to share one leaf; the
        // page then read as a list of unrelated switches, and the split is what
        // gives NVIDIA 增强, DLSS 5, 滤镜与着色器, 着色器设置 and 补帧 their own
        // pages.
        Assert.That(SettingsBrowsePages.GroupOverride("video", key, null), Is.EqualTo(group));
    }

    [TestCase("Hwdec", "SectionVideoDecode", "video-decode")]
    [TestCase("Mpv_video_crop", "SectionVideoGeometry", "video-image")]
    [TestCase("Scale", "SectionGpuScaling", "video-scale")]
    [TestCase("Deband", "SectionGpuScaling", "filters-shaders")]
    [TestCase("Icc3dlutSize", "SectionColorManagement", "video-hdr")]
    [TestCase("D3d11OutputCsp", "SectionGenColourManagement", "video-hdr")]
    [TestCase("Mpv_vo", "SectionGenVideoOutput", "video-output")]
    [TestCase("ScreenshotDirectory", "SectionScreenshotLocation", "video-screenshot")]
    public void RowsWithoutALeafLandOnThePageTheirSectionBelongsTo(
        string key, string sectionId, string page)
    {
        // The previous projection grouped most of these under one "画面" caption,
        // which is how 200 rows ended up on a handful of pages while the rest of
        // the category hid behind 高级设置.
        Assert.That(SettingsBrowsePages.GroupOverride("video", key, sectionId), Is.EqualTo(page));
    }

    [Test]
    public void EveryVideoPageCollectsAtLeastOneSection()
    {
        Assert.That(SettingsBrowsePages.VideoPages, Has.Length.EqualTo(12));
        foreach (var page in SettingsBrowsePages.VideoPages)
        {
            Assert.That(page.Sections, Is.Not.Empty, page.Id);
        }
    }

    [Test]
    public void VideoPageGlyphsNameTheirOwnSubject()
    {
        // Measured against Microsoft's Segoe MDL2 table: E7C1 is Flag, E701 is
        // Wi-Fi, E964 is SmartcardVirtual, E9D2 is AreaChart, E8B2 is Movies
        // and E8B5 is Import. The previous table borrowed those from the section
        // folders, so "decode" was a flag and "HDR" was Wi-Fi. The six overview
        // glyphs are pinned here so a future section rename cannot bring the
        // folder glyphs back.
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SettingsBrowsePages.VideoDecodePage] = "\uE8B2",
            [SettingsBrowsePages.VideoOutputPage] = "\uE7F4",
            [SettingsBrowsePages.VideoImagePage] = "\uE8B9",
            [SettingsBrowsePages.VideoScalePage] = "\uE71E",
            [SettingsBrowsePages.VideoHdrPage] = "\uE706",
            [SettingsBrowsePages.VideoFiltersShadersGroup] = "\uE71C",
            [SettingsBrowsePages.VideoNvidiaGroup] = "\uE7FC",
            [SettingsBrowsePages.VideoInterpolationGroup] = "\uE8B1",
            [SettingsBrowsePages.VideoSyncPage] = "\uE895",
            [SettingsBrowsePages.VideoScreenshotPage] = "\uE722",
            [SettingsBrowsePages.VideoShaderSettingsGroup] = "\uE943",
            [SettingsBrowsePages.VideoDlss5Group] = "\uE7FC",
        };

        foreach (var page in SettingsBrowsePages.VideoPages)
        {
            Assert.That(page.Glyph, Is.EqualTo(expected[page.Id]), page.Id);
        }

        var distinctOverview = SettingsBrowsePages.VideoPages
            .Where(page => !page.DetailOnly)
            .Select(page => page.Glyph)
            .ToHashSet(StringComparer.Ordinal);
        Assert.That(distinctOverview.Count, Is.EqualTo(10),
            "the ten overview entries must not share an icon");
    }

    [Test]
    public void ASharedTechnicalSectionResolvesDeterministically()
    {
        // 着色器设置 shares SectionGpuShaders with 滤镜与着色器 because both pages
        // are about the same mpv section; the rows decide, not the section. A
        // section-only lookup has to stay deterministic anyway, because that is
        // what an unmapped row falls back to.
        Assert.Multiple(() =>
        {
            Assert.That(SettingsBrowsePages.VideoPageForSection("SectionGpuShaders"),
                Is.EqualTo(SettingsBrowsePages.VideoFiltersShadersGroup));
            Assert.That(SettingsBrowsePages.GroupOverride("video", "GlslShaderOpts", "SectionGpuShaders"),
                Is.EqualTo(SettingsBrowsePages.VideoShaderSettingsGroup));
            Assert.That(SettingsBrowsePages.GroupOverride("video", "GlslShaders", "SectionGpuShaders"),
                Is.EqualTo(SettingsBrowsePages.VideoFiltersShadersGroup));
            Assert.That(SettingsBrowsePages.VideoPageForSection("SectionNotAVideoSection"), Is.Null);
        });
    }

    [Test]
    public void NoVideoLeafKeyIsOwnedByTwoLeaves()
    {
        var owner = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (group, keys) in SettingsBrowsePages.VideoLeaves)
        {
            foreach (var key in keys)
            {
                Assert.That(owner.TryAdd(key, group), Is.True,
                    $"{key} appears in both {owner.GetValueOrDefault(key)} and {group}");
            }
        }

        Assert.That(owner, Is.Not.Empty);
    }

    [Test]
    public void OnlyDetailLeavesAreReachedFromAnotherPageInsteadOfTheOverview()
    {
        Assert.That(SettingsBrowsePages.IsDetailGroup(SettingsBrowsePages.VideoDlss5Group), Is.True);
        Assert.That(SettingsBrowsePages.IsDetailGroup(SettingsBrowsePages.VideoShaderSettingsGroup), Is.True);
        Assert.That(SettingsBrowsePages.IsDetailGroup(SettingsBrowsePages.VideoNvidiaGroup), Is.False);
        Assert.That(SettingsBrowsePages.IsDetailGroup(SettingsBrowsePages.VideoFiltersShadersGroup), Is.False);
        Assert.That(SettingsBrowsePages.IsDetailGroup(SettingsBrowsePages.VideoInterpolationGroup), Is.False);
        Assert.That(SettingsBrowsePages.IsDetailGroup(SettingsBrowsePages.VideoDecodePage), Is.False);
    }

    [Test]
    public void ALeafStaysOnePageEvenWhenItsShaderHalfIsAdvanced()
    {
        // The shader rows carry AdvancedSection because their section is a
        // technical one. Splitting a leaf on that flag is what made a page into a
        // card plus a hidden advanced page; the leaf is one ordinary page and the
        // flag only decides the row grouping inside it.
        var pages = SettingsBrowsePages.Build([
            new("GlslShadersAppend", SettingsBrowsePages.VideoShaderSettingsGroup,
                "Shader settings", false),
            // KeepPage: this leaf is one page even when it happens to hold one
            // row; only an ordinary single-row section renders in place.
            new("GlslShaders", SettingsBrowsePages.VideoFiltersShadersGroup,
                "Filters & shaders", true, KeepPage: true),
            new("Hwdec", "decode", "Decode", false),
        ]);

        var leaf = SettingsBrowsePages.Find(pages, "GlslShaders");
        Assert.Multiple(() =>
        {
            Assert.That(leaf, Is.Not.Null);
            Assert.That(leaf!.IsAdvanced, Is.False);
            Assert.That(leaf.IsDirect, Is.False);
            Assert.That(leaf.Keys, Is.EquivalentTo(new[] { "GlslShaders" }));
        });
    }

    [Test]
    public void TechnicalVideoRowsNeverProduceAnAdvancedBranch()
    {
        // 高级设置 on 视频 was the bucket the technical sections fell into. The
        // pages collect them instead, so a video row marked AdvancedSection must
        // still land on an ordinary page.
        var pages = SettingsBrowsePages.Build([
            new("Scale", SettingsBrowsePages.VideoScalePage, "Scaling", true),
            new("Mpv_video_scale_x", SettingsBrowsePages.VideoScalePage, "Scaling", false),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(pages, Has.Count.EqualTo(1));
            Assert.That(pages[0].IsAdvanced, Is.False);
            Assert.That(pages[0].Address, Is.EqualTo(SettingsBrowsePages.VideoScalePage));
        });
    }

    [Test]
    public void APageIsFoundByItsGroupAddressNotOnlyByItsFirstRow()
    {
        // Navigation rows carry the group id, the history stores the address, and
        // the search index can still hold a row key; all three must resolve.
        var pages = SettingsBrowsePages.Build([
            new("VsrAutoEnabled", SettingsBrowsePages.VideoNvidiaGroup, "NVIDIA", false),
            new("HdrAutoMode", SettingsBrowsePages.VideoNvidiaGroup, "NVIDIA", false),
        ]);

        Assert.That(SettingsBrowsePages.Find(pages, "nvidia-enhanced"), Is.SameAs(pages[0]));
        Assert.That(SettingsBrowsePages.Find(pages, "HdrAutoMode"), Is.SameAs(pages[0]));
        Assert.That(SettingsBrowsePages.Find(pages, "no-such-page"), Is.Null);
    }

    [TestCase(SettingsBrowsePages.DesktopWindowPage, 29)]
    [TestCase(SettingsBrowsePages.DesktopMediaPage, 30)]
    public void Ui16DenseDesktopPagesKeepTheirStableAddressAndRowCount(string pageId, int expectedCount)
    {
        var page = SettingsBrowsePages.DesktopPageFor(pageId);
        Assert.That(page, Is.Not.Null, pageId);
        Assert.That(SettingsBrowsePages.IsDesktopPage(pageId), Is.True, pageId);
        Assert.That(page!.Keys, Has.Length.EqualTo(expectedCount), pageId);
        Assert.That(page.Keys.Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(expectedCount), pageId);
        Assert.That(SettingsBrowsePages.DesktopPageOrder(pageId), Is.LessThan(11), pageId);
    }

    [TestCase(SettingsBrowsePages.VideoImagePage)]
    [TestCase(SettingsBrowsePages.VideoHdrPage)]
    public void Ui16DenseVideoPagesRemainOrdinaryOverviewPages(string pageId)
    {
        var page = SettingsBrowsePages.VideoPageFor(pageId);
        Assert.That(page, Is.Not.Null, pageId);
        Assert.That(page!.DetailOnly, Is.False, pageId);
        Assert.That(SettingsBrowsePages.IsVideoPage(pageId), Is.True, pageId);
        Assert.That(SettingsBrowsePages.IsDetailGroup(pageId), Is.False, pageId);
        Assert.That(SettingsBrowsePages.VideoPageOrder(pageId), Is.LessThan(10), pageId);
        Assert.That(SettingsBrowsePages.VideoPageForSection(page.Sections[0]), Is.EqualTo(pageId), pageId);
    }
}
