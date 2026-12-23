using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// The route rules behind the designed pages, asserted without a window.
///
/// <para>These exist because the measured defect was a resolution failure, not a
/// drawing failure: the DLSS 5 row carried the string `dlss5`, no page was found
/// under it, and the page fell through to the category overview. Every assertion
/// here is a statement about which page a name resolves to, which is exactly the
/// part a static checker cannot see and a UI test can only observe one click at a
/// time.</para>
/// </summary>
[TestFixture]
public sealed class SettingsRoutingTests
{
    private static List<SettingsBrowsePage> Pages() => SettingsBrowsePages.Build([
        new("VsrAutoEnabled", SettingsBrowsePages.VideoNvidiaGroup, "NVIDIA", true),
        new("HdrAutoMode", SettingsBrowsePages.VideoNvidiaGroup, "NVIDIA", false),
        new("ActionDlss5Preview", SettingsBrowsePages.VideoDlss5Group, "DLSS 5", true),
        new("NvidiaDlss5Status", SettingsBrowsePages.VideoDlss5Group, "DLSS 5", false),
        new("GlslShaders", SettingsBrowsePages.VideoFiltersShadersGroup, "Filters", true),
        new("GlslShaderOpts", SettingsBrowsePages.VideoShaderSettingsGroup, "Shader settings", true),
        new("Hwdec", SettingsBrowsePages.VideoDecodePage, "Decode", false),
    ]);

    [Test]
    public void ADesignRowTagResolvesToItsPage()
    {
        var pages = Pages();

        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoNvidiaGroup), Is.Not.Null);
            Assert.That(SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoDlss5Group)!.Keys,
                Does.Contain("ActionDlss5Preview"));
            Assert.That(SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoShaderSettingsGroup)!.Keys,
                Does.Contain("GlslShaderOpts"));
        });
    }

    [Test]
    public void AnUnknownTagResolvesToNothingInsteadOfTheOverview()
    {
        // The page treats "no page" as "stay here". The defect was that it
        // treated it as "go to the category root", which is how one click on the
        // DLSS 5 row undid two levels of navigation.
        Assert.That(SettingsRouting.PageFor(Pages(), "dlss5-old-tag"), Is.Null);
        Assert.That(SettingsRouting.PageFor(Pages(), null), Is.Null);
        Assert.That(SettingsRouting.PageFor(Pages(), string.Empty), Is.Null);
    }

    [Test]
    public void ADetailPageNamesItsParent()
    {
        var pages = Pages();
        var dlss = SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoDlss5Group);
        var shaders = SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoShaderSettingsGroup);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.ParentOf(pages, dlss)!.Address,
                Is.EqualTo(SettingsBrowsePages.VideoNvidiaGroup));
            Assert.That(SettingsRouting.ParentOf(pages, shaders)!.Address,
                Is.EqualTo(SettingsBrowsePages.VideoFiltersShadersGroup));
            Assert.That(SettingsRouting.ParentOf(pages, SettingsRouting.PageFor(pages, "Hwdec")), Is.Null);
        });
    }

    [Test]
    public void DrillDownAndBackWalkTheSameRoute()
    {
        // NVIDIA → DLSS 5 → parent → back is one sequence; the history is what
        // the back button and Alt+Left both consume.
        var pages = Pages();
        var nvidia = SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoNvidiaGroup)!;
        var dlss = SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoDlss5Group)!;
        var history = new SettingsNavigationHistory();

        history.Visit(new("video", null, false, ""), 0);
        history.Visit(new("video", nvidia.Address, false, ""), 0);
        history.Visit(new("video", dlss.Address, false, ""), 0);

        Assert.That(history.Back()!.Anchor, Is.EqualTo(nvidia.Address),
            "one back step from DLSS 5 lands on NVIDIA 增强, not on the category");
        Assert.That(history.Back()!.Anchor, Is.Null,
            "the second back step lands on the category overview");
        Assert.That(history.CanGoBack, Is.False);
    }

    [Test]
    public void TheBreadcrumbOnADetailPageOffersOneLevelUp()
    {
        var pages = Pages();
        var dlss = SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoDlss5Group);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.BreadcrumbTarget(dlss, false, 0), Is.EqualTo(SettingsBreadcrumbTarget.Root));
            Assert.That(SettingsRouting.BreadcrumbTarget(dlss, false, 1), Is.EqualTo(SettingsBreadcrumbTarget.Parent));
            Assert.That(SettingsRouting.BreadcrumbTarget(dlss, false, 2), Is.EqualTo(SettingsBreadcrumbTarget.None));
        });
    }

    [Test]
    public void TheBreadcrumbOnAnOrdinaryLeafIsInertBelowTheCategory()
    {
        var pages = Pages();
        var decode = SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoDecodePage);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.BreadcrumbTarget(decode, false, 0), Is.EqualTo(SettingsBreadcrumbTarget.Root));
            Assert.That(SettingsRouting.BreadcrumbTarget(decode, false, 1), Is.EqualTo(SettingsBreadcrumbTarget.None),
                "re-entering the page that is already open would push a duplicate back step");
        });
    }

    [Test]
    public void TheBreadcrumbInTheAdvancedBranchReturnsToTheCategories()
    {
        var advanced = new SettingsBrowsePage("Advanced cache", true, ["CacheEnabled"]);
        Assert.That(SettingsRouting.BreadcrumbTarget(advanced, true, 1), Is.EqualTo(SettingsBreadcrumbTarget.Root));
    }

    [Test]
    public void DesktopDetailCardsResolveToTheirStablePagesAndBackToTheCategory()
    {
        var rows = SettingsBrowsePages.DesktopPages
            .SelectMany(page => page.Keys.Select(key => new SettingsBrowseRow(key, page.Id, page.Id, false)))
            .ToList();
        var pages = SettingsBrowsePages.Build(rows);

        Assert.That(pages, Has.Count.EqualTo(SettingsBrowsePages.DesktopPages.Length));
        foreach (var page in SettingsBrowsePages.DesktopPages)
        {
            var resolved = SettingsRouting.PageFor(pages, page.Id);
            Assert.That(resolved, Is.Not.Null, page.Id);
            Assert.That(resolved!.Address, Is.EqualTo(page.Id));
            Assert.That(resolved.Keys, Is.EquivalentTo(page.Keys));
            Assert.That(resolved.IsDirect, Is.False, page.Id);
        }

        var window = SettingsRouting.PageFor(pages, SettingsBrowsePages.DesktopWindowPage)!;
        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.ParentOf(pages, window), Is.Null);
            Assert.That(SettingsRouting.BreadcrumbTarget(window, false, 0), Is.EqualTo(SettingsBreadcrumbTarget.Root));
            Assert.That(SettingsRouting.BreadcrumbTarget(window, false, 1), Is.EqualTo(SettingsBreadcrumbTarget.None));
            Assert.That(SettingsRouting.Trail("桌面", "窗口与全屏", null, false, "高级设置"),
                Is.EqualTo(new[] { "桌面", "窗口与全屏" }));
        });
    }

    [Test]
    public void TheTrailNamesTheParentOfADetailPage()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.Trail("视频", "DLSS 5", "NVIDIA 增强", false, "高级设置"),
                Is.EqualTo(new[] { "视频", "NVIDIA 增强", "DLSS 5" }));
            Assert.That(SettingsRouting.Trail("视频", "解码", null, false, "高级设置"),
                Is.EqualTo(new[] { "视频", "解码" }));
            Assert.That(SettingsRouting.Trail("视频", null, null, false, "高级设置"),
                Is.EqualTo(new[] { "视频" }));
            Assert.That(SettingsRouting.Trail("视频", "缓存", null, true, "高级设置"),
                Is.EqualTo(new[] { "视频", "高级设置", "缓存" }));
        });
    }

    [Test]
    public void EveryPlaybackAudioAndSubtitleDetailRoundTripsToItsCategoryRoot()
    {
        var rows = SettingsBrowsePages.SemanticPages
            .SelectMany(page => page.Keys.Select(key => new SettingsBrowseRow(key, page.Id, page.Id, false)))
            .ToList();
        var pages = SettingsBrowsePages.Build(rows);

        Assert.That(pages, Has.Count.EqualTo(SettingsBrowsePages.SemanticPages.Length));
        foreach (var definition in SettingsBrowsePages.SemanticPages)
        {
            var resolved = SettingsRouting.PageFor(pages, definition.Id);
            Assert.That(resolved, Is.Not.Null, definition.Id);
            Assert.Multiple(() =>
            {
                Assert.That(resolved!.Address, Is.EqualTo(definition.Id));
                Assert.That(resolved.Keys, Is.EqualTo(definition.Keys));
                Assert.That(resolved.IsDirect, Is.False);
                Assert.That(resolved.IsAdvanced, Is.False);
                Assert.That(SettingsRouting.ParentOf(pages, resolved), Is.Null);
                Assert.That(SettingsRouting.BreadcrumbTarget(resolved, false, 0),
                    Is.EqualTo(SettingsBreadcrumbTarget.Root));
                Assert.That(SettingsRouting.BreadcrumbTarget(resolved, false, 1),
                    Is.EqualTo(SettingsBreadcrumbTarget.None));
                Assert.That(SettingsRouting.Trail("category", definition.Id, null, false, "advanced"),
                    Is.EqualTo(new[] { "category", definition.Id }));
            });

            var history = new SettingsNavigationHistory();
            history.Visit(new("category", null, false, ""), 0);
            history.Visit(new("category", resolved.Address, false, ""), 0);
            Assert.That(history.Back()!.Anchor, Is.Null, definition.Id);
        }
    }

    [TestCase("PictureBrightness", "SectionVideoImage", "video-image")]
    [TestCase("Mpv_deinterlace_field_parity", "SectionGenVideoProcess", "video-image")]
    [TestCase("VideoZoom", "SectionVideoGeometry", "video-image")]
    [TestCase("Mpv_keepaspect", "SectionGenGeometry", "video-image")]
    [TestCase("BackgroundTileSize", "SectionGpuBackground", "video-image")]
    [TestCase("Mpv_gamma_factor", "SectionGenColourHdr", "video-hdr")]
    [TestCase("IccProfileAuto", "SectionColorManagement", "video-hdr")]
    [TestCase("D3d11OutputCsp", "SectionGenColourManagement", "video-hdr")]
    [TestCase("ToneMapping", "SectionToneMapping", "video-hdr")]
    [TestCase("TargetPrim", "SectionTargetColorspace", "video-hdr")]
    public void EveryUi16VideoSectionStillRoutesToItsExistingPage(string key, string section, string pageId)
    {
        Assert.That(SettingsBrowsePages.GroupOverride("video", key, section), Is.EqualTo(pageId));
    }

    [Test]
    public void Ui16VideoDetailPagesRoundTripThroughTheirStableAddresses()
    {
        var routes = new (string PageId, string Section, string Key)[]
        {
            (SettingsBrowsePages.VideoImagePage, "SectionVideoImage", "PictureBrightness"),
            (SettingsBrowsePages.VideoImagePage, "SectionGenVideoProcess", "Mpv_deinterlace_field_parity"),
            (SettingsBrowsePages.VideoImagePage, "SectionVideoGeometry", "VideoZoom"),
            (SettingsBrowsePages.VideoImagePage, "SectionGenGeometry", "Mpv_keepaspect"),
            (SettingsBrowsePages.VideoImagePage, "SectionGpuBackground", "BackgroundTileSize"),
            (SettingsBrowsePages.VideoHdrPage, "SectionGenColourHdr", "Mpv_gamma_factor"),
            (SettingsBrowsePages.VideoHdrPage, "SectionColorManagement", "IccProfileAuto"),
            (SettingsBrowsePages.VideoHdrPage, "SectionGenColourManagement", "D3d11OutputCsp"),
            (SettingsBrowsePages.VideoHdrPage, "SectionToneMapping", "ToneMapping"),
            (SettingsBrowsePages.VideoHdrPage, "SectionTargetColorspace", "TargetPrim"),
        };
        var rows = new List<SettingsBrowseRow>();
        foreach (var (pageId, section, key) in routes)
        {
            Assert.That(SettingsBrowsePages.GroupOverride("video", key, section), Is.EqualTo(pageId), key);
            rows.Add(new SettingsBrowseRow(key, pageId, "Video", false));
        }

        var pages = SettingsBrowsePages.Build(rows);
        foreach (var group in routes.GroupBy(route => route.PageId))
        {
            var page = SettingsRouting.PageFor(pages, group.Key);
            Assert.That(page, Is.Not.Null, group.Key);
            Assert.Multiple(() =>
            {
                Assert.That(page!.Address, Is.EqualTo(group.Key));
                Assert.That(page.Keys, Is.EquivalentTo(group.Select(route => route.Key)));
                Assert.That(page.IsDirect, Is.False, group.Key);
                Assert.That(page.IsAdvanced, Is.False, group.Key);
                Assert.That(SettingsRouting.ParentOf(pages, page), Is.Null, group.Key);
                Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 0), Is.EqualTo(SettingsBreadcrumbTarget.Root));
                Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 1), Is.EqualTo(SettingsBreadcrumbTarget.None));
            });

            var history = new SettingsNavigationHistory();
            history.Visit(new("video", null, false, ""), 0);
            history.Visit(new("video", page!.Address, false, ""), 0);
            Assert.That(history.Back()!.Anchor, Is.Null, group.Key);
        }
    }
}
