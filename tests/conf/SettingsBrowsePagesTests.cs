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
    public void ADefaultSingletonRendersDirectlyButAUserFolderKeepsItsPage()
    {
        var pages = SettingsBrowsePages.Build([
            new("Speed", "playback", "Playback", false),
            new("custom", "sec:user", "My folder", false, true),
            new("technical", "advanced", "Advanced", true),
        ]);
        Assert.That(SettingsBrowsePages.Find(pages, "Speed")!.IsDirect, Is.True);
        Assert.That(SettingsBrowsePages.Find(pages, "custom")!.IsDirect, Is.False);
        Assert.That(SettingsBrowsePages.Find(pages, "technical")!.IsDirect, Is.True);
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

    // ---------- the 滤镜与着色器 leaf ----------

    [TestCase("VsrAutoEnabled")]
    [TestCase("HdrAutoMode")]
    [TestCase("HdrAutoLog")]
    [TestCase("NvidiaEnhanceStatus")]
    [TestCase("GlslShaders")]
    [TestCase("GlslShadersAppend")]
    [TestCase("GlslShaderOpts")]
    [TestCase("GpuShaderCache")]
    [TestCase("GpuShaderCacheDir")]
    public void TheRtxRowsAndTheShaderChainShareOneBrowseGroup(string key)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("video", key, null),
            Is.EqualTo(SettingsBrowsePages.VideoFiltersShadersGroup));
    }

    [TestCase("Hwdec")]
    [TestCase("Mpv_video_crop")]
    [TestCase("Deinterlace")]
    [TestCase("Scale")]
    public void NeighbouringVideoRowsKeepTheirOwnPages(string key)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("video", key, null), Is.Null);
    }

    [Test]
    public void OneLeafHoldsTheNvidiaGroupAndTheShaderGroupEvenWhenTheShaderHalfIsAdvanced()
    {
        // The shader rows carry AdvancedSection because their section is a
        // technical one. Splitting the leaf on that flag is what made the page
        // into a card plus a hidden advanced page; the leaf is one ordinary page
        // and the flag only decides the row grouping inside it.
        var pages = SettingsBrowsePages.Build([
            new("NvidiaEnhanceStatus", SettingsBrowsePages.VideoFiltersShadersGroup,
                "Filters & shaders", false),
            new("VsrAutoEnabled", SettingsBrowsePages.VideoFiltersShadersGroup,
                "Filters & shaders", false),
            new("GlslShaders", SettingsBrowsePages.VideoFiltersShadersGroup,
                "Filters & shaders", true),
            new("Hwdec", "decode", "Decode", false),
        ]);

        var leaf = SettingsBrowsePages.Find(pages, "NvidiaEnhanceStatus");
        Assert.Multiple(() =>
        {
            Assert.That(leaf, Is.Not.Null);
            Assert.That(leaf!.IsAdvanced, Is.False);
            Assert.That(leaf.IsDirect, Is.False);
            Assert.That(leaf.Keys, Is.EquivalentTo(new[]
            {
                "NvidiaEnhanceStatus", "VsrAutoEnabled", "GlslShaders",
            }));
        });
    }

    [Test]
    public void TheLeafStaysOnePageWhicheverRowTheUserPutsFirst()
    {
        // A layout drag reorders rows; the page must still be one page and still
        // be found by any of its members, because the status timer asks whether
        // the displayed page carries the status row.
        var pages = SettingsBrowsePages.Build([
            new("GlslShaders", SettingsBrowsePages.VideoFiltersShadersGroup, "Filters & shaders", true),
            new("NvidiaEnhanceStatus", SettingsBrowsePages.VideoFiltersShadersGroup, "Filters & shaders", false),
            new("VsrAutoEnabled", SettingsBrowsePages.VideoFiltersShadersGroup, "Filters & shaders", false),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(pages, Has.Count.EqualTo(1));
            Assert.That(pages[0].Keys, Does.Contain("NvidiaEnhanceStatus"));
            Assert.That(SettingsBrowsePages.Find(pages, "GlslShaders"), Is.SameAs(pages[0]));
            Assert.That(SettingsBrowsePages.Find(pages, "VsrAutoEnabled"), Is.SameAs(pages[0]));
        });
    }
}
