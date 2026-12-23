using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Platform.FileSystem;
using HostAppContext = mpv_winui.AppContext;

namespace mp_layout_test;

/// <summary>
/// UI29 targeted regression: old-format customization projected onto the
/// UI28 eleven classes through the REAL layout code compiled into this host
/// (table mapping, presentation map, sidebar projection, edits, persistence,
/// undo/discard), using fresh temp config roots and real JSON files.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class Ui29LegacyLayoutTests
{
    private string _root = string.Empty;
    private string LayoutPath => Path.Combine(_root, "mpv", "settings-layout.json");

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-ui29-layout-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        AppData.Root = _root;
        HostAppContext.AppSetting.CurrentLanguage = "en-US";
        HostAppContext.AppLogger.Warnings.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (!Directory.Exists(_root)) return;
            foreach (var file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Temp cleanup must not turn a passing assertion into a failure.
        }
    }

    private SettingsPage NewPage(SettingsLayout? layout = null)
    {
        var page = new SettingsPage();
        page.HostReset(_root);
        page.HostSetLayout(layout ?? Ui29LegacyWorld.OldLayout());
        return page;
    }

    private static Option Row(IEnumerable<Option> options, string key) =>
        options.Single(o => o.Key == key);

    private static Dictionary<string, string> ExpectedBaseClass() => new()
    {
        ["CurrentLanguage"] = "general",
        ["CheckForUpdates"] = "about",
        ["MusicLibraryFolders"] = "general",
        ["FileAssociationCheckList"] = "general",
        ["ThemeType"] = "appearance",
        ["TitleBar"] = "appearance",
        ["Mpv_pause"] = "playback",
        ["Mpv_oac"] = "video",
        ["ShotX"] = "video",
        ["ComponentCenter"] = "components",
        ["EnableDebugLog"] = "general",
        ["ActionExportConfig"] = "general",
        ["OsdLevel"] = "appearance",
        ["OsdTest"] = "appearance",
        ["OsdAppearanceX"] = "appearance",
        ["OsdTextX"] = "appearance",
        ["OsdOptX"] = "appearance",
        ["ConfigureInput"] = "shortcuts-actions",
        ["Shortcut:playback:next"] = "shortcuts-actions",
        ["MusicAutoLookup"] = "music",
        ["CacheEnabled"] = "network",
        ["Hwdec"] = "video",
        ["V2"] = "video",
        ["A1"] = "audio",
        ["A2"] = "audio",
        ["S1"] = "subtitles",
        ["S2"] = "subtitles",
        ["ResumePlayback"] = "playback",
    };

    [Test]
    public void OldWorldRowsLandInEveryUi28ClassThroughRealTopNavigationTables()
    {
        var page = NewPage(new SettingsLayout());
        var options = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var expected = ExpectedBaseClass();
        Assert.That(options.Select(o => o.Key), Is.EquivalentTo(expected.Keys));

        Assert.Multiple(() =>
        {
            foreach (var (key, category) in expected)
            {
                Assert.That(page.HostPresentationCategory(key), Is.EqualTo(category), key);
            }
        });
    }

    [Test]
    public void OldFoldersMoveAsOneUnitToTheirMajorityClassWithoutTouchingStorage()
    {
        var page = NewPage();
        var layout = page.HostLayout;
        var storedBefore = System.Text.Json.JsonSerializer.Serialize(
            layout, SettingsLayoutJsonContext.Default.SettingsLayout);
        var orderBefore = layout.CategoryOrder.ToList();
        var hiddenBefore = layout.HiddenCategories.ToList();

        var options = page.HostRebuildProjected(Ui29LegacyWorld.Build());

        Assert.Multiple(() =>
        {
            // Mixed old desktop folder: two appearance rows beat one general row.
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.DeskBoard), Is.EqualTo("appearance"));
            Assert.That(page.HostPresentationCategory("ThemeType"), Is.EqualTo("appearance"));
            Assert.That(page.HostPresentationCategory("TitleBar"), Is.EqualTo("appearance"));
            Assert.That(page.HostPresentationCategory("CurrentLanguage"), Is.EqualTo("appearance"));
            // Unfiled rows keep their own functional class.
            Assert.That(page.HostPresentationCategory("CheckForUpdates"), Is.EqualTo("about"));
            Assert.That(page.HostPresentationCategory("MusicLibraryFolders"), Is.EqualTo("general"));
            Assert.That(page.HostPresentationCategory("ComponentCenter"), Is.EqualTo("components"));
            Assert.That(page.HostPresentationCategory("Mpv_pause"), Is.EqualTo("playback"));
            Assert.That(page.HostPresentationCategory("Mpv_oac"), Is.EqualTo("video"));
            // Old tools and osd folders stay whole.
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.ToolsBoard), Is.EqualTo("general"));
            Assert.That(page.HostPresentationCategory("EnableDebugLog"), Is.EqualTo("general"));
            Assert.That(page.HostPresentationCategory("ActionExportConfig"), Is.EqualTo("general"));
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.OsdBoard), Is.EqualTo("appearance"));
            Assert.That(page.HostPresentationCategory("OsdLevel"), Is.EqualTo("appearance"));
            Assert.That(page.HostPresentationCategory("OsdTest"), Is.EqualTo("appearance"));
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.VideoOne), Is.EqualTo("video"));
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.OldEmpty), Is.EqualTo("general"));
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.MyFolder), Is.EqualTo("cat:mine"));
            // Every real row survives once; only empty custom folders add a placeholder.
            Assert.That(options.Select(o => o.Key).Distinct().Count(), Is.EqualTo(options.Count));
            Assert.That(options.Where(o => o.Key.StartsWith("custom-section:")).Select(o => o.Key),
                Is.EquivalentTo(new[]
                {
                    "custom-section:" + Ui29LegacyWorld.OldEmpty,
                    "custom-section:" + Ui29LegacyWorld.MyFolder,
                }));
            Assert.That(options.Where(o => o.Key.StartsWith("custom-section:")).All(o => o.Type == OptionType.Action),
                Is.True);
            // Old hidden audio still hides its class; old renames seed their successor.
            Assert.That(page.HostDisplayedCategories(), Does.Not.Contain("audio"));
            Assert.That(page.HostCategoryCaption("audio"), Is.EqualTo("Audio"));
            Assert.That(page.HostCategoryCaption("general"), Is.EqualTo("My general"));
            Assert.That(page.HostCategoryCaption("about"), Is.EqualTo("My about"));
            Assert.That(page.HostCategoryCaption("shortcuts-actions"), Is.EqualTo("My shortcuts"));
            // Display-time projection never rewrites the old layout object.
            var storedAfter = System.Text.Json.JsonSerializer.Serialize(
                layout, SettingsLayoutJsonContext.Default.SettingsLayout);
            Assert.That(storedAfter, Is.EqualTo(storedBefore));
            Assert.That(layout.CategoryOrder, Is.EqualTo(orderBefore));
            Assert.That(layout.HiddenCategories, Is.EqualTo(hiddenBefore));
            Assert.That(File.Exists(LayoutPath), Is.False, "pure projection must not create a layout file");
        });
    }

    [Test]
    public void RestoringOneLegacyHiddenClassThroughItsUi28KeyRemovesTheEffectiveHideOnly()
    {
        var layout = Ui29LegacyWorld.OldLayout();
        layout.HiddenCategories = ["desktop", "program", "audio"];
        var page = NewPage(layout);
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.That(page.HostDisplayedCategories(), Does.Not.Contain("general").And.Not.Contain("audio"));

        page.SetCategoryHidden("general", false);
        page.HostRebuildProjected(Ui29LegacyWorld.Build());

        Assert.Multiple(() =>
        {
            Assert.That(page.HostDisplayedCategories(), Does.Contain("general"),
                "showing the projected General class must not stay hidden by its old legacy keys");
            Assert.That(page.HostDisplayedCategories(), Does.Not.Contain("audio"),
                "restoring General must not unhide an unrelated class");
            Assert.That(page.HostLayout.HiddenCategories, Does.Not.Contain("desktop").And.Not.Contain("program"));
            Assert.That(page.HostLayout.HiddenCategories, Does.Contain("audio"));
        });
    }

    [Test]
    public void BulkRestoreHiddenCategoriesBringsBackLegacyAndNewHiddenClasses()
    {
        var layout = Ui29LegacyWorld.OldLayout();
        layout.HiddenCategories = ["desktop", "audio"];
        var page = NewPage(layout);
        page.HostRebuildProjected(Ui29LegacyWorld.Build());

        page.RestoreHiddenCategories();
        page.HostRebuildProjected(Ui29LegacyWorld.Build());

        Assert.Multiple(() =>
        {
            Assert.That(page.HostLayout.HiddenCategories, Is.Empty);
            Assert.That(page.HostDisplayedCategories(), Does.Contain("general").And.Contain("audio"));
        });
    }

    [Test]
    public void CreatingAProjectedOldFolderAgainInItsNewClassIsNotADuplicate()
    {
        var page = NewPage();
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;
        var count = layout.CustomSections.Count;

        // DeskBoard is stored against the legacy "desktop" key but its members
        // project the folder to Appearance. Re-creating it in Appearance is the
        // same folder, not a second "DeskBoard#2" beside it.
        page.CreateSection("appearance", "DeskBoard");
        Assert.Multiple(() =>
        {
            Assert.That(layout.CustomSections, Has.Count.EqualTo(count));
            Assert.That(layout.FindSection("sec:DeskBoard#2"), Is.Null);
        });

        layout.FindSection(Ui29LegacyWorld.DeskBoard)!.DisplayName = "Desk tuned";
        page.SaveLayout();
        page.CreateSection("appearance", "DeskBoard");
        Assert.That(layout.FindSection(Ui29LegacyWorld.DeskBoard)!.DisplayName, Is.EqualTo("Desk tuned"),
            "re-creating the same folder in its class must not clobber its display name");

        // The same name in another new class is a real second folder.
        page.CreateSection("general", "DeskBoard");
        var second = layout.CustomSections.SingleOrDefault(s => s.Id == "sec:DeskBoard#2");
        Assert.That(second, Is.Not.Null);
        Assert.That(second!.CategoryKey, Is.EqualTo("general"));
        var rebuilt = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.DeskBoard), Is.EqualTo("appearance"));
            Assert.That(page.HostSectionPresentation(second.Id), Is.EqualTo("general"));
            Assert.That(Row(rebuilt, "ThemeType").Section, Is.EqualTo("Desk tuned"));
            Assert.That(Row(rebuilt, "ThemeType").SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard));
            Assert.That(Row(rebuilt, "CurrentLanguage").SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard),
                "the old folder keeps all its members after a same-name folder is added elsewhere");
        });
    }

    [Test]
    public void ReEnteringSameNameInSuffixedClassDoesNotStackAnotherFolder()
    {
        var page = NewPage();
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;
        var original = layout.CustomSections.Count;

        // The old projected folder keeps sec:DeskBoard in Appearance. The same
        // name in General is the real second folder and takes sec:DeskBoard#2.
        page.CreateSection("general", "DeskBoard");
        var second = layout.FindSection("sec:DeskBoard#2");
        Assert.That(second, Is.Not.Null);
        Assert.That(second!.CategoryKey, Is.EqualTo("general"));
        second.DisplayName = "General desk";
        page.SaveLayout();

        // Re-entering the name in that suffixed folder's own class must find it,
        // preserve its record, and not append sec:DeskBoard#3 beside it.
        page.CreateSection("general", "DeskBoard");
        Assert.Multiple(() =>
        {
            Assert.That(layout.CustomSections, Has.Count.EqualTo(original + 1));
            Assert.That(layout.FindSection("sec:DeskBoard#3"), Is.Null);
            Assert.That(layout.FindSection("sec:DeskBoard#2")!.DisplayName, Is.EqualTo("General desk"));
            Assert.That(layout.CustomSections.Count(s => s.Name == "DeskBoard"), Is.EqualTo(2));
            Assert.That(layout.FindSection(Ui29LegacyWorld.DeskBoard)!.CategoryKey, Is.EqualTo("desktop"));
        });

        var reopened = new SettingsPage();
        reopened.HostReset(_root);
        reopened.HostSetLayout(SettingsLayoutStore.LoadFrom(LayoutPath));
        var rebuilt = reopened.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(reopened.HostLayout.CustomSections, Has.Count.EqualTo(original + 1));
            Assert.That(reopened.HostLayout.FindSection("sec:DeskBoard#2")!.DisplayName, Is.EqualTo("General desk"));
            Assert.That(reopened.HostSectionPresentation("sec:DeskBoard#2"), Is.EqualTo("general"));
            Assert.That(Row(rebuilt, "CurrentLanguage").SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard));
        });
    }

    [Test]
    public void SuffixedSameNameFolderSurvivesRecreationAfterBaseIdDeleted()
    {
        var page = NewPage();
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;
        page.CreateSection("general", "DeskBoard");
        page.DeleteSection(Ui29LegacyWorld.DeskBoard);
        var before = layout.CustomSections.Count;
        Assert.That(layout.FindSection("sec:DeskBoard"), Is.Null);
        Assert.That(layout.FindSection("sec:DeskBoard#2"), Is.Not.Null);

        // Deleting the base id does not make the name free in General: #2 is
        // still there, so recreate is a no-op rather than a duplicate sec:DeskBoard.
        page.CreateSection("general", "DeskBoard");
        var rebuilt = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(layout.CustomSections, Has.Count.EqualTo(before));
            Assert.That(layout.FindSection("sec:DeskBoard"), Is.Null);
            Assert.That(layout.FindSection("sec:DeskBoard#2")!.CategoryKey, Is.EqualTo("general"));
            Assert.That(layout.FindSection("sec:DeskBoard#3"), Is.Null);
            Assert.That(rebuilt.Single(o => o.Key == "custom-section:sec:DeskBoard#2").Section, Is.EqualTo("DeskBoard"));
            Assert.That(Row(rebuilt, "ThemeType").SectionId, Is.Not.EqualTo(Ui29LegacyWorld.DeskBoard));
        });
    }

    [Test]
    public void SameNamedNewFoldersInTwoNewClassesGetDistinctIdsAndAcceptOnlyTheirOwnRows()
    {
        var page = NewPage(new SettingsLayout());
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;

        page.CreateSection("general", "Shared");
        page.CreateSection("appearance", "Shared");
        Assert.That(layout.CustomSections, Has.Count.EqualTo(2));
        var generalFolder = layout.CustomSections.Single(s => s.CategoryKey == "general");
        var appearanceFolder = layout.CustomSections.Single(s => s.CategoryKey == "appearance");
        Assert.That(generalFolder.Id, Is.Not.EqualTo(appearanceFolder.Id));

        page.MoveRowToSection("CurrentLanguage", generalFolder.Id);
        page.MoveRowToSection("ThemeType", appearanceFolder.Id);
        page.MoveRowToSection("ThemeType", generalFolder.Id); // wrong class: refused
        page.MoveRowToSection("A1", generalFolder.Id);        // wrong class: refused

        var rebuilt = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(Row(rebuilt, "CurrentLanguage").SectionId, Is.EqualTo(generalFolder.Id));
            Assert.That(Row(rebuilt, "CurrentLanguage").Category, Is.EqualTo("General"));
            Assert.That(Row(rebuilt, "ThemeType").SectionId, Is.EqualTo(appearanceFolder.Id));
            Assert.That(Row(rebuilt, "ThemeType").Category, Is.EqualTo("Appearance"));
            Assert.That(Row(rebuilt, "A1").SectionId, Is.EqualTo("SectionAudioOutput"));
            Assert.That(page.HostSectionPresentation(generalFolder.Id), Is.EqualTo("general"));
            Assert.That(page.HostSectionPresentation(appearanceFolder.Id), Is.EqualTo("appearance"));
            Assert.That(rebuilt.Any(o => o.Key.StartsWith("custom-section:")), Is.False,
                "populated folders must not emit empty placeholders");
        });
    }

    [Test]
    public void OldFolderRowAndCategoryEditsRoundTripThroughTheRealJsonFile()
    {
        var page = NewPage();
        var options = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;

        // Move a real video row into the old video folder, and refuse a
        // playback row targeting the same folder.
        page.MoveRowToSection("Mpv_oac", Ui29LegacyWorld.VideoOne);
        page.MoveRowToSection("Mpv_pause", Ui29LegacyWorld.VideoOne);
        page.RenameSection(Ui29LegacyWorld.VideoOne, "One video", allLanguages: true);
        page.RenameCategory("appearance", "Look", allLanguages: true);
        page.SetSectionHidden(Ui29LegacyWorld.OsdBoard, true);
        page.SetHidden(Row(options, "CheckForUpdates"), true);
        page.CreateSection("appearance", "Extra");

        Assert.That(File.Exists(LayoutPath), Is.True, "an explicit edit must persist through the real store");
        var stored = SettingsLayoutStore.LoadFrom(LayoutPath);
        var extra = stored.CustomSections.Single(s => s.Name == "Extra");

        // Storage keeps legacy keys and untouched entries; only explicit edits
        // add their new-key records.
        Assert.Multiple(() =>
        {
            Assert.That(stored.CategoryOrder, Is.EqualTo(Ui29LegacyWorld.OldLayout().CategoryOrder),
                "editing rows/folders/categories must not silently migrate the old category order");
            Assert.That(stored.HiddenCategories, Is.EqualTo(new[] { "audio" }));
            Assert.That(stored.FindSection(Ui29LegacyWorld.VideoOne)!.CategoryKey, Is.EqualTo("video"));
            Assert.That(stored.FindSection(Ui29LegacyWorld.VideoOne)!.DisplayName, Is.EqualTo("One video"));
            Assert.That(stored.Entries.ContainsKey("category-label:desktop"), Is.True);
            Assert.That(stored.Entries.ContainsKey("category-label:tools"), Is.True);
            Assert.That(stored.Entries.ContainsKey("category-label:osd"), Is.True);
            Assert.That(stored.Entries["category-label:appearance"].Label, Is.EqualTo("Look"));
            Assert.That(stored.Entries["Mpv_oac"].SectionId, Is.EqualTo(Ui29LegacyWorld.VideoOne));
            Assert.That(stored.Entries.ContainsKey("Mpv_pause"), Is.False,
                "a playback row must not be filed into a video folder");
            Assert.That(stored.HiddenSections, Does.Contain(Ui29LegacyWorld.OsdBoard));
            Assert.That(stored.Entries["CheckForUpdates"].Hidden, Is.True);
            Assert.That(extra.CategoryKey, Is.EqualTo("appearance"));
        });

        // Reopen from disk on a brand-new page instance.
        var reopened = new SettingsPage();
        reopened.HostReset(_root);
        reopened.HostSetLayout(SettingsLayoutStore.LoadFrom(LayoutPath));
        var after = reopened.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(Row(after, "Mpv_oac").SectionId, Is.EqualTo(Ui29LegacyWorld.VideoOne));
            Assert.That(Row(after, "Mpv_oac").Section, Is.EqualTo("One video"));
            Assert.That(Row(after, "Mpv_oac").Category, Is.EqualTo("Video"));
            Assert.That(Row(after, "Mpv_pause").SectionId, Is.EqualTo("SectionGenPlaybackBehavior"));
            Assert.That(Row(after, "Mpv_pause").Category, Is.EqualTo("Playback"));
            Assert.That(Row(after, "CheckForUpdates").IsHiddenByUser, Is.True);
            Assert.That(Row(after, "CheckForUpdates").IsVisible, Is.False);
            Assert.That(Row(after, "OsdLevel").IsHiddenSection, Is.True);
            Assert.That(Row(after, "OsdLevel").IsVisible, Is.False);
            Assert.That(Row(after, "ThemeType").Section, Is.EqualTo("DeskBoard"));
            Assert.That(Row(after, "ThemeType").Category, Is.EqualTo("Look"));
            Assert.That(Row(after, "OsdTextX").Category, Is.EqualTo("Look"));
            Assert.That(reopened.HostSectionPresentation(extra.Id), Is.EqualTo("appearance"));
            Assert.That(reopened.HostDisplayedCategories(), Does.Not.Contain("audio"));
            Assert.That(reopened.HostCategoryCaption("general"), Is.EqualTo("My general"));
        });
    }

    [Test]
    public void TreeReorderOfOldLayoutPersistsNewKeysAndReopensIdentically()
    {
        var page = NewPage();
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;
        var oldVisible = page.HostDisplayedCategories();
        Assert.That(oldVisible, Is.EqualTo(new[]
        {
            "shortcuts-actions", "video", "about", "general", "cat:mine", "appearance",
            "playback", "subtitles", "music", "network", "components",
        }));

        // Drag "general" first and "cat:mine" right after video.
        var dragged = new List<string> { "general", "video", "cat:mine" };
        dragged.AddRange(oldVisible.Where(k => !dragged.Contains(k)));
        page.StoreTreeOrder(dragged, ["SectionVideoImage", "SectionVideoDecode"]);

        Assert.Multiple(() =>
        {
            Assert.That(layout.CategoryOrder.Take(dragged.Count), Is.EqualTo(dragged));
            Assert.That(layout.CategoryOrder, Is.Unique);
            Assert.That(layout.CategoryOrder, Is.SupersetOf(SettingsTopNavigation.CategoryOrder));
            Assert.That(layout.CategoryOrder, Has.Member("cat:mine"));
            Assert.That(layout.CategoryOrder, Does.Not.Contain("desktop").And.Not.Contain("osd").And.Not.Contain("tools"));
            Assert.That(layout.HiddenCategories, Is.EqualTo(new[] { "audio" }),
                "an order edit must not clear or rewrite old hidden flags");
            Assert.That(layout.Entries.ContainsKey("category-label:desktop"), Is.True);
        });

        var reopened = new SettingsPage();
        reopened.HostReset(_root);
        reopened.HostSetLayout(SettingsLayoutStore.LoadFrom(LayoutPath));
        reopened.HostRebuildProjected(Ui29LegacyWorld.Build());
        var expected = dragged.Where(k => k != "audio").ToList();
        expected.AddRange(layout.CategoryOrder.Where(k => !expected.Contains(k) && k != "audio"));
        Assert.Multiple(() =>
        {
            Assert.That(reopened.HostDisplayedCategories(), Is.EqualTo(expected));
            Assert.That(reopened.HostCategoryCaption("general"), Is.EqualTo("My general"));
            Assert.That(reopened.HostCategoryCaption("about"), Is.EqualTo("My about"));
            Assert.That(reopened.HostSectionPresentation(Ui29LegacyWorld.MyFolder), Is.EqualTo("cat:mine"));
        });

        reopened.RestoreHiddenCategories();
        reopened.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.That(reopened.HostDisplayedCategories(), Does.Contain("audio"));
    }

    [Test]
    public void UndoRedoAndDiscardOnOldLayoutRestoreExactLegacyStorageAndProjection()
    {
        // Start from a real old-format file on disk.
        var seed = NewPage();
        seed.HostSetLayout(Ui29LegacyWorld.OldLayout());
        Assert.That(SettingsLayoutStore.TrySave(seed.HostLayout, out var seedError), Is.True, seedError);
        var page = new SettingsPage();
        page.HostReset(_root);
        page.HostSetLayout(SettingsLayoutStore.LoadFrom(LayoutPath));
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;
        var baselineJson = System.Text.Json.JsonSerializer.Serialize(
            layout, SettingsLayoutJsonContext.Default.SettingsLayout);
        var baselineProjection = Snapshot(page.HostRebuildProjected(Ui29LegacyWorld.Build()), page);
        var draft = new LayoutDraft();
        draft.Begin(layout);

        page.HostEdit(draft, () =>
        {
            page.RenameCategory("appearance", "Look", allLanguages: true);
            page.MoveRowToSection("Mpv_oac", Ui29LegacyWorld.VideoOne);
            page.SetCategoryHidden("music", true);
            page.CreateSection("general", "BrandNew");
        });
        var editedProjection = Snapshot(page.HostRebuildProjected(Ui29LegacyWorld.Build()), page);
        Assert.That(editedProjection, Is.Not.EqualTo(baselineProjection));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(File.Exists(LayoutPath), Is.True);

        // Undo: live legacy layout and projection return exactly to baseline.
        Assert.That(draft.Undo(layout), Is.True);
        page.SaveLayout();
        var afterUndoJson = System.Text.Json.JsonSerializer.Serialize(
            layout, SettingsLayoutJsonContext.Default.SettingsLayout);
        Assert.That(afterUndoJson, Is.EqualTo(baselineJson));
        Assert.That(Snapshot(page.HostRebuildProjected(Ui29LegacyWorld.Build()), page), Is.EqualTo(baselineProjection));
        var reopenedAfterUndo = new SettingsPage();
        reopenedAfterUndo.HostReset(_root);
        reopenedAfterUndo.HostSetLayout(SettingsLayoutStore.LoadFrom(LayoutPath));
        Assert.That(Snapshot(reopenedAfterUndo.HostRebuildProjected(Ui29LegacyWorld.Build()), reopenedAfterUndo),
            Is.EqualTo(baselineProjection));

        // Redo brings the edits back; discarding then writes the session
        // baseline back to disk and to the live layout object.
        Assert.That(draft.Redo(layout), Is.True);
        Assert.That(Snapshot(page.HostRebuildProjected(Ui29LegacyWorld.Build()), page), Is.EqualTo(editedProjection));
        var baselineCopy = draft.CreateBaselineCopy();
        Assert.That(baselineCopy, Is.Not.Null);
        Assert.That(SettingsLayoutStore.TrySave(baselineCopy!, out var discardError), Is.True, discardError);
        LayoutDraft.CopyInto(layout, baselineCopy!);
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.That(Snapshot(page.Settings, page), Is.EqualTo(baselineProjection));
        var reopenedAfterDiscard = new SettingsPage();
        reopenedAfterDiscard.HostReset(_root);
        reopenedAfterDiscard.HostSetLayout(SettingsLayoutStore.LoadFrom(LayoutPath));
        Assert.That(Snapshot(reopenedAfterDiscard.HostRebuildProjected(Ui29LegacyWorld.Build()), reopenedAfterDiscard),
            Is.EqualTo(baselineProjection));
    }

    [Test]
    public void EmptyAndSingleRowFoldersNeverCreateAStandaloneTopLevelClassOrLoseKeys()
    {
        var page = NewPage();
        var options = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var realKeys = Ui29LegacyWorld.Build().Select(o => o.Key).ToList();
        var expectedCategories = new[]
        {
            "shortcuts-actions", "video", "about", "general", "cat:mine", "appearance",
            "playback", "subtitles", "music", "network", "components",
        };

        Assert.Multiple(() =>
        {
            Assert.That(page.HostDisplayedCategories(), Is.EqualTo(expectedCategories));
            Assert.That(page.HostDisplayedCategories().Count, Is.EqualTo(11 + 1 - 1),
                "eleven classes plus one custom category, minus old hidden audio");
            Assert.That(options.Select(o => o.Key), Is.EquivalentTo(realKeys.Concat(new[]
            {
                "custom-section:" + Ui29LegacyWorld.OldEmpty,
                "custom-section:" + Ui29LegacyWorld.MyFolder,
            })));
            Assert.That(options.Select(o => o.Key).Distinct().Count(), Is.EqualTo(options.Count),
                "no key may be emitted twice (real row, placeholder or overwritten custom category)");
            foreach (var option in options)
            {
                Assert.That(page.HostScopeCategory(option), Is.AnyOf(
                    SettingsTopNavigation.CategoryOrder.Cast<object>().Append("cat:mine").ToArray()),
                    option.Key + " leaked into a standalone class");
            }

            var oldEmpty = Row(options, "custom-section:" + Ui29LegacyWorld.OldEmpty);
            Assert.That(page.HostScopeCategory(oldEmpty), Is.EqualTo("general"));
            Assert.That(oldEmpty.Category, Is.EqualTo("My general"));
            Assert.That(oldEmpty.Section, Is.EqualTo("OldEmpty"));
            Assert.That(oldEmpty.Type, Is.EqualTo(OptionType.Action));
            Assert.That(oldEmpty.IsCustomSection, Is.True);
            Assert.That(oldEmpty.IsVisible, Is.True);
            Assert.That(oldEmpty.ShowSectionHeader, Is.True);

            var myFolder = Row(options, "custom-section:" + Ui29LegacyWorld.MyFolder);
            Assert.That(page.HostScopeCategory(myFolder), Is.EqualTo("cat:mine"));
            Assert.That(myFolder.Category, Is.EqualTo("My category"));
            Assert.That(myFolder.Section, Is.EqualTo("MyFolder"));
            Assert.That(options.Count(o => page.HostScopeCategory(o) == "cat:mine"), Is.EqualTo(1),
                "the custom category holds no stray rows");
        });
    }

    [Test]
    public void UserCategoryCreatedAroundAnEmptyFolderStaysOneNavigationEntry()
    {
        var page = NewPage(new SettingsLayout());
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        page.CreateCategory("Mine", "\uE8B7");
        page.CreateSection("cat:Mine", "Box");
        var folderId = page.HostLayout.CustomSections.Single().Id;
        var options = page.HostRebuildProjected(Ui29LegacyWorld.Build());

        Assert.Multiple(() =>
        {
            Assert.That(page.HostLayout.CustomCategories, Has.Count.EqualTo(1));
            Assert.That(page.HostLayout.CustomCategories[0].Id, Is.EqualTo("cat:Mine"));
            Assert.That(page.HostDisplayedCategories().Count, Is.EqualTo(12));
            Assert.That(page.HostDisplayedCategories().Count(k => k.StartsWith("cat:")), Is.EqualTo(1));
            var placeholder = options.Single(o => o.Key == "custom-section:" + folderId);
            Assert.That(page.HostScopeCategory(placeholder), Is.EqualTo("cat:Mine"));
            Assert.That(placeholder.Category, Is.EqualTo("Mine"));
            Assert.That(placeholder.Section, Is.EqualTo("Box"));
            Assert.That(options.Count(o => page.HostScopeCategory(o) == "cat:Mine"), Is.EqualTo(1),
                "the empty folder must not promote its placeholder into a second top-level entry");
            Assert.That(page.HostSectionPresentation(folderId), Is.EqualTo("cat:Mine"));
        });

        // A single row moved into a folder under the custom category is still
        // rejected: rows belong to the eleven real classes, not invented ones.
        page.MoveRowToSection("CurrentLanguage", folderId);
        Assert.That(page.HostLayout.Entries.ContainsKey("CurrentLanguage"), Is.False);
    }

    [Test]
    public void EmptyingSingleRowOldFolderKeepsItVisibleAndDeletingItRestoresTheRow()
    {
        var page = NewPage();
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var layout = page.HostLayout;
        page.RenameSection(Ui29LegacyWorld.VideoOne, "One video", allLanguages: true);

        page.MoveRowToSection("V2", null);
        var afterMove = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(Row(afterMove, "V2").SectionId, Is.EqualTo("SectionVideoDecode"));
            Assert.That(Row(afterMove, "V2").Category, Is.EqualTo("Video"));
            var placeholder = Row(afterMove, "custom-section:" + Ui29LegacyWorld.VideoOne);
            Assert.That(placeholder.Section, Is.EqualTo("One video"));
            Assert.That(page.HostScopeCategory(placeholder), Is.EqualTo("video"));
            Assert.That(placeholder.IsVisible, Is.True);
        });

        page.MoveRowToSection("V2", Ui29LegacyWorld.VideoOne);
        page.DeleteSection(Ui29LegacyWorld.VideoOne);
        var afterDelete = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(layout.FindSection(Ui29LegacyWorld.VideoOne), Is.Null);
            Assert.That(afterDelete.Any(o => o.SectionId == Ui29LegacyWorld.VideoOne), Is.False);
            Assert.That(afterDelete.Any(o => o.Key == "custom-section:" + Ui29LegacyWorld.VideoOne), Is.False);
            Assert.That(Row(afterDelete, "V2").SectionId, Is.EqualTo("SectionVideoDecode"));
            Assert.That(Row(afterDelete, "V2").Section, Is.EqualTo("Video decode"));
            Assert.That(layout.Entries.ContainsKey("V2"), Is.False);
        });
    }

    [Test]
    public void ReorderingRootsKeepsAHiddenUserCategoryKeyForLaterRestore()
    {
        var layout = Ui29LegacyWorld.OldLayout();
        layout.CustomCategories.Add(new CustomCategory { Id = "cat:hidden", Name = "Hidden custom" });
        layout.HiddenCategories.Add("cat:hidden");
        var page = NewPage(layout);
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var visible = page.HostDisplayedCategories();
        Assert.That(visible, Does.Contain("cat:mine").And.Not.Contain("cat:hidden"));

        // Drag the visible custom category first; the hidden custom category
        // takes no part in the gesture but its stored key must survive.
        var dragged = new List<string> { "cat:mine" };
        dragged.AddRange(visible.Where(k => k != "cat:mine"));
        page.StoreTreeOrder(dragged, []);

        Assert.Multiple(() =>
        {
            Assert.That(page.HostLayout.CategoryOrder, Does.Contain("cat:mine"));
            Assert.That(page.HostLayout.CategoryOrder, Does.Contain("cat:hidden"),
                "a tree reorder must not drop a hidden user category from the stored order");
            Assert.That(page.HostLayout.CategoryOrder.Distinct().Count(), Is.EqualTo(page.HostLayout.CategoryOrder.Count));
        });

        page.RestoreHiddenCategories();
        page.HostRebuildProjected(Ui29LegacyWorld.Build());
        var restored = page.HostDisplayedCategories();
        Assert.That(restored, Does.Contain("cat:hidden"));
        Assert.That(restored.IndexOf("cat:mine"), Is.LessThan(restored.IndexOf("cat:hidden")),
            "the dragged visible category stays ahead of the restored one");
    }

    [Test]
    public void HidingAndRestoringOldProjectedFoldersAndRowsKeepsTheirClassAndMembers()
    {
        var page = NewPage();
        var options = page.HostRebuildProjected(Ui29LegacyWorld.Build());

        page.SetSectionHidden(Ui29LegacyWorld.VideoOne, true);
        page.SetSectionHidden(Ui29LegacyWorld.OldEmpty, true);
        page.SetHidden(Row(options, "ThemeType"), true);
        var hidden = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(Row(hidden, "V2").IsVisible, Is.False);
            Assert.That(Row(hidden, "V2").IsHiddenSection, Is.True);
            Assert.That(Row(hidden, "V2").IsHiddenByUser, Is.True);
            Assert.That(Row(hidden, "V2").SectionId, Is.EqualTo(Ui29LegacyWorld.VideoOne));
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.VideoOne), Is.EqualTo("video"));

            var empty = Row(hidden, "custom-section:" + Ui29LegacyWorld.OldEmpty);
            Assert.That(empty.IsVisible, Is.False);
            Assert.That(empty.IsHiddenByUser, Is.True);
            Assert.That(empty.IsHiddenSection, Is.True);
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.OldEmpty), Is.EqualTo("general"));

            var theme = Row(hidden, "ThemeType");
            Assert.That(theme.IsVisible, Is.False);
            Assert.That(theme.IsHiddenByUser, Is.True);
            Assert.That(theme.IsHiddenSection, Is.False, "hiding one row must not hide its old folder");
            Assert.That(theme.SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard));
            Assert.That(Row(hidden, "TitleBar").IsVisible, Is.True, "the other folder rows stay visible");
        });

        // Restoring the folder through its hidden member row's own "show
        // again" also clears the folder hide, and the hidden row comes back.
        page.SetHidden(Row(hidden, "V2"), false);
        page.SetSectionHidden(Ui29LegacyWorld.OldEmpty, false);
        page.SetHidden(Row(hidden, "ThemeType"), false);
        var restored = page.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(page.HostLayout.HiddenSections, Is.Empty);
            Assert.That(Row(restored, "V2").IsVisible, Is.True);
            Assert.That(Row(restored, "V2").SectionId, Is.EqualTo(Ui29LegacyWorld.VideoOne));
            Assert.That(Row(restored, "custom-section:" + Ui29LegacyWorld.OldEmpty).IsVisible, Is.True);
            Assert.That(Row(restored, "ThemeType").IsVisible, Is.True);
            Assert.That(Row(restored, "ThemeType").Section, Is.EqualTo("DeskBoard"));
            Assert.That(Row(restored, "ThemeType").Category, Is.EqualTo("Appearance"));
            Assert.That(restored.Count(o => o.Key.StartsWith("custom-section:")), Is.EqualTo(2),
                "restoring must not duplicate placeholders");
        });
    }

    [Test]
    public void OldFormatJsonFixtureFromDiskProjectsExactlyLikeTheInMemoryOldWorld()
    {
        var fixturePath = Path.Combine(
            TestContext.CurrentContext.TestDirectory, "fixtures", "ui29-old-mixed-settings-layout.json");
        Assert.That(File.Exists(fixturePath), Is.True, "old-format fixture missing: " + fixturePath);
        var fixtureBytes = File.ReadAllBytes(fixturePath);
        var fromDisk = SettingsLayoutStore.LoadFrom(fixturePath);
        Assert.That(fromDisk.CategoryOrder, Is.EqualTo(Ui29LegacyWorld.OldLayout().CategoryOrder),
            "the checked-in old-format fixture must load without losing legacy keys");

        var diskPage = NewPage(fromDisk);
        var diskOptions = diskPage.HostRebuildProjected(Ui29LegacyWorld.Build());
        var diskSnapshot = Snapshot(diskOptions, diskPage);
        var diskView = diskPage.HostDisplayedCategories();
        var captured = System.Text.Json.JsonSerializer.Serialize(
            fromDisk, SettingsLayoutJsonContext.Default.SettingsLayout);

        var memoryPage = NewPage(Ui29LegacyWorld.OldLayout());
        var memoryOptions = memoryPage.HostRebuildProjected(Ui29LegacyWorld.Build());
        Assert.Multiple(() =>
        {
            Assert.That(diskSnapshot, Is.EqualTo(Snapshot(memoryOptions, memoryPage)));
            Assert.That(diskView, Is.EqualTo(memoryPage.HostDisplayedCategories()));
            Assert.That(File.ReadAllBytes(fixturePath), Is.EqualTo(fixtureBytes),
                "projecting the fixture must not rewrite the fixture file");
            Assert.That(captured, Is.EqualTo(System.Text.Json.JsonSerializer.Serialize(
                Ui29LegacyWorld.OldLayout(), SettingsLayoutJsonContext.Default.SettingsLayout)));
        });
    }

    private static List<string> Snapshot(IEnumerable<Option> options, SettingsPage page) =>
        options.Select(o => string.Join("|",
                o.Key, o.Category, o.Section ?? "", o.SectionId ?? "",
                o.IsVisible, o.IsHiddenByUser, o.IsHiddenSection, o.IsCustomSection,
                page.HostScopeCategory(o), page.HostSectionPresentation(o.SectionId ?? "")))
            .ToList();
}
