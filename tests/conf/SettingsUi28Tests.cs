using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI28 top-level regrouping: eleven projected classes over the existing
/// stable detail pages, with old routes and sidebar customizations readable.
/// These tests are pure and never touch the user's configuration.
/// </summary>
[TestFixture]
public sealed class SettingsUi28Tests
{
    [Test]
    public void TopClassesAreExactlyElevenInApprovedOrder()
    {
        Assert.That(SettingsTopNavigation.CategoryOrder, Is.EqualTo(new[]
        {
            "general", "appearance", "playback", "video", "audio", "subtitles",
            "music", "network", "shortcuts-actions", "components", "about",
        }));
        Assert.That(SettingsTopNavigation.CategoryOrder, Is.Unique);
        Assert.Multiple(() =>
        {
            foreach (var key in SettingsTopNavigation.CategoryOrder)
            {
                Assert.That(SettingsTopNavigation.IsTopCategory(key), Is.True, key);
                Assert.That(SettingsTopNavigation.GlyphFor(key), Is.Not.Empty, key);
            }
        });
    }

    [Test]
    public void RootCardTableHasFiftyFiveSemanticCardsAndNoDetailOnlyLeaks()
    {
        var roots = SettingsTopNavigation.Pages.Where(page => !page.DetailOnly).ToList();
        Assert.That(roots, Has.Count.EqualTo(55));
        var counts = SettingsTopNavigation.CategoryOrder.ToDictionary(
            key => key, key => roots.Count(page => page.CategoryKey == key));
        Assert.That(counts, Is.EqualTo(new Dictionary<string, int>
        {
            ["general"] = 6, ["appearance"] = 5, ["playback"] = 7, ["video"] = 11,
            ["audio"] = 6, ["subtitles"] = 6, ["music"] = 3, ["network"] = 5,
            ["shortcuts-actions"] = 4, ["components"] = 1, ["about"] = 1,
        }));
        Assert.That(counts.Values.Sum(), Is.EqualTo(roots.Count));
        var details = SettingsTopNavigation.Pages.Where(page => page.DetailOnly).Select(page => page.Id).ToList();
        Assert.That(details, Is.EquivalentTo(new[] { "shader-settings", "dlss5" }));
        Assert.That(SettingsTopNavigation.Pages.Select(page => page.Id), Is.Unique);
        foreach (var detail in details)
        {
            Assert.That(SettingsTopNavigation.CategoryForPage(detail), Is.EqualTo("video"), detail);
        }
    }

    [Test]
    public void PageFootersOnlyLinkToExistingSiblingOrCrossCategoryPages()
    {
        var roots = SettingsTopNavigation.Pages.Where(page => !page.DetailOnly).Select(page => page.Id).ToArray();
        foreach (var page in SettingsTopNavigation.Pages)
        {
            var targets = SettingsTopNavigation.RelatedPagesFor(page.Id);
            Assert.That(targets, Has.Length.InRange(1, 3), page.Id);
            Assert.That(targets, Is.Unique, page.Id);
            Assert.That(targets, Has.None.EqualTo(page.Id), page.Id);
            Assert.That(targets, Is.SubsetOf(roots), page.Id);
        }
        Assert.That(SettingsTopNavigation.RelatedPagesFor("folder:custom"), Is.Empty);
        Assert.That(SettingsTopNavigation.RelatedPagesFor("osd-text"),
            Is.EqualTo(SettingsTopNavigation.RelatedPagesFor("osd-behavior")));
    }

    [TestCase("desktop", "TestSignal", "SectionProgramTesting", "general", "tools-diagnostics")]
    [TestCase("desktop", "ControlBarLayout", "SectionPlayerAppearance", "appearance", "control-bar")]
    [TestCase("playback", "ResumePlayback", null, "playback", "playback-storage")]
    [TestCase("audio", "AudioDelay", null, "audio", "audio-sync")]
    [TestCase("audio", "AudioChannels", null, "audio", "audio-channels")]
    [TestCase("subtitles", "SubDelay", null, "subtitles", "subtitles-filter")]
    [TestCase("video", "Mpv_vo_image_format", "SectionGenScreenshot", "video", "video-output")]
    [TestCase("video", "ActionDlss5Reprobe", "SectionVideoFilters", "components", "SectionComponents")]
    [TestCase("desktop", "CheckForUpdates", null, "about", "about-update")]
    [TestCase("desktop", "MusicLibraryFolders", null, "general", "music-library")]
    [TestCase("desktop", "VideoLibraryFolders", null, "general", "music-library")]
    [TestCase("desktop", "CurrentLanguage", null, "general", "general-application")]
    [TestCase("desktop", "Mpv_corner_rounding", "SectionGenGpuBackend", "video", "video-output")]
    [TestCase("desktop", "Mpv_oac", "SectionGenGeneralEncoding", "video", "desktop-encoding")]
    [TestCase("desktop", "Mpv_chapter_merge_threshold", "SectionGenGeneralChapters", "playback", "desktop-media")]
    [TestCase("desktop", "Mpv_pause", "SectionGenPlaybackBehavior", "playback", "playback-controls")]
    [TestCase("desktop", "InputIme", "SectionProgramConfig", "shortcuts-actions", "desktop-input")]
    [TestCase("desktop", "Mpv_drag_and_drop", "SectionGenGeneralDesktop", "general", "desktop-system")]
    [TestCase("desktop", "ThemeType", "SectionPlayerAppearance", "appearance", "appearance")]
    [TestCase("tools", "ComponentCenter", "SectionComponents", "components", "SectionComponents")]
    [TestCase("tools", "EnableDebugLog", "SectionProgramLanguageLog", "general", "tools-diagnostics")]
    [TestCase("tools", "ActionExportConfig", "SectionProgramConfig", "general", "desktop-config")]
    [TestCase("audio", "MusicAutoLookup", "SectionMusicOnline", "music", "audio-online")]
    [TestCase("audio", "AudioDevice", "SectionAudioOutput", "audio", "audio-output")]
    [TestCase("osd", "TestOsdMessage", "SectionOsdBehavior", "appearance", "osd-behavior")]
    [TestCase("shortcuts", "ConfigureInput", "SectionGenWindowInput", "shortcuts-actions", "shortcuts-input")]
    [TestCase("video", "ActionDlss5Preview", "SectionVideoFilters", "video", "dlss5")]
    public void FunctionalMappingSendsMovedAndRetainedRowsToTheirStablePage(
        string legacyCategory, string key, string? sectionId, string expectedTop, string expectedPage)
    {
        var page = SettingsTopNavigation.PageForLegacy(legacyCategory, key, sectionId);
        Assert.Multiple(() =>
        {
            Assert.That(page, Is.EqualTo(expectedPage));
            Assert.That(SettingsTopNavigation.CategoryForPage(page), Is.EqualTo(expectedTop));
        });
    }

    [Test]
    public void LegacyCategoryAndPageRoutesStillResolveToTheSameDetailUnderItsNewClass()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SettingsTopNavigation.ResolveRoute("desktop", "appearance"),
                Is.EqualTo(("appearance", "appearance")));
            Assert.That(SettingsTopNavigation.ResolveRoute("desktop", "desktop-application"),
                Is.EqualTo(("general", "general-application")));
            Assert.That(SettingsTopNavigation.ResolveRoute("desktop", "desktop-colour-gpu"),
                Is.EqualTo(("video", "video-output")));
            Assert.That(SettingsTopNavigation.ResolveRoute("audio", "audio-online"),
                Is.EqualTo(("music", "audio-online")));
            Assert.That(SettingsTopNavigation.ResolveRoute("tools", "SectionComponents"),
                Is.EqualTo(("components", "SectionComponents")));
            Assert.That(SettingsTopNavigation.ResolveRoute("tools", "ComponentCenter"),
                Is.EqualTo(("components", "SectionComponents")));
            Assert.That(SettingsTopNavigation.ResolveRoute("desktop", null),
                Is.EqualTo(("general", (string?)null)));
            Assert.That(SettingsTopNavigation.ResolveRoute("video", "dlss5"),
                Is.EqualTo(("video", "dlss5")));
            Assert.That(SettingsTopNavigation.ResolveRoute("shortcuts-actions", "osd-text"),
                Is.EqualTo(("appearance", "osd-behavior")));
        });
    }

    [Test]
    public void DefaultProjectionIsExactlyTheElevenApprovedClasses()
    {
        var visible = SettingsTopNavigation.ProjectVisibleCategories(
            SettingsTopNavigation.CategoryOrder, [], [], []);
        Assert.That(visible, Is.EqualTo(SettingsTopNavigation.CategoryOrder));
    }

    [Test]
    public void OldLayoutOrderAndHiddenFlagsProjectWithoutMutatingStoredLists()
    {
        var storedOrder = new List<string> { "video", "desktop", "tools", "cat:mine" };
        var hidden = new List<string> { "audio" };
        var storedOrderBefore = storedOrder.ToList();
        var hiddenBefore = hidden.ToList();
        var visible = SettingsTopNavigation.ProjectVisibleCategories(
            SettingsTopNavigation.CategoryOrder, new[] { "cat:mine" }, storedOrder, hidden);
        Assert.That(visible, Is.EqualTo(new[]
        {
            "video", "general", "about", "cat:mine", "appearance", "playback",
            "subtitles", "music", "network", "shortcuts-actions", "components",
        }));
        Assert.That(storedOrder, Is.EqualTo(storedOrderBefore), "projection must not rewrite stored order");
        Assert.That(hidden, Is.EqualTo(hiddenBefore), "projection must not rewrite hidden flags");
        Assert.That(visible, Does.Not.Contain("audio"));
    }

    [Test]
    public void NewTopLevelHidingWorksWhileLegacyHideStillProjects()
    {
        var visible = SettingsTopNavigation.ProjectVisibleCategories(
            SettingsTopNavigation.CategoryOrder, new[] { "cat:mine" }, [],
            new[] { "desktop", "music", "cat:gone" });
        Assert.Multiple(() =>
        {
            Assert.That(visible, Does.Not.Contain("general"));
            Assert.That(visible, Does.Not.Contain("music"));
            Assert.That(visible, Does.Not.Contain("cat:gone"));
            Assert.That(visible, Does.Contain("cat:mine"));
            Assert.That(visible, Does.Contain("appearance"));
            Assert.That(visible.Count, Is.EqualTo(10), "nine built-ins remain plus the surviving custom category");
        });
    }

    [Test]
    public void PreviewPolicyStillResolvesUnderTheNewAppearanceAndActionClasses()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SettingsPreviewPolicy.Resolve("appearance", new[] { "ThemeType" }), Is.EqualTo("desktop"));
            Assert.That(SettingsPreviewPolicy.Resolve("appearance", new[] { "ControlBarLayout" }), Is.EqualTo("controls"));
            Assert.That(SettingsPreviewPolicy.Resolve("appearance", new[] { "OsdAlignX" }), Is.EqualTo("osd-position"));
            Assert.That(SettingsPreviewPolicy.Resolve("appearance", new[] { "OsdFont" }), Is.EqualTo("osd-style"));
            Assert.That(SettingsPreviewPolicy.Resolve("shortcuts-actions", new[] { "OsdAlignX" }), Is.EqualTo("osd-position"));
            Assert.That(SettingsPreviewPolicy.Resolve("shortcuts-actions", new[] { "OsdFont" }), Is.EqualTo("osd-style"));
        });
    }

    [Test]
    public void ComponentCentreSelectionKeepsBothItsStablePageAddressAndClassicOptionKey()
    {
        // Regression: ShowComponentCenter navigates with the UI28 page id
        // "SectionComponents". UpdateOptions used to compare only against the
        // classic option key "ComponentCenter", so it cleared the DLSS 5
        // one-shot focus before WithRowControl.ApplyPendingFocus could read it.
        Assert.Multiple(() =>
        {
            Assert.That(SettingsComponentCenter.IsPageSelection("SectionComponents"), Is.True);
            Assert.That(SettingsComponentCenter.IsPageSelection("ComponentCenter"), Is.True);
            Assert.That(SettingsComponentCenter.IsPageSelection("dlss5"), Is.False);
            Assert.That(SettingsComponentCenter.IsPageSelection(null), Is.False);
            Assert.That(SettingsComponentCenter.FocusId(fromDlss5Detail: true), Is.EqualTo("dlss5"));
            Assert.That(SettingsComponentCenter.FocusId(fromDlss5Detail: false), Is.Null);
            Assert.That(SettingsTopNavigation.ResolveRoute("components", SettingsTopNavigation.ComponentsPage),
                Is.EqualTo(("components", "SectionComponents")));
            Assert.That(SettingsTopNavigation.CategoryForPage("SectionComponents"), Is.EqualTo("components"));
        });
    }

    [Test]
    public void StartupCategoryUsesRememberedValidKeyThenGeneralThenFirstAvailable()
    {
        var all = SettingsTopNavigation.CategoryOrder;
        Assert.Multiple(() =>
        {
            Assert.That(SettingsTopNavigation.ResolveInitialCategory("video", all), Is.EqualTo("video"));
            Assert.That(SettingsTopNavigation.ResolveInitialCategory("not-a-category", all), Is.EqualTo("general"));
            Assert.That(SettingsTopNavigation.ResolveInitialCategory(null, all), Is.EqualTo("general"));
            Assert.That(SettingsTopNavigation.ResolveInitialCategory(null, new[] { "video", "music" }),
                Is.EqualTo("video"));
            Assert.That(SettingsTopNavigation.ResolveInitialCategory("custom-gone", new[] { "music", "general" }),
                Is.EqualTo("general"));
            Assert.That(SettingsTopNavigation.ResolveInitialCategory("video", Array.Empty<string>()), Is.Null);
        });
    }

    [Test]
    public void RememberedCategoryStoreRoundTripsOnlyInTheExplicitTempPath()
    {
        var root = Path.Combine(Path.GetTempPath(), "mpvw-ui28-store-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "settings-navigation.txt");
        try
        {
            Assert.That(SettingsLastCategoryStore.LoadFrom(path), Is.EqualTo(string.Empty));
            Assert.That(SettingsLastCategoryStore.TrySaveTo(path, "music"), Is.True);
            Assert.That(SettingsLastCategoryStore.LoadFrom(path), Is.EqualTo("music"));
            Assert.That(SettingsLastCategoryStore.TrySaveTo(path, "  "), Is.False);
            Assert.That(SettingsLastCategoryStore.LoadFrom(path), Is.EqualTo("music"));
            Assert.That(path, Does.EndWith("settings-navigation.txt"));
            Assert.That(Path.GetFileName(path), Is.Not.EqualTo("settings-layout.json"));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
