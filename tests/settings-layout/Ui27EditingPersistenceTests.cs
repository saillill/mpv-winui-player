using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Platform.FileSystem;
using HostAppContext = mpv_winui.AppContext;

namespace mp_layout_test;

/// <summary>
/// UI27 regression suite: real rename/move/order/hidden operations + the real
/// LayoutDraft and settings-layout.json store executed against a temp root.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class Ui27EditingPersistenceTests
{
    private string _root = string.Empty;
    private string LayoutPath => Path.Combine(_root, "mpv", "settings-layout.json");

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-ui27-edit-tests", Guid.NewGuid().ToString("N"));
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
            // Cleanup must not turn a passing assertion into a failure.
        }
    }

    private SettingsPage NewPage()
    {
        var page = new SettingsPage();
        page.HostReset(_root);
        page.HostRebuild();
        return page;
    }

    private static Option Row(IEnumerable<Option> options, string key) => options.Single(o => o.Key == key);

    // ---- renames ---------------------------------------------------------------

    [Test]
    public void BuiltInFolderRenameKeepsOverrideOnUnchangedSaveAndClearsCleanly()
    {
        var page = NewPage();

        page.RenameSection("SectionVideoImage", "Picture tuning", allLanguages: false);
        var opts = page.HostRebuild();
        Assert.That(opts.Where(o => o.SectionId == "SectionVideoImage").Select(o => o.Section).Distinct(),
            Is.EqualTo(new[] { "Picture tuning" }));
        Assert.That(page.HostSectionName("SectionVideoImage"), Is.EqualTo("Picture tuning"));
        var entry = page.HostLayout.Entries["section-label:SectionVideoImage"];
        Assert.That(entry.Scope, Is.EqualTo(RenameScopes.Current));
        Assert.That(entry.Language, Is.EqualTo("en-US"));

        // Re-open the rename dialog prefilled with the current caption and press Save:
        // this used to compare against the shown caption and delete the override.
        page.RenameSection("SectionVideoImage", "Picture tuning", allLanguages: false);
        Assert.That(page.HostLayout.Entries["section-label:SectionVideoImage"].Label, Is.EqualTo("Picture tuning"));
        Assert.That(page.HostRebuild().Where(o => o.SectionId == "SectionVideoImage").Select(o => o.Section).Distinct(),
            Is.EqualTo(new[] { "Picture tuning" }));

        // A language-scoped rename shows only in the language it was written for.
        HostAppContext.AppSetting.CurrentLanguage = "zh-CN";
        Assert.That(page.HostRebuild().Where(o => o.SectionId == "SectionVideoImage").Select(o => o.Section).Distinct(),
            Is.EqualTo(new[] { "Video image" }));
        HostAppContext.AppSetting.CurrentLanguage = "en-US";

        // Empty name restores the built-in caption (the dialog hint's promise).
        page.RenameSection("SectionVideoImage", "", allLanguages: false);
        Assert.That(page.HostLayout.Entries.ContainsKey("section-label:SectionVideoImage"), Is.False);
        Assert.That(page.HostRebuild().Where(o => o.SectionId == "SectionVideoImage").Select(o => o.Section).Distinct(),
            Is.EqualTo(new[] { "Video image" }));
        Assert.That(File.Exists(LayoutPath), Is.False);

        // All-languages scope wins in another language too.
        page.RenameSection("SectionVideoImage", "Photo", allLanguages: true);
        HostAppContext.AppSetting.CurrentLanguage = "zh-CN";
        Assert.That(page.HostRebuild().Where(o => o.SectionId == "SectionVideoImage").Select(o => o.Section).Distinct(),
            Is.EqualTo(new[] { "Photo" }));
        HostAppContext.AppSetting.CurrentLanguage = "en-US";
        page.RenameSection("SectionVideoImage", "Video image", allLanguages: true);
        Assert.That(page.HostLayout.Entries.ContainsKey("section-label:SectionVideoImage"), Is.False);
    }

    [Test]
    public void CustomFolderRenamePersistsAndCannotBeBlank()
    {
        var page = NewPage();
        page.CreateSection("video", "Reading");
        var id = page.HostLayout.CustomSections.Single().Id;

        page.RenameSection(id, "My reading", allLanguages: false);
        Assert.That(page.HostLayout.CustomSections.Single().DisplayName, Is.EqualTo("My reading"));
        var opts = page.HostRebuild();
        var placeholder = Row(opts, "custom-section:" + id);
        Assert.That(placeholder.Section, Is.EqualTo("My reading"));
        Assert.That(placeholder.Label, Is.EqualTo("My reading"));

        var reopened = new SettingsPage();
        Assert.That(reopened.HostRebuild().Single(o => o.Key == "custom-section:" + id).Section,
            Is.EqualTo("My reading"));

        page.RenameSection(id, "", allLanguages: false);
        Assert.That(page.HostLayout.FindSection(id)!.DisplayName, Is.EqualTo("My reading"));
        page.RenameSection(id, "Reading", allLanguages: false);
        Assert.That(page.HostLayout.FindSection(id)!.DisplayName, Is.Null);
    }

    [Test]
    public void CategoryRenameMovesRowsInStepAndClearingLeavesNoPhantomEntry()
    {
        var page = NewPage();
        page.RenameCategory("video", "Media", allLanguages: true);
        Assert.That(page.HostLayout.Entries["category-label:video"].Label, Is.EqualTo("Media"));
        Assert.That(page.HostCategoryCaption("video"), Is.EqualTo("Media"));

        var opts = page.HostRebuild();
        page.HostRenameCategoryRows([("video", page.HostCategoryCaption("video")!), ("program", "Program")]);
        page.HostApplySectionLayout(opts);
        page.HostApplyLayout(opts);
        Assert.That(opts.Where(o => o.Category == "Media").Select(o => o.Key),
            Is.EqualTo(new[] { "V1", "V2", "V3", "V4", "V5", "VU" }));
        Assert.That(opts.Any(o => o.Category == LayoutFixture.Video), Is.False);

        // Saving the existing re-name again must keep the override.
        page.RenameCategory("video", "Media", allLanguages: true);
        Assert.That(page.HostLayout.Entries["category-label:video"].Label, Is.EqualTo("Media"));

        page.RenameCategory("video", "", allLanguages: false);
        Assert.That(page.HostLayout.Entries.ContainsKey("category-label:video"), Is.False);
        Assert.That(page.HostCategoryCaption("video"), Is.EqualTo("Video"));
        Assert.That(File.Exists(LayoutPath), Is.False);
    }

    [Test]
    public void RowRenameScopesPersistAndEmptyFieldsPruneTheEntry()
    {
        var page = NewPage();
        page.RenameRow("V3", "My brightness", "Short description", allLanguages: false);
        var opts = page.HostRebuild();
        Assert.That(Row(opts, "V3").Label, Is.EqualTo("My brightness"));
        Assert.That(Row(opts, "V3").Description, Is.EqualTo("Short description"));
        Assert.That(page.HostLayout.Entries["V3"].Scope, Is.EqualTo(RenameScopes.Current));
        Assert.That(page.HostLayout.Entries["V3"].Language, Is.EqualTo("en-US"));

        HostAppContext.AppSetting.CurrentLanguage = "zh-CN";
        Assert.That(Row(page.HostRebuild(), "V3").Label, Is.EqualTo("Brightness"));
        HostAppContext.AppSetting.CurrentLanguage = "en-US";

        page.RenameRow("V3", "", "", allLanguages: false);
        Assert.That(page.HostLayout.Entries.ContainsKey("V3"), Is.False);
        Assert.That(Row(page.HostRebuild(), "V3").Label, Is.EqualTo("Brightness"));
        Assert.That(Row(page.HostRebuild(), "V3").Description, Is.Null);
        Assert.That(File.Exists(LayoutPath), Is.False);

        page.RenameRow("V3", "Shared", "Shared description", allLanguages: true);
        HostAppContext.AppSetting.CurrentLanguage = "zh-CN";
        Assert.That(Row(page.HostRebuild(), "V3").Label, Is.EqualTo("Shared"));
        Assert.That(page.HostLayout.Entries["V3"].Scope, Is.EqualTo(RenameScopes.All));
        Assert.That(page.HostLayout.Entries["V3"].Language, Is.Null);
    }

    // ---- hidden state / badge flags / search input -----------------------------

    [Test]
    public void HidingRowAndFolderFlipsTheVisibilityFlagsBrowseAndSearchRead()
    {
        var page = NewPage();
        var baseline = page.Settings.Select(o => o.Key).ToArray();
        var v2 = Row(page.Settings, "V2");

        page.SetHidden(v2, hidden: true);
        Assert.That(v2.IsVisible, Is.False);
        Assert.That(v2.IsHiddenByUser, Is.True);
        Assert.That(v2.Edit.HiddenByUser, Is.True, "the row menu must switch to its show-again caption");
        Assert.That(page.HostLayout.Entries["V2"].Hidden, Is.True);
        Assert.That(File.ReadAllText(LayoutPath), Does.Contain("\"V2\""));

        var opts = page.HostRebuild();
        v2 = Row(opts, "V2");
        Assert.That(v2.IsVisible, Is.False);
        Assert.That(v2.IsHiddenByUser, Is.True);
        Assert.That(v2.Edit.HiddenByUser, Is.True);
        var visible = opts.Where(o => o.IsVisible).Select(o => o.Key).ToList();
        Assert.That(visible, Does.Not.Contain("V2"));
        Assert.That(visible, Is.EqualTo(baseline.Where(k => k != "V2")));
        // Search and normal browsing both consume IsVisible; the hidden row must
        // stay in the model and return when it is shown again.
        Assert.That(Row(page.Settings, "V2").IsVisible, Is.False);

        page.SetHidden(Row(page.Settings, "V2"), hidden: false);
        opts = page.HostRebuild();
        v2 = Row(opts, "V2");
        Assert.That(v2.IsVisible, Is.True);
        Assert.That(v2.IsHiddenByUser, Is.False);
        Assert.That(v2.Edit.HiddenByUser, Is.False);
        Assert.That(page.HostLayout.Entries.ContainsKey("V2"), Is.False);
        Assert.That(File.Exists(LayoutPath), Is.False);

        page.SetSectionHidden("SectionVideoDecode", hidden: true);
        opts = page.HostRebuild();
        foreach (var key in new[] { "V1", "V2" })
        {
            var row = Row(opts, key);
            Assert.That(row.IsVisible, Is.False, key);
            Assert.That(row.IsHiddenByUser, Is.True, key);
            Assert.That(row.IsHiddenSection, Is.True, key);
            Assert.That(row.Edit.HiddenByUser, Is.True, key);
        }
        Assert.That(opts.Where(o => o.IsVisible).Select(o => o.Key),
            Is.EqualTo(baseline.Where(k => k != "V1" && k != "V2")));
        Assert.That(page.HostLayout.HiddenSections, Is.EqualTo(new[] { "SectionVideoDecode" }));

        page.SetSectionHidden("SectionVideoDecode", hidden: false);
        opts = page.HostRebuild();
        Assert.That(opts.Where(o => o.IsVisible).Select(o => o.Key), Is.EqualTo(baseline));
        Assert.That(opts.All(o => !o.IsHiddenByUser), Is.True);
        Assert.That(File.Exists(LayoutPath), Is.False);
    }

    [Test]
    public void HidingARowThatAlreadyBelongsToAFolderKeepsItsFolderAssignment()
    {
        var page = NewPage();
        page.CreateSection("video", "Board");
        var id = page.HostLayout.CustomSections.Single().Id;
        page.MoveRowToSection("V3", id);
        var v3 = Row(page.HostRebuild(), "V3");

        page.SetHidden(v3, hidden: true);
        var hidden = Row(page.HostRebuild(), "V3");
        Assert.That(hidden.IsHiddenByUser, Is.True);
        Assert.That(page.HostLayout.Entries["V3"].SectionId, Is.EqualTo(id));
        Assert.That(page.HostLayout.Entries["V3"].Hidden, Is.True);

        page.SetHidden(hidden, hidden: false);
        var restored = Row(page.HostRebuild(), "V3");
        Assert.That(restored.SectionId, Is.EqualTo(id));
        Assert.That(restored.Section, Is.EqualTo("Board"));
        Assert.That(restored.IsVisible, Is.True);
        Assert.That(page.HostLayout.Entries["V3"].SectionId, Is.EqualTo(id));
    }

    // ---- edit session: undo / redo / cancel / apply / discard / reopen ---------

    [Test]
    public void UndoRedoNewEditClearsRedoAndReopenReadsLiveEdits()
    {
        var page = NewPage();
        page.HostSetCustomizeMode(true);
        var draft = new LayoutDraft();
        draft.Begin(page.HostLayout);

        page.HostEdit(draft, () => page.CreateSection("video", "Board"));
        var folderId = page.HostLayout.CustomSections.Single().Id;
        page.HostEdit(draft, () => page.MoveRowToSection("V3", folderId));
        page.HostRebuild();
        Assert.That(Row(page.Settings, "V3").SectionId, Is.EqualTo(folderId));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(draft.CanUndo, Is.True);

        // Editing writes immediately; another page instance (an app reopen) sees it.
        var reopened = new SettingsPage();
        Assert.That(Row(reopened.HostRebuild(), "V3").Section, Is.EqualTo("Board"));

        // Undo the move -> the folder remains, empty, and the row is back in its built-in folder.
        Assert.That(draft.Undo(page.HostLayout), Is.True);
        Assert.That(page.SaveLayout(), Is.True);
        var afterUndo = page.HostRebuild();
        Assert.That(Row(afterUndo, "V3").SectionId, Is.EqualTo("SectionVideoImage"));
        Assert.That(afterUndo.Any(o => o.Key == "custom-section:" + folderId), Is.True);
        Assert.That(page.HostLayout.Entries.ContainsKey("V3"), Is.False);

        // Undo the create -> the layout is empty and the override file is removed.
        Assert.That(draft.Undo(page.HostLayout), Is.True);
        Assert.That(page.SaveLayout(), Is.True);
        Assert.That(page.HostLayout.IsEmpty, Is.True);
        Assert.That(File.Exists(LayoutPath), Is.False);
        Assert.That(draft.IsDirty, Is.False);
        Assert.That(draft.CanRedo, Is.True);

        // Redo twice -> back to the moved row.
        Assert.That(draft.Redo(page.HostLayout), Is.True);
        Assert.That(page.SaveLayout(), Is.True);
        Assert.That(page.HostLayout.CustomSections, Has.Count.EqualTo(1));
        Assert.That(page.HostRebuild().Any(o => o.Key == "custom-section:" + folderId), Is.True);

        Assert.That(draft.Redo(page.HostLayout), Is.True);
        Assert.That(page.SaveLayout(), Is.True);
        Assert.That(Row(page.HostRebuild(), "V3").SectionId, Is.EqualTo(folderId));
        Assert.That(draft.IsDirty, Is.True);

        // Undo once, then make a new edit: the redo branch is discarded.
        Assert.That(draft.Undo(page.HostLayout), Is.True);
        Assert.That(page.SaveLayout(), Is.True);
        page.HostEdit(draft, () => page.CreateSection("audio", "Audio extras"));
        Assert.That(draft.CanRedo, Is.False);
        Assert.That(draft.IsDirty, Is.True);

        // A cancelled exit keeps the dirty draft and the live layout exactly where they were.
        var flow = new CustomizeExitFlow();
        Assert.That(flow.Request(CustomizeExitTrigger.ExitButton, true, draft.IsDirty),
            Is.EqualTo(CustomizeExitDecision.Prompt));
        Assert.That(flow.CompletePrompt(CustomizePromptResult.Cancel), Is.EqualTo(CustomizeExitCommit.Cancel));
        Assert.That(flow.IsBusy, Is.False);
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(page.HostLayout.CustomSections.Select(s => s.Name),
            Is.EquivalentTo(new[] { "Board", "Audio extras" }));

        // Apply & exit persists, accepts the new baseline and ends the session.
        Assert.That(page.SaveLayout(), Is.True);
        draft.AcceptBaseline();
        draft.Reset();
        Assert.That(draft.IsDirty, Is.False);
        Assert.That(draft.CanUndo, Is.False);
        Assert.That(draft.CanRedo, Is.False);

        var applied = new SettingsPage();
        var appliedOpts = applied.HostRebuild();
        Assert.That(appliedOpts.Any(o => o.Key == "custom-section:" + folderId), Is.True);
        Assert.That(appliedOpts.Any(o => o.Key.StartsWith("custom-section:sec:Audio extras")), Is.True);
    }

    [Test]
    public void DiscardRestoresSessionStartOnDiskAndInMemoryAndSurvivesReopen()
    {
        var page = NewPage();
        page.HostSetCustomizeMode(true);
        var draft = new LayoutDraft();
        draft.Begin(page.HostLayout);
        page.HostEdit(draft, () => page.CreateSection("video", "Board"));
        var folderId = page.HostLayout.CustomSections.Single().Id;
        page.HostEdit(draft, () => page.MoveRowToSection("V3", folderId));
        page.SaveLayout();
        draft.AcceptBaseline();
        draft.Reset();

        // A new session starts from the applied layout.
        draft.Begin(page.HostLayout);
        var live = page.HostRebuild();
        page.HostEdit(draft, () => page.SetHidden(Row(live, "V2"), true));
        page.HostEdit(draft, () => page.RenameSection("SectionVideoImage", "Temporary name", true));
        page.HostEdit(draft, () => page.StoreOrder(["V5", "V3", "V4"]));
        page.HostRebuild();
        Assert.That(Row(page.Settings, "V2").IsVisible, Is.False);
        Assert.That(Row(page.Settings, "V5").Section, Is.EqualTo("Temporary name"));
        Assert.That(Row(page.Settings, "V3").Section, Is.EqualTo("Board"));
        Assert.That(draft.IsDirty, Is.True);

        // Discard flow (as DiscardCustomizeExit): write the baseline copy first,
        // copy it into the live instance only after the write succeeds, then reset.
        var baseline = draft.CreateBaselineCopy();
        Assert.That(baseline, Is.Not.Null);
        Assert.That(SettingsLayoutStore.TrySave(baseline!, out var error), Is.True, error);
        LayoutDraft.CopyInto(page.HostLayout, baseline!);
        draft.Reset();
        Assert.That(draft.IsDirty, Is.False);

        var afterDiscard = page.HostRebuild();
        Assert.That(Row(afterDiscard, "V2").IsVisible, Is.True);
        Assert.That(Row(afterDiscard, "V3").Section, Is.EqualTo("Board"));
        Assert.That(afterDiscard.Any(o => o.Key == "custom-section:" + folderId), Is.False);
        Assert.That(KeysOf(afterDiscard, LayoutFixture.Video), Is.EqualTo(new[] { "V3", "V1", "V2", "V4", "V5", "VU" }));

        var reopened = new SettingsPage();
        var reread = reopened.HostRebuild();
        Assert.That(Row(reread, "V2").IsVisible, Is.True);
        Assert.That(Row(reread, "V3").SectionId, Is.EqualTo(folderId));
        Assert.That(Row(reread, "V3").Section, Is.EqualTo("Board"));
        Assert.That(KeysOf(reread, LayoutFixture.Video), Is.EqualTo(new[] { "V3", "V1", "V2", "V4", "V5", "VU" }));
    }

    [Test]
    public void FailedLiveWriteKeepsDraftAndPriorFileThenRetryClearsTheFailure()
    {
        var page = NewPage();
        page.HostSetCustomizeMode(true);
        var draft = new LayoutDraft();
        draft.Begin(page.HostLayout);
        page.HostEdit(draft, () => page.CreateSection("video", "Board"));
        var before = File.ReadAllBytes(LayoutPath);

        var v2 = Row(page.Settings, "V2");
        using (var locked = new FileStream(LayoutPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            page.HostEdit(draft, () => page.SetHidden(v2, true));
            Assert.That(page.HostSaveFailed, Is.True);
            Assert.That(page.SaveFailedShown, Is.GreaterThan(0));
        }

        Assert.That(File.ReadAllBytes(LayoutPath), Is.EqualTo(before));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(v2.IsHiddenByUser, Is.True);

        Assert.That(page.SaveLayout(), Is.True);
        Assert.That(page.HostSaveFailed, Is.False);
        Assert.That(page.StatusRefreshed, Is.GreaterThan(0));
        var saved = SettingsLayoutStore.LoadFrom(LayoutPath);
        Assert.That(saved.Entries["V2"].Hidden, Is.True);
        Assert.That(saved.CustomSections.Single().Name, Is.EqualTo("Board"));
    }

    // ---- categories / section order / mixed no-loss ----------------------------

    [Test]
    public void CreateCategoryPersistsAndReAddingUpdatesInPlace()
    {
        var page = NewPage();
        page.CreateCategory("Study", "\uE8B7");
        var id = page.HostLayout.CustomCategories.Single().Id;
        Assert.That(id, Is.EqualTo("cat:Study"));
        Assert.That(page.HostLayout.CategoryOrder, Does.Contain(id));
        Assert.That(File.Exists(LayoutPath), Is.True);

        page.CreateCategory("Study", "\uE713");
        Assert.That(page.HostLayout.CustomCategories, Has.Count.EqualTo(1));
        Assert.That(page.HostLayout.CustomCategories.Single().Glyph, Is.EqualTo("\uE713"));
        Assert.That(page.HostLayout.CategoryOrder.Count(k => k == id), Is.EqualTo(1));

        var reopened = new SettingsPage();
        Assert.That(reopened.HostLayout.CustomCategories.Single().Glyph, Is.EqualTo("\uE713"));
        Assert.That(reopened.HostLayout.CategoryOrder, Does.Contain(id));
    }

    [Test]
    public void StoreSectionOrderDeduplicatesAndLeavesOtherCategoriesInTheirSlots()
    {
        var page = NewPage();
        page.HostLayout.SectionOrder = ["SectionVideoDecode", "SectionVideoImage", "SectionAudioOutput"];
        page.SaveLayout();

        page.StoreSectionOrder(["SectionVideoImage", "SectionVideoImage", "", "SectionVideoDecode"]);

        Assert.That(page.HostLayout.SectionOrder,
            Is.EqualTo(new[] { "SectionVideoImage", "SectionVideoDecode", "SectionAudioOutput" }));

        var before = page.HostLayout.SectionOrder.ToArray();
        page.StoreSectionOrder([]);
        Assert.That(page.HostLayout.SectionOrder, Is.EqualTo(before));
    }

    [Test]
    public void MixedEditsRoundTripWithEveryRealRowExactlyOnceAndExpectedVisibility()
    {
        var page = NewPage();
        var baseline = LayoutFixture.BuildFreshOptions().Select(o => o.Key).ToArray();

        page.CreateSection("video", "Board");
        var boardId = page.HostLayout.CustomSections.Single().Id;
        page.MoveRowToSection("V1", boardId);
        page.MoveRowToSection("V3", boardId);
        page.CreateSection("video", "Column", paneOnly: true);
        var columnId = page.HostLayout.CustomSections.Single(s => s.Name == "Column").Id;
        page.MoveRowToSection("V4", columnId);
        var beforeHide = page.HostRebuild();
        page.SetHidden(Row(beforeHide, "V2"), true);
        page.SetSectionHidden("SectionAudioOutput", true);
        page.RenameSection("SectionVideoImage", "Picture tuning", true);
        page.StoreOrder(["V5", "VU", "V3", "V1"]);
        page.StoreOrder(["P2", "P3", "P1"]);
        page.HostRebuild();

        var reopened = new SettingsPage();
        var opts = reopened.HostRebuild();
        var keys = opts.Select(o => o.Key).ToArray();
        Assert.That(keys.Distinct().Count(), Is.EqualTo(keys.Length), "no row may be duplicated after mixed edits");
        Assert.That(keys, Is.EquivalentTo(baseline), "no real row may be dropped or invented by mixed edits");

        Assert.That(Row(opts, "V1").SectionId, Is.EqualTo(boardId));
        Assert.That(Row(opts, "V3").SectionId, Is.EqualTo(boardId));
        Assert.That(Row(opts, "V4").SectionId, Is.EqualTo(columnId));
        Assert.That(Row(opts, "V5").Section, Is.EqualTo("Picture tuning"));
        Assert.That(Row(opts, "V2").IsVisible, Is.False);
        Assert.That(Row(opts, "A1").IsVisible, Is.False);
        Assert.That(Row(opts, "A2").IsVisible, Is.False);
        Assert.That(Row(opts, "A1").IsHiddenSection, Is.True);

        var visible = opts.Where(o => o.IsVisible).Select(o => o.Key).ToList();
        Assert.That(visible.Count, Is.EqualTo(baseline.Length - 3));
        Assert.That(visible, Does.Not.Contain("V2"));
        Assert.That(visible, Does.Not.Contain("A1"));
        Assert.That(visible, Does.Not.Contain("A2"));
        Assert.That(opts.Single(o => o.Key == "V4").Section, Is.EqualTo("Column"));
        Assert.That(opts.Single(o => o.Key == "V5").Section, Is.EqualTo("Picture tuning"));

        // The tree-visible folder order in Video now starts with the Image folder.
        var treeSections = opts.Where(o => o.Category == LayoutFixture.Video && o.SectionId is not null
                && reopened.HostLayout.FindSection(o.SectionId)?.PaneOnly != true)
            .Select(o => o.SectionId!).Distinct().ToArray();
        Assert.That(treeSections, Is.EqualTo(new[] { boardId, "SectionVideoDecode", "SectionVideoImage" }));

        // And the saved category order / row order survive a fresh page instance.
        var again = new SettingsPage().HostRebuild();
        Assert.That(KeysOf(again, LayoutFixture.Program), Is.EqualTo(new[] { "P2", "P3", "P1" }));
        var video = KeysOf(again, LayoutFixture.Video);
        Assert.That(video, Is.EquivalentTo(new[] { "V1", "V2", "V3", "V4", "V5", "VU" }),
            "hidden rows stay in the model; visibility, not removal, is what hides them");
        Assert.That(again.Where(o => o.IsVisible && o.Category == LayoutFixture.Video).Select(o => o.Key),
            Is.EquivalentTo(new[] { "V1", "V5", "V3", "V4", "VU" }));
    }

    [Test]
    public void HiddenEmptyCustomFolderPlaceholderFollowsHiddenState()
    {
        var page = NewPage();
        page.CreateSection("video", "Empty");
        var id = page.HostLayout.CustomSections.Single().Id;
        var placeholderKey = "custom-section:" + id;

        var before = Row(page.HostRebuild(), placeholderKey);
        Assert.That(before.IsVisible, Is.True);
        Assert.That(before.IsHiddenByUser, Is.False);
        Assert.That(before.IsHiddenSection, Is.False);

        page.SetSectionHidden(id, true);
        var hidden = Row(page.HostRebuild(), placeholderKey);
        Assert.That(hidden.IsVisible, Is.False, "a hidden empty folder must not leave its placeholder visible");
        Assert.That(hidden.IsHiddenByUser, Is.True);
        Assert.That(hidden.IsHiddenSection, Is.True);
        Assert.That(hidden.Edit.HiddenByUser, Is.True);
        Assert.That(page.HostLayout.HiddenSections, Is.EqualTo(new[] { id }));

        page.SetSectionHidden(id, false);
        var restored = Row(page.HostRebuild(), placeholderKey);
        Assert.That(restored.IsVisible, Is.True);
        Assert.That(restored.IsHiddenByUser, Is.False);
        Assert.That(restored.IsHiddenSection, Is.False);
    }

    [Test]
    public void ShowingARowHiddenOnlyWithItsFolderRestoresThatFolder()
    {
        var page = NewPage();
        page.SetSectionHidden("SectionVideoDecode", true);
        var opts = page.HostRebuild();
        var v1 = Row(opts, "V1");
        Assert.That(v1.IsHiddenSection, Is.True);
        Assert.That(v1.IsHiddenByUser, Is.True);
        Assert.That(v1.IsVisible, Is.False);

        // The card menu says "Show this row again"; that must actually make it visible.
        page.SetHidden(v1, hidden: false);

        Assert.That(page.HostLayout.HiddenSections, Is.Empty);
        Assert.That(page.HostLayout.Entries.ContainsKey("V1"), Is.False);
        var after = page.HostRebuild();
        foreach (var key in new[] { "V1", "V2" })
        {
            var row = Row(after, key);
            Assert.That(row.IsVisible, Is.True, key);
            Assert.That(row.IsHiddenByUser, Is.False, key);
            Assert.That(row.IsHiddenSection, Is.False, key);
        }
        Assert.That(File.Exists(LayoutPath), Is.False);
    }

    [Test]
    public void StoreTreeOrderPersistsRootAndFolderOrderAcrossReopen()
    {
        var page = NewPage();
        var categories = new[] { "video", "program", "subtitles", "audio" };
        var sections = new[]
        {
            "SectionVideoImage", "SectionVideoDecode", "SectionProgramBehavior",
            "SectionSubtitleStyle", "SectionAudioOutput",
        };

        page.StoreTreeOrder(categories, sections);

        Assert.That(page.HostLayout.CategoryOrder.Take(4), Is.EqualTo(categories));
        Assert.That(page.HostLayout.CategoryOrder.Distinct().Count(), Is.EqualTo(page.HostLayout.CategoryOrder.Count));
        Assert.That(page.HostLayout.SectionOrder, Is.EqualTo(sections));

        var after = page.HostRebuild();
        Assert.That(KeysOf(after, LayoutFixture.Video), Is.EqualTo(new[] { "V3", "V4", "V5", "V1", "V2", "VU" }));
        Assert.That(KeysOf(after, LayoutFixture.Program), Is.EqualTo(new[] { "P1", "P2", "P3" }));
        Assert.That(KeysOf(after, LayoutFixture.Subtitles), Is.EqualTo(new[] { "S1", "S2", "S3" }));

        var reopened = new SettingsPage();
        var again = reopened.HostRebuild();
        Assert.That(reopened.HostLayout.CategoryOrder.Take(4), Is.EqualTo(categories));
        Assert.That(KeysOf(again, LayoutFixture.Video), Is.EqualTo(new[] { "V3", "V4", "V5", "V1", "V2", "VU" }));
    }

    [Test]
    public void CreateCategoryRejectsCaptionsAlreadyShownByAnotherCategory()
    {
        var page = NewPage();
        page.CreateCategory("Video", "\uE8B7");
        Assert.That(page.HostLayout.CustomCategories, Is.Empty, "a custom category may not duplicate a built-in caption");
        Assert.That(File.Exists(LayoutPath), Is.False);

        page.CreateCategory("Study", "\uE8B7");
        var study = page.HostLayout.CustomCategories.Single();
        page.RenameCategory(study.Id, "Learning", allLanguages: false);
        page.CreateCategory("Learning", "\uE713");
        Assert.That(page.HostLayout.CustomCategories, Has.Count.EqualTo(1),
            "a custom category may not duplicate another user category's shown caption");
        Assert.That(page.HostLayout.CustomCategories.Single().Glyph, Is.EqualTo("\uE8B7"));

        page.CreateCategory("Study", "\uE713");
        Assert.That(page.HostLayout.CustomCategories, Has.Count.EqualTo(1));
        Assert.That(page.HostLayout.CustomCategories.Single().Glyph, Is.EqualTo("\uE713"),
            "re-adding the same user category id still updates it in place");
    }

    private static string[] KeysOf(IEnumerable<Option> options, string category) =>
        options.Where(o => o.Category == category).Select(o => o.Key).ToArray();
}
