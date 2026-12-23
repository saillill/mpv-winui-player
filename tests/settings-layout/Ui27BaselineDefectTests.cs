using mpv_winui;
using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Platform.FileSystem;
using HostAppContext = mpv_winui.AppContext;

namespace mp_layout_test;

/// <summary>
/// UI27 regressions against the real layout edit/projection code. Every test
/// uses a fresh temp "config" root; nothing here reads or writes the product
/// %LOCALAPPDATA% config directory.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class Ui27BaselineDefectTests
{
    private string _root = string.Empty;
    private string LayoutPath => Path.Combine(_root, "mpv", "settings-layout.json");

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-ui27-layout-tests", Guid.NewGuid().ToString("N"));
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

    private SettingsPage NewPage()
    {
        var page = new SettingsPage();
        page.HostReset(_root);
        page.HostRebuild();
        return page;
    }

    private static string[] KeysOf(IEnumerable<Option> options, string category) =>
        options.Where(o => o.Category == category).Select(o => o.Key).ToArray();

    // ---- defect 1: StoreOrder rewrites the whole list from a filtered view ----

    [Test]
    public void ReorderInOneCategoryKeepsOtherCategoriesAndRoundTrips()
    {
        var page = NewPage();
        page.StoreOrder(["P3", "P1", "P2"]);

        var after = page.HostRebuild();
        Assert.That(KeysOf(after, LayoutFixture.Program), Is.EqualTo(new[] { "P3", "P1", "P2" }));
        Assert.That(KeysOf(after, LayoutFixture.Video), Is.EqualTo(new[] { "V1", "V2", "V3", "V4", "V5", "VU" }));

        var reopened = new SettingsPage();
        var again = reopened.HostRebuild();
        Assert.That(KeysOf(again, LayoutFixture.Program), Is.EqualTo(new[] { "P3", "P1", "P2" }),
            "a reopened page must read the persisted order back from the temp layout file");
        Assert.That(KeysOf(again, LayoutFixture.Video), Is.EqualTo(new[] { "V1", "V2", "V3", "V4", "V5", "VU" }));
    }

    [Test]
    public void ReorderInsideVideoFolderKeepsProgramAndRowsOutsideThePane()
    {
        var page = NewPage();
        page.StoreOrder(["P3", "P1", "P2"]);
        page.HostRebuild();

        // Folder pane: Video image members, then the unfiled video rows.
        page.StoreOrder(["V5", "V3", "V4", "VU"]);

        var after = page.HostRebuild();
        Assert.That(KeysOf(after, LayoutFixture.Program), Is.EqualTo(new[] { "P3", "P1", "P2" }));
        Assert.That(KeysOf(after, LayoutFixture.Video), Is.EqualTo(new[] { "V1", "V2", "V5", "V3", "V4", "VU" }),
            "rows outside the folder pane must keep their saved relative order");
    }

    [Test]
    public void ReorderWithHiddenRowKeepsItsOrderSlotAndRestoresIt()
    {
        var page = NewPage();
        page.SetHidden(page.Settings.Single(o => o.Key == "V4"), true);
        page.HostRebuild();

        // "Show hidden" off: the list only contains the visible rows.
        page.StoreOrder(["V1", "V2", "V5", "V3", "VU"]);
        Assert.That(page.HostLayout.Order, Does.Contain("V4"), "a hidden row must not be dropped from the stored order");

        page.SetHidden(page.Settings.Single(o => o.Key == "V4"), false);
        var after = page.HostRebuild();
        Assert.That(after.Select(o => o.Key), Does.Contain("V4"));
        Assert.That(KeysOf(after, LayoutFixture.Video), Is.EqualTo(new[] { "V1", "V2", "V5", "V4", "V3", "VU" }));
    }

    // ---- defect 2: duplicate folder id reuses another category's record ----

    [Test]
    public void SameFolderNameInTwoCategoriesGetsDistinctIdsAndKeepsBothFolders()
    {
        var page = NewPage();
        page.CreateSection("video", "Shared");
        var videoFolder = page.HostLayout.CustomSections.Single();
        page.MoveRowToSection("V3", videoFolder.Id);
        page.HostRebuild();

        page.CreateSection("subtitles", "Shared");

        Assert.That(page.HostLayout.CustomSections, Has.Count.EqualTo(2),
            "creating a same-named folder in another category must not replace the first folder");
        var folders = page.HostLayout.CustomSections;
        Assert.That(folders.Select(s => s.CategoryKey).OrderBy(s => s), Is.EqualTo(new[] { "subtitles", "video" }));
        Assert.That(folders.Select(s => s.Id).Distinct().Count(), Is.EqualTo(2));

        var after = page.HostRebuild();
        Assert.That(after.Single(o => o.Key == "V3").Section, Is.EqualTo("Shared"));
        Assert.That(after.Single(o => o.Key == "V3").Category, Is.EqualTo(LayoutFixture.Video));
        Assert.That(after.Any(o => o.Key == "custom-section:" + videoFolder.Id), Is.False,
            "a populated folder must not also emit an empty-folder placeholder");
        var subtitleFolder = folders.Single(s => s.CategoryKey == "subtitles");
        Assert.That(after.Any(o => o.Key == "custom-section:" + subtitleFolder.Id), Is.True);
    }

    [Test]
    public void CreatingTheSameFolderAgainInItsOwnCategoryDoesNotClobberItsRename()
    {
        var page = NewPage();
        page.CreateSection("video", "Board");
        var id = page.HostLayout.CustomSections.Single().Id;
        page.HostLayout.CustomSections.Single().DisplayName = "My board";
        page.SaveLayout();

        page.CreateSection("video", "Board");

        Assert.That(page.HostLayout.CustomSections, Has.Count.EqualTo(1));
        Assert.That(page.HostLayout.CustomSections.Single().DisplayName, Is.EqualTo("My board"));
    }

    // ---- defect 3: tree MoveSection counts pane-only columns that are not tree nodes ----

    [Test]
    public void MoveSectionFromTreeSwapsWithTheNextTreeFolderNotAnInvisibleColumn()
    {
        var page = NewPage();
        page.CurrentCategory = LayoutFixture.Video;
        page.CreateSection("video", "Column", paneOnly: true);
        var columnId = page.HostLayout.CustomSections.Single().Id;
        page.MoveRowToSection("V3", columnId);
        page.StoreSectionOrder(["SectionVideoDecode", columnId, "SectionVideoImage"]);
        page.HostRebuild();

        Assert.That(page.HostLayout.FindSection(columnId)!.PaneOnly, Is.True);
        Assert.That(VisibleToTree(page, "Video"), Is.EquivalentTo(new[] { "SectionVideoImage", "SectionVideoDecode" }));

        // The tree shows Decode then Image. "Move up" on Image must put it above Decode.
        page.MoveSection("SectionVideoImage", -1, LayoutFixture.Video);
        var after = page.HostRebuild();

        Assert.That(TreeVisibleSections(after.Where(o => o.Category == LayoutFixture.Video), page.HostLayout),
            Is.EqualTo(new[] { "SectionVideoImage", "SectionVideoDecode" }));
        Assert.That(after.Single(o => o.Key == "V3").SectionId, Is.EqualTo(columnId),
            "the pane-only column and its card must stay untouched by a tree folder move");
    }

    [Test]
    public void PaneHeadingMoveSectionStillMovesPaneOnlyColumns()
    {
        var page = NewPage();
        page.CurrentCategory = LayoutFixture.Video;
        page.CreateSection("video", "Column", paneOnly: true);
        var columnId = page.HostLayout.CustomSections.Single().Id;
        page.MoveRowToSection("V3", columnId);
        page.StoreSectionOrder(["SectionVideoDecode", columnId, "SectionVideoImage"]);
        page.HostRebuild();

        page.MoveSection(columnId, -1);
        var after = page.HostRebuild();

        Assert.That(SectionsOfVisibleCategory(after, page.HostLayout, "Video"),
            Is.EqualTo(new[] { columnId, "SectionVideoDecode", "SectionVideoImage" }));
    }

    // ---- defect 4: built-in folder rename is stored but rows keep old caption ----

    [Test]
    public void BuiltInFolderRenameReachesRowCaptionsAndClearingRestoresBuiltIn()
    {
        var page = NewPage();
        page.HostLayout.Entries["section-label:SectionVideoImage"] = new SettingsLayoutEntry
        {
            Label = "Picture tuning",
            Scope = RenameScopes.All,
        };
        page.SaveLayout();

        var renamed = page.HostRebuild();
        Assert.That(renamed.Where(o => o.SectionId == "SectionVideoImage").Select(o => o.Section).Distinct(),
            Is.EqualTo(new[] { "Picture tuning" }));
    }

    // ---- defect 5: DeleteSection leaves phantom empty entries ----

    [Test]
    public void DeleteCustomSectionRestoresRowsAndLeavesNoEmptyEntries()
    {
        var page = NewPage();
        page.CreateSection("video", "Board");
        var id = page.HostLayout.CustomSections.Single().Id;
        page.MoveRowToSection("V3", id);
        page.MoveRowToSection("V4", id);
        page.HostRebuild();

        page.DeleteSection(id);

        Assert.That(page.HostLayout.CustomSections, Is.Empty);
        Assert.That(page.HostLayout.Entries.ContainsKey("V3"), Is.False,
            "clearing the only field of an entry must prune it instead of leaving an empty dictionary item");
        Assert.That(page.HostLayout.Entries.ContainsKey("V4"), Is.False);
        var after = page.HostRebuild();
        var v3 = after.Single(o => o.Key == "V3");
        Assert.That(v3.SectionId, Is.EqualTo("SectionVideoImage"));
        Assert.That(v3.Section, Is.EqualTo("Video image"));
        Assert.That(v3.IsCustomSection, Is.False);
        Assert.That(File.Exists(LayoutPath), Is.False, "an emptied layout should remove its override file");
    }

    // ---- defect 6: MoveRowToSection accepts unrelated/unknown keys and no-ops ----

    [Test]
    public void MoveRowToSectionRejectsOtherCategoryAndUnknownTargets()
    {
        var page = NewPage();
        page.CreateSection("subtitles", "Reading");
        var subtitleFolder = page.HostLayout.CustomSections.Single().Id;
        var before = File.ReadAllBytes(LayoutPath);

        page.MoveRowToSection("V1", subtitleFolder);

        Assert.That(page.HostLayout.Entries.ContainsKey("V1"), Is.False,
            "a Video row must not be assigned to a Subtitles folder");
        Assert.That(File.ReadAllBytes(LayoutPath), Is.EqualTo(before));

        page.MoveRowToSection("NoSuchRow", subtitleFolder);
        Assert.That(page.HostLayout.Entries.ContainsKey("NoSuchRow"), Is.False);

        page.MoveRowToSection("V3", "SectionVideoImage");
        Assert.That(page.HostLayout.Entries.ContainsKey("V3"), Is.False,
            "dropping a row into the folder it already belongs to is not an edit");
    }

    private static string[] TreeVisibleSections(IEnumerable<Option> options, SettingsLayout layout) =>
        options.Where(o => o.SectionId is not null && layout.FindSection(o.SectionId)?.PaneOnly != true)
            .Select(o => o.SectionId!).Distinct(StringComparer.Ordinal).ToArray();

    private static string[] VisibleToTree(SettingsPage page, string category) =>
        TreeVisibleSections(page.Settings.Where(o => o.Category == category), page.HostLayout);

    private static string[] SectionsOfVisibleCategory(IEnumerable<Option> options, SettingsLayout layout, string category) =>
        options.Where(o => o.Category == category && o.SectionId is not null)
            .Select(o => o.SectionId!).Distinct(StringComparer.Ordinal).ToArray();
}
