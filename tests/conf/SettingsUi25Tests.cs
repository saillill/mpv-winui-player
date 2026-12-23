using mpv_winui.Domains.Settings.Layout;
using System.Text.Json;

namespace mpv_conf_test;

/// <summary>
/// UI25 regressions for leaving customize mode. All file writes go to a
/// unique temporary directory; the store's production path property is never
/// called by these cases.
/// </summary>
[TestFixture]
public sealed class SettingsUi25Tests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(
            Path.GetTempPath(), "mpvw-ui25-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (!Directory.Exists(_root))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Temp cleanup must not turn a passing assertion into a failure.
        }
    }

    private string TempPath(string name = "settings-layout.json") =>
        Path.Combine(_root, name);

    private static SettingsLayout SampleLayout() => new()
    {
        Order = ["SubFontSize", "Volume"],
        Entries = new Dictionary<string, SettingsLayoutEntry>(StringComparer.Ordinal)
        {
            ["SubFontSize"] = new()
            {
                Label = "字幕字号",
                Description = "说明",
                Scope = RenameScopes.All,
                Hidden = true,
                SectionId = "sec:Reading",
            },
            ["Volume"] = new()
            {
                Label = "音量",
                Scope = RenameScopes.Current,
                Language = "zh-CN",
                MpvKey = "volume",
                MpvValue = "42",
                SectionId = "sec:Reading",
            },
        },
        CategoryOrder = ["video", "audio"],
        HiddenCategories = ["osd"],
        Added =
        [
            new CustomOption
            {
                Id = "custom:keep",
                CategoryKey = "video",
                Section = "阅读",
                Label = "自定义",
                MpvKey = "volume-max",
                Kind = CustomOptionKinds.Choice,
                Choices = ["100", "120"],
                Value = "120",
            },
        ],
        SectionOrder = ["sec:Reading"],
        HiddenSections = ["SectionOsd"],
        CustomSections =
        [
            new CustomSection
            {
                Id = "sec:Reading",
                CategoryKey = "subtitles",
                Name = "Reading",
                DisplayName = "阅读",
                Scope = RenameScopes.All,
            },
        ],
        CustomCategories =
        [
            new CustomCategory
            {
                Id = "cat:Study",
                Name = "Study",
                DisplayName = "学习",
                Glyph = "\uE8B7",
            },
        ],
    };

    private static string Snapshot(SettingsLayout layout) =>
        JsonSerializer.Serialize(layout, SettingsLayoutJsonContext.Default.SettingsLayout);

    [Test]
    public void TrySaveAndLoadRoundTripEveryFieldInTempDirectory()
    {
        var path = TempPath();
        var expected = SampleLayout();

        Assert.That(SettingsLayoutStore.TrySave(expected, path, out var error), Is.True, error);
        Assert.That(error, Is.Null);
        Assert.That(File.Exists(path), Is.True);
        Assert.That(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories), Is.Empty);

        var loaded = SettingsLayoutStore.LoadFrom(path);
        Assert.That(loaded.Version, Is.EqualTo(SettingsLayout.CurrentVersion));
        Assert.That(loaded.Order, Is.EqualTo(expected.Order));
        Assert.That(loaded.CategoryOrder, Is.EqualTo(expected.CategoryOrder));
        Assert.That(loaded.HiddenCategories, Is.EqualTo(expected.HiddenCategories));
        Assert.That(loaded.SectionOrder, Is.EqualTo(expected.SectionOrder));
        Assert.That(loaded.HiddenSections, Is.EqualTo(expected.HiddenSections));
        Assert.That(loaded.Entries["SubFontSize"].Label, Is.EqualTo("字幕字号"));
        Assert.That(loaded.Entries["SubFontSize"].Hidden, Is.True);
        Assert.That(loaded.Entries["Volume"].Scope, Is.EqualTo(RenameScopes.Current));
        Assert.That(loaded.Entries["Volume"].MpvValue, Is.EqualTo("42"));
        Assert.That(loaded.Added, Has.Count.EqualTo(1));
        Assert.That(loaded.Added[0].Choices, Is.EqualTo(new[] { "100", "120" }));
        Assert.That(loaded.CustomSections[0].DisplayName, Is.EqualTo("阅读"));
        Assert.That(loaded.CustomCategories[0].DisplayName, Is.EqualTo("学习"));

        // Saving an empty layout removes the override file, as before.
        Assert.That(SettingsLayoutStore.TrySave(new SettingsLayout(), path, out error), Is.True);
        Assert.That(error, Is.Null);
        Assert.That(File.Exists(path), Is.False);

        var nested = Path.Combine(_root, "nested", "deep", "settings-layout.json");
        Assert.That(SettingsLayoutStore.TrySave(SampleLayout(), nested, out error), Is.True, error);
        Assert.That(File.Exists(nested), Is.True);
    }

    [Test]
    public void FailedWriteLeavesExistingFileIntactAndLeavesNoTemporary()
    {
        var path = TempPath();
        Assert.That(SettingsLayoutStore.TrySave(SampleLayout(), path, out _), Is.True);
        var before = File.ReadAllBytes(path);
        var changed = SampleLayout();
        changed.EntryFor("Volume").Label = "不会被写入";

        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var ok = SettingsLayoutStore.TrySave(changed, path, out var error);
            Assert.That(ok, Is.False);
            Assert.That(error, Is.Not.Null.And.Not.Empty);
        }

        Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        Assert.That(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories), Is.Empty);

        var asDirectory = Path.Combine(_root, "layout-is-a-directory");
        Directory.CreateDirectory(asDirectory);
        Assert.That(SettingsLayoutStore.TrySave(SampleLayout(), asDirectory, out var dirError), Is.False);
        Assert.That(dirError, Is.Not.Null.And.Not.Empty);

        var blocker = Path.Combine(_root, "not-a-directory");
        File.WriteAllText(blocker, "x");
        Assert.That(
            SettingsLayoutStore.TrySave(SampleLayout(), Path.Combine(blocker, "layout.json"), out _),
            Is.False);
    }

    [Test]
    public void DiscardRestoresSessionStartInMemoryAndOnDiskAfterImmediateSaves()
    {
        var path = TempPath();
        var start = new SettingsLayout
        {
            Entries = new Dictionary<string, SettingsLayoutEntry>(StringComparer.Ordinal)
            {
                ["Volume"] = new() { Label = "Base", MpvKey = "volume", MpvValue = "50" },
            },
            Order = ["Volume"],
        };
        Assert.That(SettingsLayoutStore.TrySave(start, path, out _), Is.True);

        var live = SettingsLayoutStore.LoadFrom(path);
        var draft = new LayoutDraft();
        draft.Begin(live);

        draft.Push(live);
        live.EntryFor("Volume").Label = "Immediate one";
        draft.Commit(live);
        Assert.That(SettingsLayoutStore.TrySave(live, path, out _), Is.True);
        Assert.That(SettingsLayoutStore.LoadFrom(path).Entries["Volume"].Label,
            Is.EqualTo("Immediate one"));

        draft.Push(live);
        live.CustomSections.Add(new CustomSection
        {
            Id = "sec:temp",
            CategoryKey = "audio",
            Name = "Temp",
        });
        live.HiddenCategories.Add("osd");
        draft.Commit(live);
        Assert.That(SettingsLayoutStore.TrySave(live, path, out _), Is.True);

        Assert.That(draft.IsDirty, Is.True);
        var baseline = draft.CreateBaselineCopy();
        Assert.That(baseline, Is.Not.Null);
        Assert.That(baseline!.Entries["Volume"].Label, Is.EqualTo("Base"));
        Assert.That(baseline.CustomSections, Is.Empty);
        Assert.That(baseline.HiddenCategories, Is.Empty);

        // The discard flow saves the baseline first, then copies it into the
        // live instance without touching the draft until the write succeeds.
        Assert.That(SettingsLayoutStore.TrySave(baseline, path, out var error), Is.True, error);
        LayoutDraft.CopyInto(live, baseline);
        draft.Reset();

        Assert.That(live.Entries["Volume"].Label, Is.EqualTo("Base"));
        Assert.That(live.CustomSections, Is.Empty);
        Assert.That(live.HiddenCategories, Is.Empty);
        Assert.That(draft.IsDirty, Is.False);
        Assert.That(draft.CanUndo, Is.False);
        Assert.That(draft.CanRedo, Is.False);

        var reloaded = SettingsLayoutStore.LoadFrom(path);
        Assert.That(reloaded.Entries["Volume"].Label, Is.EqualTo("Base"));
        Assert.That(reloaded.CustomSections, Is.Empty);
        Assert.That(reloaded.HiddenCategories, Is.Empty);
    }

    [Test]
    public void FailedBaselineWriteLeavesLiveLayoutAndDirtyDraftUntouched()
    {
        var path = TempPath();
        var live = new SettingsLayout
        {
            Entries = new Dictionary<string, SettingsLayoutEntry>(StringComparer.Ordinal)
            {
                ["Volume"] = new() { Label = "Base" },
            },
        };
        Assert.That(SettingsLayoutStore.TrySave(live, path, out _), Is.True);
        var draft = new LayoutDraft();
        draft.Begin(live);
        draft.Push(live);
        live.EntryFor("Volume").Label = "Pending";
        draft.Commit(live);
        Assert.That(SettingsLayoutStore.TrySave(live, path, out _), Is.True);
        var liveBefore = Snapshot(live);

        var baseline = draft.CreateBaselineCopy();
        Assert.That(baseline, Is.Not.Null);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.That(SettingsLayoutStore.TrySave(baseline!, path, out _), Is.False);
        }

        // The page only copies the baseline after a successful store write.
        Assert.That(Snapshot(live), Is.EqualTo(liveBefore));
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(SettingsLayoutStore.LoadFrom(path).Entries["Volume"].Label,
            Is.EqualTo("Pending"));
    }

    [Test]
    public void UndoRedoAndAcceptBaselineStillTrackTheLiveLayout()
    {
        var live = new SettingsLayout
        {
            Entries = new Dictionary<string, SettingsLayoutEntry>(StringComparer.Ordinal)
            {
                ["Volume"] = new() { Label = "Base" },
            },
        };
        var draft = new LayoutDraft();
        draft.Begin(live);
        Assert.That(draft.IsDirty, Is.False);

        draft.Push(live);
        live.EntryFor("Volume").Label = "One";
        draft.Commit(live);
        draft.Push(live);
        live.EntryFor("Volume").Label = "Two";
        draft.Commit(live);
        Assert.That(draft.IsDirty, Is.True);
        Assert.That(draft.CanUndo, Is.True);

        Assert.That(draft.Undo(live), Is.True);
        Assert.That(live.Entries["Volume"].Label, Is.EqualTo("One"));
        Assert.That(draft.Undo(live), Is.True);
        Assert.That(live.Entries["Volume"].Label, Is.EqualTo("Base"));
        Assert.That(draft.Redo(live), Is.True);
        Assert.That(live.Entries["Volume"].Label, Is.EqualTo("One"));
        Assert.That(draft.Redo(live), Is.True);
        Assert.That(live.Entries["Volume"].Label, Is.EqualTo("Two"));

        Assert.That(draft.Discard(live), Is.True);
        Assert.That(live.Entries["Volume"].Label, Is.EqualTo("Base"));
        Assert.That(draft.IsDirty, Is.False);
        draft.Push(live);
        live.EntryFor("Volume").Label = "Accepted";
        draft.Commit(live);
        draft.AcceptBaseline();
        Assert.That(draft.IsDirty, Is.False);
        draft.Reset();
        Assert.That(draft.CanUndo, Is.False);
        Assert.That(draft.CanRedo, Is.False);
    }

    [Test]
    public void ExitFlowPromptsOnceForEveryDirtyExitGestureAndCancelsCleanly()
    {
        foreach (var trigger in new[]
                 {
                     CustomizeExitTrigger.Toggle,
                     CustomizeExitTrigger.ExitButton,
                     CustomizeExitTrigger.Escape,
                     CustomizeExitTrigger.WindowClose,
                 })
        {
            var flow = new CustomizeExitFlow();
            Assert.That(flow.Request(trigger, active: false, dirty: true),
                Is.EqualTo(CustomizeExitDecision.None), trigger.ToString());
            Assert.That(flow.Request(trigger, active: true, dirty: true),
                Is.EqualTo(CustomizeExitDecision.Prompt), trigger.ToString());
            Assert.That(flow.IsPromptOpen, Is.True);
            Assert.That(flow.Request(CustomizeExitTrigger.Toggle, active: true, dirty: true),
                Is.EqualTo(CustomizeExitDecision.None));
            Assert.That(flow.Request(CustomizeExitTrigger.WindowClose, active: true, dirty: true),
                Is.EqualTo(CustomizeExitDecision.None));
            Assert.That(flow.CloseAfterExit, Is.True);

            Assert.That(flow.CompletePrompt(CustomizePromptResult.Cancel),
                Is.EqualTo(CustomizeExitCommit.Cancel));
            Assert.That(flow.IsBusy, Is.False);
            Assert.That(flow.CloseAfterExit, Is.False);

            // Cancel kept the draft alive; the next gesture prompts again.
            Assert.That(flow.Request(trigger, active: true, dirty: true),
                Is.EqualTo(CustomizeExitDecision.Prompt), trigger.ToString());
        }
    }

    [Test]
    public void ExitFlowCleanDraftExitsImmediatelyWithoutSavingPrompt()
    {
        foreach (var trigger in new[]
                 {
                     CustomizeExitTrigger.Toggle,
                     CustomizeExitTrigger.ExitButton,
                     CustomizeExitTrigger.Escape,
                 })
        {
            var flow = new CustomizeExitFlow();
            Assert.That(flow.Request(trigger, active: true, dirty: false),
                Is.EqualTo(CustomizeExitDecision.ExitImmediately));
            Assert.That(flow.IsBusy, Is.True);
            Assert.That(flow.Request(trigger, active: true, dirty: true),
                Is.EqualTo(CustomizeExitDecision.None));
            Assert.That(flow.CommitSucceeded(), Is.False);
            Assert.That(flow.IsBusy, Is.False);
        }

        var closing = new CustomizeExitFlow();
        Assert.That(closing.Request(CustomizeExitTrigger.WindowClose, true, dirty: false),
            Is.EqualTo(CustomizeExitDecision.ExitImmediately));
        Assert.That(closing.CloseAfterExit, Is.True);
        Assert.That(closing.CommitSucceeded(), Is.True);
    }

    [Test]
    public void ExitFlowKeepsFailedApplyRetryableAndClosesOnlyAfterSuccess()
    {
        var flow = new CustomizeExitFlow();
        Assert.That(flow.Request(CustomizeExitTrigger.WindowClose, true, dirty: true),
            Is.EqualTo(CustomizeExitDecision.Prompt));
        Assert.That(flow.CloseAfterExit, Is.True);
        Assert.That(flow.CompletePrompt(CustomizePromptResult.Apply),
            Is.EqualTo(CustomizeExitCommit.Apply));
        Assert.That(flow.IsBusy, Is.True);
        Assert.That(flow.Request(CustomizeExitTrigger.Toggle, true, dirty: true),
            Is.EqualTo(CustomizeExitDecision.None));

        flow.CommitFailed();
        Assert.That(flow.IsBusy, Is.False);
        Assert.That(flow.CloseAfterExit, Is.False);

        Assert.That(flow.Request(CustomizeExitTrigger.Toggle, true, dirty: true),
            Is.EqualTo(CustomizeExitDecision.Prompt));
        Assert.That(flow.CompletePrompt(CustomizePromptResult.Apply),
            Is.EqualTo(CustomizeExitCommit.Apply));
        Assert.That(flow.CommitSucceeded(), Is.False);
    }

    [Test]
    public void ExitFlowDiscardAndWindowCloseCoalesceWithExplicitApply()
    {
        var apply = new CustomizeExitFlow();
        Assert.That(apply.Request(CustomizeExitTrigger.ExitButton, true, dirty: true),
            Is.EqualTo(CustomizeExitDecision.Prompt));
        Assert.That(apply.Request(CustomizeExitTrigger.WindowClose, true, dirty: true),
            Is.EqualTo(CustomizeExitDecision.None));
        Assert.That(apply.CompletePrompt(CustomizePromptResult.Discard),
            Is.EqualTo(CustomizeExitCommit.Discard));
        Assert.That(apply.CommitSucceeded(), Is.True);
        Assert.That(apply.CommitSucceeded(), Is.False);
        Assert.That(apply.IsBusy, Is.False);

        var direct = new CustomizeExitFlow();
        Assert.That(direct.BeginDirectApply(active: false), Is.False);
        Assert.That(direct.BeginDirectApply(active: true), Is.True);
        Assert.That(direct.BeginDirectApply(active: true), Is.False);
        Assert.That(direct.Request(CustomizeExitTrigger.WindowClose, true, dirty: true),
            Is.EqualTo(CustomizeExitDecision.None));
        Assert.That(direct.CloseAfterExit, Is.True);
        Assert.That(direct.CommitSucceeded(), Is.True);

        var emptyPrompt = new CustomizeExitFlow();
        Assert.That(emptyPrompt.CompletePrompt(CustomizePromptResult.Apply),
            Is.EqualTo(CustomizeExitCommit.None));
        Assert.That(emptyPrompt.CommitSucceeded(), Is.False);
    }
}
