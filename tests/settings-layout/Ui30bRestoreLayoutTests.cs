using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Platform.FileSystem;
using HostAppContext = mpv_winui.AppContext;

namespace mp_layout_test;

/// <summary>
/// UI30b F2 shared restore seam and draft-bound state checks, executed against
/// the real layout, draft and JSON store code in per-test temp roots.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class Ui30bRestoreLayoutTests
{
    private string _root = string.Empty;
    private string LayoutPath => Path.Combine(_root, "mpv", "settings-layout.json");

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-ui30b-restore-tests", Guid.NewGuid().ToString("N"));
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

    private SettingsPage NewPage(SettingsLayout layout)
    {
        var page = new SettingsPage();
        page.HostReset(_root);
        page.HostSetLayout(layout);
        return page;
    }

    private static List<Option> Rebuild(SettingsPage page) =>
        page.HostRebuildProjected(Ui29LegacyWorld.Build());

    private static SettingsLayout HiddenLegacyAndCustomLayout()
    {
        var layout = Ui29LegacyWorld.OldLayout();
        layout.CustomCategories.Add(new CustomCategory
        {
            Id = "cat:hidden",
            Name = "Hidden custom",
            Glyph = "\uE8B7",
        });
        // old aliases (desktop + program both project to general), a legacy
        // hidden built-in (audio), a hidden user category, and both a popu-
        // lated and an empty hidden folder.
        layout.HiddenCategories = ["desktop", "program", "audio", "cat:hidden"];
        layout.HiddenSections = [Ui29LegacyWorld.OldEmpty, Ui29LegacyWorld.VideoOne];
        return layout;
    }

    [Test]
    public void RestoreEntryStateRequiresHiddenCategoriesOrHiddenSections()
    {
        var page = NewPage(new SettingsLayout());
        Assert.That(page.HasHiddenLayoutEntries, Is.False, "nothing hidden means no restore placeholder");

        page.SetCategoryHidden("audio", true);
        Assert.That(page.HasHiddenLayoutEntries, Is.True);
        page.RestoreHiddenCategories();
        Assert.That(page.HasHiddenLayoutEntries, Is.False);

        page.SetSectionHidden("SectionVideoDecode", true);
        Assert.That(page.HasHiddenLayoutEntries, Is.True);
        page.RestoreHiddenSections();
        Assert.That(page.HasHiddenLayoutEntries, Is.False);
    }

    [Test]
    public void SharedRestoreActionClearsLegacyAliasesAndCustomCategoryWithUndoRedoSaveReopen()
    {
        var layout = HiddenLegacyAndCustomLayout();
        var page = NewPage(layout);
        Assert.That(page.SaveLayout(), Is.True);
        page.HostSetCustomizeMode(true);
        var initialCategories = layout.HiddenCategories.ToList();
        var initialSections = layout.HiddenSections.ToList();
        var categoryOrder = layout.CategoryOrder.ToList();
        var sectionOrder = layout.SectionOrder.ToList();
        var sectionCount = layout.CustomSections.Count;
        var categoryCount = layout.CustomCategories.Count;
        var initiallyProjected = Rebuild(page);
        var beforeVisible = page.HostDisplayedCategories();

        Assert.Multiple(() =>
        {
            Assert.That(page.HasHiddenLayoutEntries, Is.True);
            Assert.That(beforeVisible, Does.Not.Contain("general").And.Not.Contain("audio").And.Not.Contain("cat:hidden"));
            Assert.That(beforeVisible, Does.Contain("cat:mine"));
            Assert.That(Row(initiallyProjected, "V2").IsVisible, Is.False);
        });

        var draft = new LayoutDraft();
        draft.Begin(layout);

        // Exactly the tree-toolbar click: EditLayout pushes, runs the shared
        // restore pair, commits, then the page rebuilds.
        page.HostEdit(draft, page.RestoreHiddenLayout);
        var restored = Rebuild(page);

        Assert.Multiple(() =>
        {
            Assert.That(layout.HiddenCategories, Is.Empty);
            Assert.That(layout.HiddenSections, Is.Empty);
            Assert.That(page.HasHiddenLayoutEntries, Is.False);
            Assert.That(page.HostDisplayedCategories(), Does.Contain("general").And.Contain("audio").And.Contain("cat:hidden"));
            Assert.That(page.HostDisplayedCategories(), Does.Contain("cat:mine"));
            Assert.That(page.HostDisplayedCategories().Count, Is.EqualTo(11 + 2));
            Assert.That(Row(restored, "V2").IsVisible, Is.True);
            Assert.That(Row(restored, "custom-section:" + Ui29LegacyWorld.OldEmpty).IsVisible, Is.True);
            Assert.That(draft.IsDirty, Is.True);
            Assert.That(draft.CanUndo, Is.True);

            // Restoring hidden state must not reset unrelated layout content.
            Assert.That(layout.CategoryOrder, Is.EqualTo(categoryOrder));
            Assert.That(layout.SectionOrder, Is.EqualTo(sectionOrder));
            Assert.That(layout.CustomSections, Has.Count.EqualTo(sectionCount));
            Assert.That(layout.CustomCategories, Has.Count.EqualTo(categoryCount));
            Assert.That(layout.Entries.ContainsKey("category-label:desktop"), Is.True);
            Assert.That(layout.Entries["category-label:desktop"].Label, Is.EqualTo("My general"));
            Assert.That(layout.Entries["ThemeType"].SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard));
        });

        // Footer Undo: draft restores the hidden state, then saves that state.
        Assert.That(draft.Undo(layout), Is.True);
        Assert.That(page.SaveLayout(), Is.True);
        var undone = Rebuild(page);
        Assert.Multiple(() =>
        {
            Assert.That(layout.HiddenCategories, Is.EqualTo(initialCategories));
            Assert.That(layout.HiddenSections, Is.EqualTo(initialSections));
            Assert.That(page.HasHiddenLayoutEntries, Is.True);
            Assert.That(page.HostDisplayedCategories(), Is.EqualTo(beforeVisible));
            Assert.That(Row(undone, "V2").IsVisible, Is.False);
            Assert.That(draft.IsDirty, Is.False);
            Assert.That(draft.CanRedo, Is.True);
            Assert.That(SettingsLayoutStore.LoadFrom(LayoutPath).HiddenCategories, Is.EqualTo(initialCategories));
        });

        // Footer Redo: the same shared action's effect returns and is saved.
        Assert.That(draft.Redo(layout), Is.True);
        Assert.That(page.SaveLayout(), Is.True);
        var redone = Rebuild(page);
        Assert.Multiple(() =>
        {
            Assert.That(layout.HiddenCategories, Is.Empty);
            Assert.That(layout.HiddenSections, Is.Empty);
            Assert.That(page.HasHiddenLayoutEntries, Is.False);
            Assert.That(page.HostDisplayedCategories(), Does.Contain("general").And.Contain("audio").And.Contain("cat:hidden"));
            Assert.That(Row(redone, "V2").IsVisible, Is.True);
            Assert.That(draft.IsDirty, Is.True);
        });

        // Apply & exit / fresh page: the cleared hidden lists survive reopening.
        draft.AcceptBaseline();
        draft.Reset();
        page.HostSetCustomizeMode(false);
        var reopened = NewPage(SettingsLayoutStore.LoadFrom(LayoutPath));
        var reopenedOptions = Rebuild(reopened);
        Assert.Multiple(() =>
        {
            Assert.That(reopened.HasHiddenLayoutEntries, Is.False);
            Assert.That(reopened.HostLayout.HiddenCategories, Is.Empty);
            Assert.That(reopened.HostLayout.HiddenSections, Is.Empty);
            Assert.That(reopened.HostDisplayedCategories(), Does.Contain("general").And.Contain("audio").And.Contain("cat:hidden"));
            Assert.That(Row(reopenedOptions, "V2").IsVisible, Is.True);
            Assert.That(Row(reopenedOptions, "custom-section:" + Ui29LegacyWorld.OldEmpty).IsVisible, Is.True);
        });
    }

    [Test]
    public void DiscardAfterSharedRestoreWritesBackTheSessionBaselineExactly()
    {
        var layout = HiddenLegacyAndCustomLayout();
        var page = NewPage(layout);
        Assert.That(page.SaveLayout(), Is.True);
        page.HostSetCustomizeMode(true);
        var beforeBytes = File.ReadAllBytes(LayoutPath);
        var beforeCategories = layout.HiddenCategories.ToList();
        var beforeSections = layout.HiddenSections.ToList();
        Rebuild(page);
        var beforeVisible = page.HostDisplayedCategories();

        var draft = new LayoutDraft();
        draft.Begin(layout);
        page.HostEdit(draft, page.RestoreHiddenLayout);
        var afterEdit = Rebuild(page);
        Assert.Multiple(() =>
        {
            Assert.That(page.HasHiddenLayoutEntries, Is.False);
            Assert.That(afterEdit.Any(o => o.Key.StartsWith("custom-section:") && !o.IsVisible), Is.False);
            Assert.That(File.ReadAllBytes(LayoutPath), Is.Not.EqualTo(beforeBytes),
                "the live edit path writes the restored state while the draft is open");
        });

        // Same persistence order as DiscardCustomizeExit: create/write baseline
        // first, then copy it into the live object and end the draft.
        var baseline = draft.CreateBaselineCopy();
        Assert.That(baseline, Is.Not.Null);
        Assert.That(SettingsLayoutStore.TrySave(baseline!, out var error), Is.True, error);
        LayoutDraft.CopyInto(layout, baseline!);
        draft.Reset();
        page.HostSetCustomizeMode(false);
        var afterDiscard = Rebuild(page);

        Assert.Multiple(() =>
        {
            Assert.That(layout.HiddenCategories, Is.EqualTo(beforeCategories));
            Assert.That(layout.HiddenSections, Is.EqualTo(beforeSections));
            Assert.That(page.HasHiddenLayoutEntries, Is.True);
            Assert.That(page.HostDisplayedCategories(), Is.EqualTo(beforeVisible));
            Assert.That(Row(afterDiscard, "V2").IsVisible, Is.False);
            Assert.That(File.ReadAllBytes(LayoutPath), Is.EqualTo(beforeBytes));
        });

        var reopened = NewPage(SettingsLayoutStore.LoadFrom(LayoutPath));
        var reopenedOptions = Rebuild(reopened);
        Assert.Multiple(() =>
        {
            Assert.That(reopened.HasHiddenLayoutEntries, Is.True);
            Assert.That(reopened.HostDisplayedCategories(), Is.EqualTo(beforeVisible));
            Assert.That(reopened.HostDisplayedCategories(), Does.Not.Contain("general").And.Not.Contain("audio").And.Not.Contain("cat:hidden"));
            Assert.That(Row(reopenedOptions, "V2").IsVisible, Is.False);
        });
    }

    private static Option Row(IEnumerable<Option> options, string key) =>
        options.Single(o => o.Key == key);
}
