using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI18 regressions: the shortcut list is derived from live input.conf text and
/// the two redesigned areas keep stable addresses without losing legacy lookup.
/// No fixture writes the user's real configuration.
/// </summary>
[TestFixture]
public sealed class SettingsUi18Tests
{
    [Test]
    public void ShortcutCatalogKeepsCustomDuplicateKeysAndUnknownCommandsInFileOrder()
    {
        var lines = new[]
        {
            "# heading",
            "x custom-cmd --flag # X 自定义动作",
            "a cycle pause #menu: 播放 > 播放控制",
            "b cycle pause #menu: 播放 > 备用播放",
            "a cycle pause #menu: 播放 > 重复状态",
            "q unknown-command --mystery",
            "d ??? #menu: 自定义 > 未知子项",
            "_ stop #menu: 停止",
            "c ignore",
            "x ignored-second-binding # X 不应替换第一行",
            "bad=key cmd",
            "nocommand",
            "e weird-unknown",
            "f cycle pause #menu: 音量 > 增加",
        };

        var rows = ShortcutBindingCatalog.Parse(lines);

        Assert.That(rows.Select(row => row.Key), Is.EqualTo(new[] { "x", "a", "b", "a", "q", "d", "x", "e", "f" }),
            "duplicate keys and duplicate commands keep their real rows and file order");
        var xRows = rows.Where(row => row.Key == "x").ToArray();
        Assert.That(xRows.Select(row => row.Label), Is.EqualTo(new[] { "自定义动作", "不应替换第一行" }));
        Assert.That(xRows.All(row => row.GroupKey == "other"), Is.True);
        var aRows = rows.Where(row => row.Key == "a").ToArray();
        Assert.That(aRows.Select(row => row.Label), Is.EqualTo(new[] { "播放控制", "重复状态" }));
        Assert.That(aRows.Select(row => row.Occurrence), Is.EqualTo(new[] { 0, 1 }),
            "same key + same command rows need an occurrence identity for rebinding");
        Assert.That(rows.Single(row => row.Key == "q").Label, Is.EqualTo("unknown-command --mystery"),
            "an unknown command without a comment is shown verbatim");
        Assert.That(rows.Single(row => row.Key == "e").Label, Is.EqualTo("weird-unknown"));
        Assert.That(rows.Single(row => row.Key == "d").Label, Is.EqualTo("未知子项"));
        Assert.That(rows.Single(row => row.Key == "d").GroupKey, Is.EqualTo("other"));
        Assert.That(rows.Single(row => row.Key == "f").GroupKey, Is.EqualTo("volume"));
        Assert.That(rows.Single(row => row.Key == "f").Label, Is.EqualTo("增加"));
        Assert.That(rows.Count(row => row.Command == "cycle pause"), Is.EqualTo(4),
            "a repeated command is four real rows, not a de-duplicated command list");
    }

    [Test]
    public void ShortcutCatalogDoesNotTruncateTheLiveListAtAPinnedRowCount()
    {
        var lines = Enumerable.Range(0, 260)
            .Select(i => $"K{i} custom-command {i} # 键{i} 自定义动作{i}")
            .ToList();

        var rows = ShortcutBindingCatalog.Parse(lines);

        Assert.That(rows.Count, Is.EqualTo(260));
        Assert.That(rows[0].Key, Is.EqualTo("K0"));
        Assert.That(rows[^1].Key, Is.EqualTo("K259"));
        Assert.That(rows[^1].Command, Is.EqualTo("custom-command 259"));
        Assert.That(rows[^1].Label, Is.EqualTo("自定义动作259"));
    }

    [Test]
    public void OriginalIndexRestoresInputOrderAfterTheSharedTreeSortsByLocalizedSections()
    {
        // The shared settings tree groups by localized section captions; its
        // section order has "播放" and "音量" entries that can pull volume ahead
        // of navigation. A dynamic page must instead follow input.conf order.
        var treeOrdered = new[]
        {
            ("Shortcut:0", "playback"),
            ("Shortcut:3", "volume"),
            ("Shortcut:1", "navigation"),
            ("Shortcut:2", "navigation"),
        };

        var restoredGroups = treeOrdered
            .OrderBy(row => ShortcutBindingCatalog.OriginalIndex(row.Item1))
            .GroupBy(row => row.Item2)
            .Select(group => group.Key)
            .ToArray();

        Assert.That(restoredGroups, Is.EqualTo(new[] { "playback", "navigation", "volume" }),
            "original Shortcut:N indices must restore group and within-group input order");
        Assert.That(ShortcutBindingCatalog.OriginalIndex("Shortcut:not-a-number"), Is.EqualTo(int.MaxValue));
        Assert.That(ShortcutBindingCatalog.OriginalIndex("not-a-shortcut"), Is.EqualTo(int.MaxValue));
    }

    [Test]
    public void RebindKeepsIdentityAndCommentsAndDropsTheConflictingKey()
    {
        var original = new List<string>
        {
            "# keep this comment",
            "a cycle pause # primary",
            "b seek 5 # target",
            "c cycle pause # same command on another key",
            "d seek 5 # stale binding",
            "e seek 5 # unrelated duplicate command",
        };

        var result = ShortcutBindingCatalog.TryRebind(
            original, "b", "seek 5", 0, "d", out var updated, out var newOccurrence);

        Assert.That(result, Is.EqualTo(ShortcutRebindResult.Updated));
        Assert.That(newOccurrence, Is.Zero);
        Assert.That(original[2], Is.EqualTo("b seek 5 # target"), "the input list must not be mutated in place");
        Assert.That(updated, Is.EqualTo(new[]
        {
            "# keep this comment",
            "a cycle pause # primary",
            "d seek 5 # target",
            "c cycle pause # same command on another key",
            "e seek 5 # unrelated duplicate command",
        }));
    }

    [Test]
    public void RebindAdjustsTheTargetWhenTheConflictWasEarlierInTheFile()
    {
        var original = new[] { "a cycle pause # old", "b seek 5 # target", "c seek 5 # other" };

        var result = ShortcutBindingCatalog.TryRebind(original, "b", "seek 5", 0, "a", out var updated, out _);

        Assert.That(result, Is.EqualTo(ShortcutRebindResult.Updated));
        Assert.That(updated, Is.EqualTo(new[] { "a seek 5 # target", "c seek 5 # other" }));
    }

    [Test]
    public void RebindRefusesBlankOrUnchangedKeysAndStaleRowIdentities()
    {
        var original = new[] { "a cycle pause # keep", "b cycle pause # other" };

        Assert.That(ShortcutBindingCatalog.TryRebind(original, "a", "cycle pause", 0, "a", out var same, out _),
            Is.EqualTo(ShortcutRebindResult.NoChange));
        Assert.That(same, Is.EqualTo(original));
        Assert.That(ShortcutBindingCatalog.TryRebind(original, "a", "cycle pause", 0, "  ", out var blank, out _),
            Is.EqualTo(ShortcutRebindResult.NoChange));
        Assert.That(blank, Is.EqualTo(original));
        Assert.That(ShortcutBindingCatalog.TryRebind(original, "a", "seek 5", 0, "d", out var stale, out _),
            Is.EqualTo(ShortcutRebindResult.NoChange));
        Assert.That(stale, Is.EqualTo(original));
        Assert.That(ShortcutBindingCatalog.TryRebind(original, "missing", "cycle pause", 0, "d", out var missing, out _),
            Is.EqualTo(ShortcutRebindResult.NoChange));
        Assert.That(missing, Is.EqualTo(original));
    }

    [Test]
    public void ResetCanReuseTheSameConflictSafeRebindAndRestoreTheOriginalKey()
    {
        var original = new[] { "a cycle pause # target", "b seek 5 # occupied" };

        Assert.That(ShortcutBindingCatalog.TryRebind(original, "a", "cycle pause", 0, "b", out var changed, out _),
            Is.EqualTo(ShortcutRebindResult.Updated));
        Assert.That(changed, Is.EqualTo(new[] { "b cycle pause # target" }));

        Assert.That(ShortcutBindingCatalog.TryRebind(changed, "b", "cycle pause", 0, "a", out var restored, out _),
            Is.EqualTo(ShortcutRebindResult.Updated));
        Assert.That(restored, Is.EqualTo(new[] { "a cycle pause # target" }));
    }

    [Test]
    public void RebindTargetsTheChosenOccurrenceAmongIdenticalKeyAndCommandRows()
    {
        var original = new[]
        {
            "SPACE cycle pause # first menu state",
            "SPACE cycle pause # second menu state",
            "x seek 1 # custom",
        };

        var result = ShortcutBindingCatalog.TryRebind(
            original, "SPACE", "cycle pause", 1, "y", out var updated, out var newOccurrence);

        Assert.That(result, Is.EqualTo(ShortcutRebindResult.Updated));
        Assert.That(newOccurrence, Is.Zero);
        Assert.That(updated, Is.EqualTo(new[]
        {
            "SPACE cycle pause # first menu state",
            "y cycle pause # second menu state",
            "x seek 1 # custom",
        }));

        Assert.That(ShortcutBindingCatalog.TryRebind(
                updated, "y", "cycle pause", newOccurrence, "z", out var again, out _),
            Is.EqualTo(ShortcutRebindResult.Updated));
        Assert.That(again, Is.EqualTo(new[]
        {
            "SPACE cycle pause # first menu state",
            "z cycle pause # second menu state",
            "x seek 1 # custom",
        }));
    }

    [Test]
    public void BundledInputConfFeedsEveryParsedRowIntoTheFourLiveShortcutPages()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "input.conf");
        var text = File.ReadAllText(path).Replace("\r\n", "\n").Replace('\r', '\n');
        var rows = ShortcutBindingCatalog.Parse(text.Split('\n'));
        var pages = new[]
        {
            SettingsBrowsePages.ShortcutPlaybackPage,
            SettingsBrowsePages.ShortcutMediaPage,
            SettingsBrowsePages.ShortcutToolsPage,
        };

        Assert.That(rows, Is.Not.Empty, "the bundled input.conf must feed the live list");
        Assert.That(rows.GroupBy(row => row.Key).Any(group => group.Count() > 1), Is.True,
            "duplicate key rows in the bundled file stay distinct rows");
        Assert.That(rows.All(row => !string.IsNullOrWhiteSpace(row.Label)), Is.True);
        Assert.That(rows.Select(row => row.Key), Has.None.EqualTo("_"));
        Assert.That(rows.Select(row => row.Command), Has.None.EqualTo("ignore"));
        Assert.That(rows.All(row => pages.Contains(SettingsBrowsePages.ShortcutPageForGroup(row.GroupKey))),
            Is.True, "every parsed live row must land on one of the three dynamic shortcut pages");
        Assert.That(rows.GroupBy(row => row.Command).Any(group => group.Count() > 1), Is.True,
            "repeated commands on distinct keys are real rows in the bundled file");
    }

    [TestCase("SectionOsdBehavior", "osd-behavior")]
    [TestCase("SectionOsdAppearance", "osd-appearance")]
    [TestCase("SectionOsdText", "osd-text")]
    [TestCase("SectionOsdPosition", "osd-position")]
    [TestCase("SectionOsdMetadata", "osd-metadata")]
    [TestCase("SectionGenOsd", "osd-options")]
    public void OsdSectionsMapToStableDetailAddresses(string sectionId, string expected)
    {
        Assert.That(SettingsBrowsePages.OsdPageForSection(sectionId), Is.EqualTo(expected));
    }

    [Test]
    public void UnknownOsdSectionDoesNotInventAPage()
    {
        Assert.That(SettingsBrowsePages.OsdPageForSection("SectionUnknown"), Is.Null);
        Assert.That(SettingsBrowsePages.OsdPageForSection(null), Is.Null);
    }

    [TestCase("playback", "shortcuts-playback")]
    [TestCase("navigation", "shortcuts-playback")]
    [TestCase("speed", "shortcuts-playback")]
    [TestCase("volume", "shortcuts-playback")]
    [TestCase("video", "shortcuts-media")]
    [TestCase("audio", "shortcuts-media")]
    [TestCase("subtitle", "shortcuts-media")]
    [TestCase("filters", "shortcuts-media")]
    [TestCase("tools", "shortcuts-tools")]
    [TestCase("view", "shortcuts-tools")]
    [TestCase("screenshot", "shortcuts-tools")]
    [TestCase("other", "shortcuts-tools")]
    [TestCase(null, "shortcuts-tools")]
    public void ShortcutGroupsProjectToTheSameFourRootPages(string? group, string expected)
    {
        Assert.That(SettingsBrowsePages.ShortcutPageForGroup(group), Is.EqualTo(expected));
    }

    [Test]
    public void StableAddressAndLegacyCaptionAndAnchorKeyAllResolveTheSamePage()
    {
        var rows = new List<SettingsBrowseRow>
        {
            new("Mpv_osd_bar", SettingsBrowsePages.OsdOptionsPage, "OSD options", false),
            new("Mpv_osd_border_style", SettingsBrowsePages.OsdOptionsPage, "OSD options", false),
            new("Mpv_input_commands", SettingsBrowsePages.ShortcutInputPage, "Input & interaction", false),
            new("Mpv_input_conf", SettingsBrowsePages.ShortcutInputPage, "Input & interaction", false),
        };
        var pages = SettingsBrowsePages.Build(rows);
        var osd = pages.Single(page => page.Address == SettingsBrowsePages.OsdOptionsPage);
        var shortcuts = pages.Single(page => page.Address == SettingsBrowsePages.ShortcutInputPage);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsRouting.PageFor(pages, SettingsBrowsePages.OsdOptionsPage), Is.SameAs(osd));
            Assert.That(SettingsRouting.PageFor(pages, "OSD options"), Is.SameAs(osd),
                "a localized caption captured before UI18 must still open the redesigned page");
            Assert.That(SettingsRouting.PageFor(pages, "Mpv_osd_bar"), Is.SameAs(osd),
                "the old anchor-key route must still resolve");
            Assert.That(SettingsRouting.PageFor(pages, SettingsBrowsePages.ShortcutInputPage), Is.SameAs(shortcuts));
            Assert.That(SettingsRouting.PageFor(pages, "Input & interaction"), Is.SameAs(shortcuts));
            Assert.That(SettingsRouting.PageFor(pages, "Mpv_input_commands"), Is.SameAs(shortcuts));
            Assert.That(SettingsRouting.PageFor(pages, "not-a-page"), Is.Null);
        });
    }
}
