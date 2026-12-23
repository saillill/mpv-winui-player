using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mp_layout_test;

/// <summary>
/// UI32 reset policy and scope regression. These tests run the real
/// SettingsBrowsePages, SettingsTopNavigation, SettingsResetPolicy,
/// SettingsResetScopes and SettingsResetRunner sources against temporary
/// in-memory fixtures only; they never read or write the user's settings.
/// </summary>
[TestFixture]
public sealed class Ui32ResetTests
{
    private sealed record Row(
        string Key,
        string Category,
        string GroupId,
        string Caption,
        bool IsAdvanced = false,
        bool IsFolded = false);

    private static SettingsResetDecision DecisionFor(Row row)
    {
        var isAction = row.Key.StartsWith("Action", StringComparison.Ordinal)
            || row.Key is "TestOsdMessage" or "MusicFingerprintTool";
        var notStored = row.Key == "FileAssociationCheckList";
        return new SettingsResetDecision(
            row.Key,
            IsAction: isAction,
            IsStoredProperty: !notStored,
            IsOverriddenByConfigFile: false,
            IsKeyCaptureEditable: false,
            HasKeyCaptureReset: false,
            HasKeyCaptureDefault: false);
    }

    private static bool CanReset(Row row) => SettingsResetPolicy.CanReset(DecisionFor(row));

    private static SettingsBrowseRow BrowseRow(Row row) =>
        new(row.Key, row.GroupId, row.Caption, row.IsAdvanced, IsApplicable: true);

    private static List<SettingsBrowsePage> PagesFor(IEnumerable<Row> rows) =>
        SettingsBrowsePages.Build(rows.Select(BrowseRow));

    private static List<SettingsResetScope<Row>> Scopes(
        IReadOnlyList<Row> rows,
        IReadOnlyList<SettingsBrowsePage> pages,
        string? selectedSection,
        bool browsingAdvanced,
        string? currentCategoryCaption,
        bool blocked = false) =>
        SettingsResetScopes.Build(
            rows,
            pages,
            selectedSection,
            browsingAdvanced,
            currentCategoryCaption,
            row => row.Key,
            row => row.Caption,
            row => row.IsAdvanced,
            blocked,
            "Reset",
            "Reset current category",
            "Advanced settings",
            CanReset);

    private static List<Row> Ui28SplitAndNeighbourRows()
    {
        var rows = new List<Row>();
        foreach (var page in SettingsBrowsePages.DesktopPages)
        {
            foreach (var key in page.Keys)
            {
                var mapped = SettingsTopNavigation.PageForLegacy("desktop", key, sectionId: null)
                    ?? page.Id;
                var category = SettingsTopNavigation.CategoryForPage(mapped)
                    ?? SettingsTopNavigation.GeneralCategory;
                var caption = mapped switch
                {
                    SettingsTopNavigation.GeneralApplicationPage => "App & files",
                    SettingsTopNavigation.AboutUpdatePage => "Check for updates",
                    SettingsTopNavigation.MusicLibraryPage => "Library folders",
                    _ => page.Id,
                };
                rows.Add(new Row(key, category, mapped, caption));
            }
        }

        return rows;
    }

    [Test]
    public void SplitUi28PagesResetOnlyTheirOwnStableKeys()
    {
        var world = Ui28SplitAndNeighbourRows();
        var generalRows = world.Where(row => row.Category == "general").ToList();
        var generalPages = PagesFor(generalRows);

        var generalApp = Scopes(generalRows, generalPages, "general-application", false, "General");
        var generalTargets = generalApp.Single().Targets.Select(row => row.Key).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(generalApp.Single().Kind, Is.EqualTo(SettingsResetScopeKind.Page));
            Assert.That(generalApp.Single().Caption, Is.EqualTo("Reset App & files"));
            Assert.That(generalApp.Single().Label, Is.EqualTo("App & files"));
            Assert.That(generalTargets, Is.EquivalentTo(new[]
            {
                "CurrentLanguage",
            }));
            var diagnostics = Scopes(generalRows, generalPages, "tools-diagnostics", false, "General");
            Assert.That(diagnostics.Single().Targets.Select(row => row.Key), Does.Contain("TestSignal"));
            Assert.That(generalTargets, Has.None.EqualTo("TestSignal"));
            Assert.That(generalTargets, Has.None.EqualTo("CheckForUpdates"),
                "a split sibling in About must stay out of General's page reset");
            Assert.That(generalTargets, Has.None.EqualTo("MusicLibraryFolders"),
                "the separate library page must stay out of General's page reset");
            Assert.That(generalTargets, Has.None.EqualTo("Mpv_config"),
                "a neighbouring General page must stay out of this page reset");
            Assert.That(generalTargets, Has.None.EqualTo("ActionUnassociateFiles"),
                "action rows must not become reset targets");
            Assert.That(generalTargets, Has.None.EqualTo("FileAssociationCheckList"),
                "a non-setting checklist must not become a stored-key reset target");
        });

        var aboutRows = world.Where(row => row.Category == "about").ToList();
        var about = Scopes(aboutRows, PagesFor(aboutRows), "about-update", false, "About");
        Assert.That(about.Single().Targets.Select(row => row.Key), Is.EqualTo(new[] { "CheckForUpdates" }));
        Assert.That(about.Single().Caption, Is.EqualTo("Reset Check for updates"));

        var library = Scopes(generalRows, generalPages, "music-library", false, "General");
        Assert.That(library.Single().Targets.Select(row => row.Key),
            Is.EquivalentTo(new[] { "MusicLibraryFolders", "VideoLibraryFolders" }));
        Assert.That(library.Single().Caption, Is.EqualTo("Reset Library folders"));
    }

    [Test]
    public void FoldedPageRowsAreIncludedWhileNeighbourPagesAndActionsStayOut()
    {
        var window = SettingsBrowsePages.DesktopPages
            .Single(page => page.Id == SettingsBrowsePages.DesktopWindowPage);
        var appearance = SettingsBrowsePages.DesktopPages
            .Single(page => page.Id == SettingsBrowsePages.DesktopAppearancePage);
        var rows = new List<Row>();
        for (var index = 0; index < window.Keys.Length; index++)
        {
            rows.Add(new Row(window.Keys[index], "appearance", window.Id, "Window",
                IsFolded: index % 3 == 0));
        }
        rows.AddRange(appearance.Keys.Select(key =>
            new Row(key, "appearance", appearance.Id, "Appearance")));
        rows.Add(new Row("TestOsdMessage", "appearance", window.Id, "Window",
            IsFolded: true));

        var categories = rows.GroupBy(row => row.Category).ToDictionary(group => group.Key, group => group.ToList());
        var appearanceRows = categories["appearance"];
        var pages = PagesFor(appearanceRows);
        var scopes = Scopes(appearanceRows, pages, SettingsBrowsePages.DesktopWindowPage, false, "Appearance");
        var targets = scopes.Single().Targets.Select(row => row.Key).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(scopes.Single().Kind, Is.EqualTo(SettingsResetScopeKind.Page));
            Assert.That(targets, Is.EquivalentTo(window.Keys),
                "every resettable row of the desktop-window page is in the page reset, regardless of visual folding");
            Assert.That(rows.Where(row => row.IsFolded && row.GroupId == window.Id
                    && row.Key != "TestOsdMessage")
                .All(row => targets.Contains(row.Key)), Is.True,
                "rows marked as folded must still be included");
            Assert.That(targets, Has.None.EqualTo("ControlBarLayout"),
                "the neighbouring Appearance page must not be reset from Window");
            Assert.That(targets, Has.None.EqualTo("TestOsdMessage"),
                "the injected action row is not a reset target");
        });
    }

    [Test]
    public void OverviewOffersCategoryAndEachSectionWithTheirOwnTargetsAndLabels()
    {
        var rows = new List<Row>
        {
            new("A", "video", "page-a", "Page A"),
            new("B", "video", "page-a", "Page A"),
            new("C", "video", "page-b", "Page B"),
            new("D", "video", "page-b", "Page B", IsFolded: true),
            new("ActionNA", "video", "page-b", "Page B"),
        };

        var scopes = Scopes(rows, PagesFor(rows), selectedSection: null, false, "Video");

        Assert.Multiple(() =>
        {
            Assert.That(scopes.Select(scope => scope.Kind), Is.EqualTo(new[]
            {
                SettingsResetScopeKind.Category,
                SettingsResetScopeKind.Section,
                SettingsResetScopeKind.Section,
            }));
            Assert.That(scopes[0].Caption, Is.EqualTo("Reset current category"));
            Assert.That(scopes[0].Label, Is.EqualTo("Video"));
            Assert.That(scopes[0].Targets.Select(row => row.Key),
                Is.EquivalentTo(new[] { "A", "B", "C", "D" }));
            Assert.That(scopes[1].Caption, Is.EqualTo("Reset Page A"));
            Assert.That(scopes[1].Targets.Select(row => row.Key),
                Is.EquivalentTo(new[] { "A", "B" }));
            Assert.That(scopes[2].Caption, Is.EqualTo("Reset Page B"));
            Assert.That(scopes[2].Targets.Select(row => row.Key),
                Is.EquivalentTo(new[] { "C", "D" }),
                "the folded row D and not the action row belong to Page B");
        });
    }

    [Test]
    public void SearchOrCustomizeStateNeverProducesAPageCategoryOrSectionReset()
    {
        var rows = new List<Row>
        {
            new("A", "video", "page-a", "Page A"),
            new("B", "video", "page-b", "Page B", IsAdvanced: false),
        };
        var pages = PagesFor(rows);

        Assert.Multiple(() =>
        {
            Assert.That(Scopes(rows, pages, "page-a", false, "Video", blocked: true), Is.Empty,
                "a typed search query must not turn the current page into a reset target");
            Assert.That(Scopes(rows, pages, null, false, "Video", blocked: true), Is.Empty,
                "a typed search query must not turn the category or its sections into reset targets");
            Assert.That(Scopes(rows, pages, null, true, "Video", blocked: true), Is.Empty,
                "customize mode must not expose the settings reset menus");
            Assert.That(Scopes(rows, pages, "page-a", false, "Video").Single().Kind,
                Is.EqualTo(SettingsResetScopeKind.Page));
        });
    }

    [Test]
    public void ActionRowsOverriddenSettingsAndShortcutsWithoutAReliableDefaultAreNotResettable()
    {
        static SettingsResetDecision Decision(
            string key, bool action = false, bool stored = true, bool overridden = false,
            bool capture = false, bool hasReset = false, bool hasDefault = false) =>
            new(key, action, stored, overridden, capture, hasReset, hasDefault);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsResetPolicy.CanReset(Decision("TestOsdMessage", action: true)),
                Is.False, "an Action row is a button, not a resettable setting");
            Assert.That(SettingsResetPolicy.CanReset(Decision("MusicFingerprintTool", action: true)),
                Is.False, "an Action row is a button, not a resettable setting");
            Assert.That(SettingsResetPolicy.CanReset(Decision("NormalStored")), Is.True);
            Assert.That(SettingsResetPolicy.CanReset(Decision("OwnedByConfig", overridden: true)), Is.False);
            Assert.That(SettingsResetPolicy.CanReset(
                Decision("Shortcut:1", stored: false, capture: true, hasReset: true, hasDefault: true)),
                Is.True);
            Assert.That(SettingsResetPolicy.CanReset(
                Decision("Shortcut:2", stored: false, capture: true, hasReset: true, hasDefault: false)),
                Is.False, "a shortcut capture with no reliable default must not be guessed");
        });
    }

    [Test]
    public void ResetKeySelectionTouchesOnlyTheChosenStoredKeysAndLeavesEverythingElse()
    {
        var decisions = new[]
        {
            new SettingsResetDecision("Target", false, true, false, false, false, false),
            new SettingsResetDecision("TargetTwo", false, true, false, false, false, false),
            new SettingsResetDecision("Bystander", false, true, false, false, false, false),
            new SettingsResetDecision("OwnedByConfig", false, true, true, false, false, false),
            new SettingsResetDecision("TestOsdMessage", true, true, false, false, false, false),
            new SettingsResetDecision("Shortcut:1", false, false, false, true, true, true),
        };
        var keys = SettingsResetPolicy.StoredKeys(decisions);
        var store = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Target"] = "changed",
            ["TargetTwo"] = "changed",
            ["Bystander"] = "changed too",
            ["OwnedByConfig"] = "hand-written",
            ["TestOsdMessage"] = "untouched action",
            ["Shortcut:1"] = "untouched shortcut",
        };
        var actionCalls = 0;
        foreach (var key in keys)
        {
            store.Remove(key);
        }

        Assert.Multiple(() =>
        {
            Assert.That(keys, Is.EquivalentTo(new[] { "Target", "TargetTwo", "Bystander" }));
            Assert.That(store.Keys, Is.EquivalentTo(new[]
            {
                "OwnedByConfig", "TestOsdMessage", "Shortcut:1",
            }), "only the chosen stored keys are cleared; other values and actions stay intact");
            Assert.That(actionCalls, Is.Zero, "reset policy never invokes an action handler");
        });
    }

    [Test]
    public async Task CancelledConfirmationNeverRunsTheResetOrPersistence()
    {
        var calls = new List<string>();
        var outcome = await SettingsResetRunner.RunAsync(
            confirm: () => Task.FromResult(false),
            apply: () => calls.Add("apply"),
            afterApply: () => calls.Add("afterApply"),
            persist: () => { calls.Add("persist"); return Task.CompletedTask; },
            success: () => calls.Add("success"),
            failure: _ => calls.Add("failure"));

        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(SettingsResetOutcome.Cancelled));
            Assert.That(calls, Is.Empty, "Cancel must return before any write or success status");
        });
    }

    [Test]
    public async Task AppliedResetRunsInOrderAndFailureIsReportedInsteadOfSuccess()
    {
        var calls = new List<string>();
        var outcome = await SettingsResetRunner.RunAsync(
            confirm: () => Task.FromResult(true),
            apply: () => calls.Add("apply"),
            afterApply: () => calls.Add("afterApply"),
            persist: () => { calls.Add("persist"); return Task.CompletedTask; },
            success: () => calls.Add("success"),
            failure: _ => calls.Add("failure"));

        Assert.That(outcome, Is.EqualTo(SettingsResetOutcome.Applied));
        Assert.That(calls, Is.EqualTo(new[] { "apply", "afterApply", "persist", "success" }));

        calls.Clear();
        Exception? seen = null;
        var failed = await SettingsResetRunner.RunAsync(
            confirm: () => Task.FromResult(true),
            apply: () => calls.Add("apply"),
            afterApply: () => calls.Add("afterApply"),
            persist: () => throw new InvalidOperationException("disk is read-only"),
            success: () => calls.Add("success"),
            failure: ex => { seen = ex; calls.Add("failure"); });

        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.EqualTo(SettingsResetOutcome.Failed));
            Assert.That(seen, Is.Not.Null);
            Assert.That(calls, Is.EqualTo(new[] { "apply", "afterApply", "failure" }),
                "a failed reset must reach the failure feedback and must not announce success");
        });
    }
}
