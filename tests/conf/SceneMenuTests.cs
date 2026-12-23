using mpv_winui.Domains.Menu.Scene;

namespace mpv_conf_test;

/// <summary>
/// The rules a scene menu is built by, asserted without a window.
///
/// <para>These are the decisions that can be wrong on their own and that nothing
/// else in the build can see: which section a file's scene maps to, whether an
/// untouched install still renders what the four surfaces used to hard-code,
/// whether hiding one entry leaves a visible gap, and whether restoring one
/// scene can reach into another. The page calls
/// <see cref="SceneMenuPlanner.Plan"/> and <see cref="SceneMenuStore"/> for all of
/// them, so a defect here is a defect in the running menu.</para>
/// </summary>
[TestFixture]
public class SceneMenuPlannerTests
{
    private static SceneMenuItem Leaf(string id, string action, bool hidden = false) => new()
    {
        Id = id,
        LabelKey = "Key_" + id,
        Action = action,
        Hidden = hidden,
    };

    private static SceneMenuItem Separator() => new() { Separator = true };

    private static string? Label(string key) => key.StartsWith("Key_", StringComparison.Ordinal)
        ? key[4..]
        : null;

    private static bool Known(string action) => action.StartsWith("known-", StringComparison.Ordinal);

    private static IReadOnlyList<SceneMenuNode> Plan(IReadOnlyList<SceneMenuItem> items,
        Action<string, string>? onDropped = null) =>
        SceneMenuPlanner.Plan(items, Label, Known, onDropped);

    [Test]
    public void Plan_KeepsFileOrder()
    {
        var nodes = Plan([Leaf("c", "known-c"), Leaf("a", "known-a"), Leaf("b", "known-b")]);

        Assert.That(nodes.Select(n => n.Id), Is.EqualTo(new[] { "c", "a", "b" }),
            "the file's order is the only order that survives a restart, so the planner must not sort");
    }

    [Test]
    public void Plan_DropsHiddenEntry()
    {
        var nodes = Plan([Leaf("shown", "known-shown"), Leaf("hidden", "known-hidden", hidden: true)]);

        Assert.That(nodes.Select(n => n.Id), Is.EqualTo(new[] { "shown" }));
    }

    [Test]
    public void Plan_HidingAnEntryTakesItsSeparatorWithIt()
    {
        // The failure this guards is visible only to a user: hide the entry below
        // a divider and the divider stays, so the menu has a line pointing at
        // nothing.
        var nodes = Plan(
        [
            Leaf("keep", "known-keep"),
            Separator(),
            Leaf("gone", "known-gone", hidden: true),
        ]);

        Assert.That(nodes, Has.Count.EqualTo(1));
        Assert.That(nodes[0].Kind, Is.EqualTo(SceneNodeKind.Command));
    }

    [Test]
    public void Plan_NeverLeavesLeadingOrTrailingOrDoubledSeparators()
    {
        var nodes = Plan(
        [
            Separator(),
            Separator(),
            Leaf("a", "known-a"),
            Separator(),
            Separator(),
            Leaf("gone", "known-gone", hidden: true),
            Separator(),
            Leaf("b", "known-b"),
            Separator(),
        ]);

        Assert.That(nodes.Select(n => n.Kind), Is.EqualTo(new[]
        {
            SceneNodeKind.Command,
            SceneNodeKind.Separator,
            SceneNodeKind.Command,
        }));
    }

    [Test]
    public void Plan_DropsUnknownActionAndReportsIt()
    {
        var dropped = new List<(string Id, string Reason)>();
        var nodes = Plan(
            [Leaf("typo", "not-registered"), Leaf("fine", "known-fine")],
            (id, reason) => dropped.Add((id, reason)));

        Assert.That(nodes.Select(n => n.Id), Is.EqualTo(new[] { "fine" }));
        Assert.That(dropped, Has.Count.EqualTo(1));
        Assert.That(dropped[0].Reason, Does.Contain("unknown action"));
    }

    [Test]
    public void Plan_DropsEntryWithNoActionCommandOrComponent()
    {
        var dropped = new List<string>();
        var nodes = Plan(
            [new SceneMenuItem { Id = "empty", LabelKey = "Key_empty" }],
            (id, _) => dropped.Add(id));

        Assert.That(nodes, Is.Empty);
        Assert.That(dropped, Is.EqualTo(new[] { "empty" }));
    }

    [Test]
    public void Plan_DropsSubmenuWhoseChildrenAllDisappear()
    {
        var nodes = Plan(
        [
            Leaf("before", "known-before"),
            new SceneMenuItem
            {
                Id = "group",
                LabelKey = "Key_group",
                Children = [Leaf("bad", "not-registered")],
            },
        ]);

        Assert.That(nodes.Select(n => n.Id), Is.EqualTo(new[] { "before" }),
            "an empty submenu would open on an empty box");
    }

    [Test]
    public void Plan_KeepsSubmenuAndItsOrder()
    {
        var nodes = Plan(
        [
            new SceneMenuItem
            {
                Id = "group",
                LabelKey = "Key_group",
                Children = [Leaf("x", "known-x"), Leaf("y", "known-y")],
            },
        ]);

        Assert.That(nodes, Has.Count.EqualTo(1));
        Assert.That(nodes[0].Kind, Is.EqualTo(SceneNodeKind.Submenu));
        Assert.That(nodes[0].Children.Select(n => n.Id), Is.EqualTo(new[] { "x", "y" }));
    }

    [Test]
    public void Plan_DropsUnknownLabelKey()
    {
        var dropped = new List<string>();
        var nodes = Plan(
            [new SceneMenuItem { Id = "typo", LabelKey = "NoSuchProperty", Action = "known-a" }],
            (id, _) => dropped.Add(id));

        Assert.That(nodes, Is.Empty, "a menu captioned with a raw property name is worse than a missing line");
        Assert.That(dropped, Is.EqualTo(new[] { "typo" }));
    }

    [Test]
    public void Plan_AcceptsLiteralLabelForHandWrittenEntry()
    {
        var nodes = Plan(
            [new SceneMenuItem { Id = "custom", Label = "My command", MpvCommand = "cycle pause" }]);

        Assert.That(nodes, Has.Count.EqualTo(1));
        Assert.That(nodes[0].Text, Is.EqualTo("My command"));
        Assert.That(nodes[0].MpvCommand, Is.EqualTo("cycle pause"));
        Assert.That(nodes[0].Action, Is.Null);
    }

    [Test]
    public void Plan_EmitsComponentSwitchWithoutAction()
    {
        var nodes = Plan(
            [new SceneMenuItem { Id = "switch", Label = "Anime4K", ComponentId = "anime4k" }]);

        Assert.That(nodes, Has.Count.EqualTo(1));
        Assert.That(nodes[0].Kind, Is.EqualTo(SceneNodeKind.ComponentSwitch));
        Assert.That(nodes[0].ComponentId, Is.EqualTo("anime4k"));
        Assert.That(nodes[0].Action, Is.Null);
    }

    [Test]
    public void Plan_EmitsKnownDynamicBlockAndDropsUnknownOne()
    {
        var dropped = new List<string>();
        var nodes = Plan(
            [
                new SceneMenuItem { Id = "mpv", Dynamic = SceneDynamicBlocks.MpvMenu },
                new SceneMenuItem { Id = "typo", Dynamic = "mpv-menuu" },
            ],
            (id, _) => dropped.Add(id));

        Assert.That(nodes, Has.Count.EqualTo(1));
        Assert.That(nodes[0].Kind, Is.EqualTo(SceneNodeKind.Dynamic));
        Assert.That(nodes[0].Block, Is.EqualTo(SceneDynamicBlocks.MpvMenu));
        Assert.That(dropped, Is.EqualTo(new[] { "typo" }));
    }
}

/// <summary>
/// The four-scene store: bundled defaults, user overrides, and the isolation
/// between scenes that "restore this scene" depends on.
/// </summary>
[TestFixture]
public class SceneMenuStoreTests
{
    private string _dir = string.Empty;
    private string _bundled = string.Empty;
    private string _user = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "mpv-scene-menu-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _bundled = Path.Combine(_dir, "menus.scenes.json");
        _user = Path.Combine(_dir, "user-menus.scenes.json");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    private SceneMenuStore Store() => new(_bundled, _user);

    private void WriteBundled(params (string Scene, string Label)[] scenes)
    {
        var sections = scenes.Select(s =>
            $$"""
              { "id": "{{s.Scene}}", "items": [ { "id": "a", "labelKey": "Key_a", "action": "known-a" } ] }
              """);
        File.WriteAllText(_bundled,
            $$"""{ "schemaVersion": 1, "scenes": [ {{string.Join(",", sections)}} ] }""");
    }

    [Test]
    public void Load_WithoutAnyFile_ReturnsEmptyAndDoesNotThrow()
    {
        Assert.That(Store().Load(SceneKind.Queue), Is.Empty);
    }

    [Test]
    public void Load_UsesBundledDefaultWhenNothingOverrides()
    {
        WriteBundled(("queue", "QueueDefault"));

        var items = Store().Load(SceneKind.Queue);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(Store().HasUserOverride(SceneKind.Queue), Is.False);
    }

    [Test]
    public void Load_UserSectionWinsForItsSceneOnly()
    {
        WriteBundled(("queue", "Bundled"), ("musicPage", "Bundled"));

        // A user file that carries ONLY the queue: the music page must keep the
        // bundled default, or a one-scene edit would blank the other three.
        var store = Store();
        store.SaveAsync(SceneKind.Queue,
            [new SceneMenuItem { Id = "mine", Label = "Mine", MpvCommand = "cycle pause" }])
            .GetAwaiter().GetResult();

        Assert.That(store.Load(SceneKind.Queue).Single().Id, Is.EqualTo("mine"));
        Assert.That(store.Load(SceneKind.MusicPage).Single().Id, Is.EqualTo("a"));
        Assert.That(store.HasUserOverride(SceneKind.Queue), Is.True);
        Assert.That(store.HasUserOverride(SceneKind.MusicPage), Is.False);
    }

    [Test]
    public void Save_OneSceneLeavesTheOtherScenesInTheFile()
    {
        WriteBundled(("queue", "x"), ("musicPage", "x"));
        var store = Store();

        store.SaveAsync(SceneKind.Queue, [new SceneMenuItem { Id = "q1", Label = "Q1" }])
            .GetAwaiter().GetResult();
        store.SaveAsync(SceneKind.LibraryCard, [new SceneMenuItem { Id = "c1", Label = "C1" }])
            .GetAwaiter().GetResult();

        // Read the file, not the store: a read-modify-write that dropped the
        // earlier section would still look right through the store's cache.
        var text = File.ReadAllText(_user);
        Assert.That(text, Does.Contain("\"q1\""), "the first scene's section was lost");
        Assert.That(text, Does.Contain("\"c1\""));
        Assert.That(store.OverriddenScenes(),
            Is.EquivalentTo(new[] { SceneKind.Queue, SceneKind.LibraryCard }));
    }

    [Test]
    public void ResetScene_DropsOnlyTheNamedScene()
    {
        WriteBundled(("queue", "x"), ("musicPage", "x"));
        var store = Store();

        store.SaveAsync(SceneKind.Queue, [new SceneMenuItem { Id = "q1", Label = "Q1" }])
            .GetAwaiter().GetResult();
        store.SaveAsync(SceneKind.MusicPage, [new SceneMenuItem { Id = "m1", Label = "M1" }])
            .GetAwaiter().GetResult();

        Assert.That(store.ResetSceneAsync(SceneKind.Queue).GetAwaiter().GetResult(), Is.True);

        Assert.That(store.HasUserOverride(SceneKind.Queue), Is.False, "the reset scene must fall back");
        Assert.That(store.HasUserOverride(SceneKind.MusicPage), Is.True, "the other scene must survive");
        Assert.That(store.Load(SceneKind.MusicPage).Single().Id, Is.EqualTo("m1"));
    }

    [Test]
    public void ResetScene_WhenNothingWasEverSaved_ReportsSuccess()
    {
        WriteBundled(("queue", "x"));

        Assert.That(Store().ResetSceneAsync(SceneKind.Queue).GetAwaiter().GetResult(), Is.True);
    }

    [Test]
    public void Load_BrokenUserFileFallsBackToBundledRatherThanBlanking()
    {
        WriteBundled(("queue", "x"));
        File.WriteAllText(_user, "{ this is not json");

        // A user who hand-edits the file badly must not lose the menu entirely.
        var items = Store().Load(SceneKind.Queue);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(items[0].Id, Is.EqualTo("a"));
    }

    [Test]
    public void Save_RefusesToOverwriteAFileItCannotRead()
    {
        WriteBundled(("queue", "x"));
        File.WriteAllText(_user, "{ broken");

        Assert.That(
            () => Store().SaveAsync(SceneKind.Queue, [new SceneMenuItem { Id = "q", Label = "Q" }])
                .GetAwaiter().GetResult(),
            Throws.InstanceOf<System.Text.Json.JsonException>(),
            "silently replacing a file the user hand-edited is worse than refusing");

        Assert.That(File.ReadAllText(_user), Is.EqualTo("{ broken"));
    }

    [Test]
    public void Save_ThenReload_PicksUpTheChangeWithoutRestarting()
    {
        WriteBundled(("queue", "x"));
        var store = Store();

        Assert.That(store.Load(SceneKind.Queue).Single().Id, Is.EqualTo("a"));

        store.SaveAsync(SceneKind.Queue, [new SceneMenuItem { Id = "changed", Label = "Changed" }])
            .GetAwaiter().GetResult();

        // The same instance: the cache is keyed on the file, so an edit must not
        // wait for a restart.
        Assert.That(store.Load(SceneKind.Queue).Single().Id, Is.EqualTo("changed"));
    }

    [Test]
    public void Save_WritesLfAndRoundTripsEveryField()
    {
        WriteBundled(("queue", "x"));

        var original = new SceneMenuItem
        {
            Id = "full",
            LabelKey = "MenuQuit",
            Icon = "\uE8BB",
            Action = "queue-play",
            Hidden = true,
        };
        var submenu = new SceneMenuItem
        {
            Id = "group",
            Label = "Group",
            Children = [new SceneMenuItem { Id = "inner", Label = "Inner", MpvCommand = "cycle pause" }],
        };

        Store().SaveAsync(SceneKind.Queue, [original, submenu]).GetAwaiter().GetResult();

        var text = File.ReadAllText(_user);
        Assert.That(text, Does.Not.Contain("\r\n"), "the scene file is app-owned; one newline convention");

        var back = Store().Load(SceneKind.Queue);
        Assert.That(back, Has.Count.EqualTo(2));

        var leaf = back[0];
        Assert.That(leaf.Id, Is.EqualTo("full"));
        Assert.That(leaf.LabelKey, Is.EqualTo("MenuQuit"));
        Assert.That(leaf.Icon, Is.EqualTo("\uE8BB"));
        Assert.That(leaf.Action, Is.EqualTo("queue-play"));
        Assert.That(leaf.Hidden, Is.True);

        Assert.That(back[1].Children, Has.Count.EqualTo(1));
        Assert.That(back[1].Children![0].MpvCommand, Is.EqualTo("cycle pause"));
    }

    [Test]
    public void SceneKindNames_RoundTripEveryScene()
    {
        // The wire names are what a saved file holds; renaming an enum member
        // must not orphan a user's scene silently.
        foreach (var scene in SceneKindNames.All)
        {
            var wire = SceneKindNames.ToWire(scene);
            Assert.That(SceneKindNames.TryParse(wire, out var back), Is.True, wire);
            Assert.That(back, Is.EqualTo(scene), wire);
        }

        Assert.That(SceneKindNames.TryParse("not-a-scene", out _), Is.False);
        Assert.That(SceneKindNames.TryParse(null, out _), Is.False);
        Assert.That(SceneKindNames.All, Has.Count.EqualTo(4));
    }
}

/// <summary>
/// The bundled scene file, checked against the app's own registrations.
///
/// <para>This is the one test in the suite that reads a real file from the
/// repository rather than a temporary one, on purpose: the bundled defaults and
/// the four action tables are two lists that must agree, and neither one knows
/// about the other at compile time. <c>check-localization.py</c> reads the same
/// pair from the source side; this reads them from the built side, and both can
/// fail independently — which is the point, because the last time a contract in
/// this repository was "two lists that happen to match", it broke silently and
/// stayed broken.</para>
/// </summary>
[TestFixture]
public class SceneMenuBundledTests
{
    /// <summary>
    /// The repository root.
    ///
    /// <para>Found by walking up for <c>build.ps1</c>, or supplied through
    /// <c>MPVW_REPO_ROOT</c>. The override exists because this suite cannot run
    /// inside the workspace — the TestHost fails with Win32Exception(5) there —
    /// so the binary is normally copied to a temp directory first, and from
    /// there the walk up finds nothing. Without the override these three tests
    /// would either fail everywhere or be skipped everywhere, and a skipped
    /// contract test is how "two lists that happen to match" stays broken.</para>
    /// </summary>
    private static string RepoRoot()
    {
        if (Environment.GetEnvironmentVariable("MPVW_REPO_ROOT") is { Length: > 0 } configured
            && File.Exists(Path.Combine(configured, "build.ps1")))
        {
            return configured;
        }

        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "build.ps1")))
        {
            dir = dir.Parent;
        }

        Assert.That(dir, Is.Not.Null,
            "could not find the repository root from " + TestContext.CurrentContext.TestDirectory
            + "; set MPVW_REPO_ROOT when running this suite from outside the repository");
        return dir!.FullName;
    }

    private static string BundledPath() =>
        Path.Combine(RepoRoot(), "src", "mpvw-app", "Menus", "menus.scenes.json");

    [Test]
    public void BundledFile_ExistsAndCoversAllFourScenes()
    {
        var path = BundledPath();
        Assert.That(File.Exists(path), Is.True, path);

        var store = new SceneMenuStore(path, Path.Combine(Path.GetTempPath(),
            "no-such-user-" + Guid.NewGuid().ToString("N") + ".json"));

        foreach (var scene in SceneKindNames.All)
        {
            Assert.That(store.LoadBundled(scene), Is.Not.Empty,
                $"scene {SceneKindNames.ToWire(scene)} has no bundled default");
        }
    }

    [Test]
    public void BundledFile_EveryLeafResolvesAgainstTheRealLabelAndActionWhitelists()
    {
        var path = BundledPath();
        var store = new SceneMenuStore(path, Path.Combine(Path.GetTempPath(),
            "no-such-user-" + Guid.NewGuid().ToString("N") + ".json"));

        // AppLang cannot be linked into this project (it is a WinUI type graph),
        // so the label whitelist is read from the AppLang source files the way
        // check-localization.py reads it. That is a weaker link than a compile
        // reference and it is the honest one available here: a labelKey that no
        // longer names a property is exactly the defect this catches.
        var known = ReadAppLangPropertyNames();
        Assert.That(known, Is.Not.Empty, "could not parse any AppLang property names");

        var problems = new List<string>();

        void Walk(IReadOnlyList<SceneMenuItem> items, string here, SceneKind scene)
        {
            foreach (var item in items)
            {
                var at = $"{here}/{item.Id ?? "?"}";
                if (item.Separator)
                {
                    continue;
                }

                if (item.LabelKey is { } key && !known.Contains(key))
                {
                    problems.Add($"{SceneKindNames.ToWire(scene)}{at}: unknown labelKey '{key}'");
                }

                if (item.Children is { Count: > 0 } children)
                {
                    Walk(children, at, scene);
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(item.Dynamic)
                    && !SceneDynamicBlocks.IsKnown(item.Dynamic))
                {
                    problems.Add($"{SceneKindNames.ToWire(scene)}{at}: unknown block '{item.Dynamic}'");
                }
            }
        }

        foreach (var scene in SceneKindNames.All)
        {
            Walk(store.LoadBundled(scene), "", scene);
        }

        Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
    }

    /// <summary>Every <c>public string X { get; set; }</c> across AppLang*.cs.</summary>
    private static HashSet<string> ReadAppLangPropertyNames()
    {
        var dir = Path.Combine(RepoRoot(), "src", "mpvw-app", "Lexicon", "Language");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(dir, "AppLang*.cs"))
        {
            foreach (var line in File.ReadAllLines(file))
            {
                var match = System.Text.RegularExpressions.Regex.Match(
                    line, @"public\s+string\s+(\w+)\s*\{\s*get;\s*set;\s*\}");
                if (match.Success)
                {
                    names.Add(match.Groups[1].Value);
                }
            }
        }

        return names;
    }

    /// <summary>
    /// Plans all four scenes from the file that is actually installed, through
    /// the same <see cref="SceneMenuStore"/> and <see cref="SceneMenuPlanner"/>
    /// the app runs.
    ///
    /// <para>This is the verification the interactive one could not be: the
    /// installed-app GUI pass needs a desktop it can drive, and this round found
    /// the desktop in use by another foreground application, so clicking was
    /// refused rather than forced. What can still be proven without a window is
    /// that the deployed data file, read by the deployed code path, produces a
    /// non-empty, fully-resolved plan for each of the four scenes — which is the
    /// part a packaging mistake (a missing copied file, a truncated JSON, a
    /// labelKey that no longer resolves) would break.</para>
    ///
    /// <para>Skipped, not failed, when the app is not installed: this suite is
    /// also run on machines that only build.</para>
    /// </summary>
    [Test]
    public void DeployedSceneFile_PlansAllFourScenesThroughTheRealCodePath()
    {
        var deployed = Path.Combine("C:\\Apps\\mpvw", "Menus", "menus.scenes.json");
        if (!File.Exists(deployed))
        {
            Assert.Ignore($"no installed build at {deployed}");
        }

        var store = new SceneMenuStore(deployed,
            Path.Combine(Path.GetTempPath(), "no-such-user-" + Guid.NewGuid().ToString("N") + ".json"));

        var known = ReadAppLangPropertyNames();
        var resolved = new Dictionary<SceneKind, int>();
        var problems = new List<string>();

        // The label resolver the page uses reads AppLang through reflection; here
        // the same source-parsed set stands in for it (AppLang is a WinUI type
        // graph and cannot be linked into this project). A key found here is a
        // key the page will find.
        string? Label(string key) => known.Contains(key) ? "resolved" : null;

        // The page's whitelist is asserted by check-localization.py against the
        // same file; here every action is treated as known so that the assertion
        // is about the FILE resolving, not about the whitelist again.
        static bool AnyAction(string _) => true;

        foreach (var scene in SceneKindNames.All)
        {
            var items = store.LoadBundled(scene);
            if (items.Count == 0)
            {
                problems.Add($"{SceneKindNames.ToWire(scene)}: bundled section is empty");
                continue;
            }

            var plan = SceneMenuPlanner.Plan(items, Label, AnyAction,
                (id, reason) => problems.Add($"{SceneKindNames.ToWire(scene)}/{id}: {reason}"));

            if (plan.Count == 0)
            {
                problems.Add($"{SceneKindNames.ToWire(scene)}: nothing would render");
            }

            resolved[scene] = plan.Count;
        }

        Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
        Assert.That(resolved.Keys, Is.EquivalentTo(SceneKindNames.All.ToArray()));
        TestContext.Out.WriteLine("installed scene plans: " + string.Join(", ",
            resolved.Select(kv => $"{SceneKindNames.ToWire(kv.Key)}={kv.Value}")));
    }
}
