using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Platform.FileSystem;
using HostAppContext = mpv_winui.AppContext;

namespace mp_layout_test;

/// <summary>
/// UI30b regressions against the real layout edit/projection code. The
/// production tree's folder-list projection is compiled into this host too, so
/// the right-hand option pane and the customize tree are checked side by side
/// on real JSON round trips in per-test temp roots.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class Ui30bLayoutTests
{
    private string _root = string.Empty;
    private string LayoutPath => Path.Combine(_root, "mpv", "settings-layout.json");

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-ui30b-layout-tests", Guid.NewGuid().ToString("N"));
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

    private static List<Option> Rebuild(SettingsPage page) =>
        page.HostRebuildProjected(Ui29LegacyWorld.Build());

    private static Option Row(IEnumerable<Option> options, string key) =>
        options.Single(o => o.Key == key);

    private static string[] RightPaneSectionIds(IEnumerable<Option> options, SettingsPage page, string categoryKey)
    {
        var caption = page.HostCategoryCaption(categoryKey);
        return options
            .Where(o => string.Equals(o.Category, caption, StringComparison.Ordinal) && o.SectionId is not null)
            .Select(o => o.SectionId!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static string[] TreeSectionIds(SettingsPage page, string categoryKey) =>
        page.HostSectionsOf(categoryKey).Select(section => section.Id).ToArray();

    private static SettingsPage Reopen(string root, string layoutPath)
    {
        var reopened = new SettingsPage();
        reopened.HostReset(root);
        reopened.HostSetLayout(SettingsLayoutStore.LoadFrom(layoutPath));
        return reopened;
    }

    [Test]
    public void EmptyFolderMoveUpReordersOptionsAndTreeAcrossReopenWithoutMergingSameNameFolders()
    {
        var page = NewPage();
        Rebuild(page);

        // The UI30 path: an old projected empty folder is already present and
        // a same-named folder is created in another presentation class. The
        // old folder is populated and projects to Appearance; the new #2 is
        // empty and stays in General. Same display name, different identities.
        page.CreateSection("general", "DeskBoard");
        const string added = "sec:DeskBoard#2";
        var layout = page.HostLayout;
        Assert.That(layout.FindSection(added), Is.Not.Null);
        Assert.That(layout.CustomSections.Where(s => s.Name == "DeskBoard").Select(s => s.Id),
            Is.EquivalentTo(new[] { Ui29LegacyWorld.DeskBoard, added }));

        var before = Rebuild(page);
        var beforeIds = RightPaneSectionIds(before, page, "general");
        Assert.Multiple(() =>
        {
            Assert.That(beforeIds, Does.Contain(Ui29LegacyWorld.OldEmpty).And.Contain(added));
            Assert.That(beforeIds[^2..], Is.EqualTo(new[] { Ui29LegacyWorld.OldEmpty, added }),
                "a freshly created empty folder starts after the existing folder at the tail");
            Assert.That(TreeSectionIds(page, "general"), Is.EqualTo(beforeIds));
        });

        page.MoveSection(added, -1, page.HostCategoryCaption("general"));
        var expected = beforeIds.ToArray();
        var swappedAt = Array.IndexOf(expected, added);
        (expected[swappedAt], expected[swappedAt - 1]) = (expected[swappedAt - 1], expected[swappedAt]);
        Assert.That(expected[^2..], Is.EqualTo(new[] { added, Ui29LegacyWorld.OldEmpty }));

        Assert.That(layout.SectionOrder.IndexOf(added), Is.LessThan(layout.SectionOrder.IndexOf(Ui29LegacyWorld.OldEmpty)),
            "the menu gesture must persist the displayed swap");
        var after = Rebuild(page);
        Assert.Multiple(() =>
        {
            Assert.That(RightPaneSectionIds(after, page, "general"), Is.EqualTo(expected),
                "the right-hand options pane must follow SectionOrder for two empty folders");
            Assert.That(TreeSectionIds(page, "general"), Is.EqualTo(expected),
                "the customize tree must show the same order as the right-hand pane");
            Assert.That(page.HostSectionPresentation(Ui29LegacyWorld.DeskBoard), Is.EqualTo("appearance"));
            Assert.That(page.HostSectionPresentation(added), Is.EqualTo("general"));
            Assert.That(Row(after, "ThemeType").SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard));
            Assert.That(Row(after, "TitleBar").SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard));
            Assert.That(Row(after, "CurrentLanguage").SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard),
                "moving the new empty #2 must not move rows out of the old same-named folder");
            Assert.That(TreeSectionIds(page, "appearance"), Does.Contain(Ui29LegacyWorld.DeskBoard).And.Not.Contain(added));
            Assert.That(TreeSectionIds(page, "general"), Does.Not.Contain(Ui29LegacyWorld.DeskBoard));
            Assert.That(page.HostSectionsOf("appearance").Single(s => s.Id == Ui29LegacyWorld.DeskBoard).Caption,
                Is.EqualTo("DeskBoard"));
            Assert.That(page.HostSectionsOf("general").Single(s => s.Id == added).Caption,
                Is.EqualTo("DeskBoard"));
        });

        var reopened = Reopen(_root, LayoutPath);
        var reopenedOptions = Rebuild(reopened);
        Assert.Multiple(() =>
        {
            Assert.That(RightPaneSectionIds(reopenedOptions, reopened, "general"), Is.EqualTo(expected));
            Assert.That(TreeSectionIds(reopened, "general"), Is.EqualTo(expected));
            Assert.That(reopened.HostSectionPresentation(Ui29LegacyWorld.DeskBoard), Is.EqualTo("appearance"));
            Assert.That(reopened.HostSectionPresentation(added), Is.EqualTo("general"));
            Assert.That(Row(reopenedOptions, "ThemeType").SectionId, Is.EqualTo(Ui29LegacyWorld.DeskBoard));
            Assert.That(reopenedOptions.Any(o => o.SectionId == added && !o.Key.StartsWith("custom-section:")), Is.False,
                "the empty #2 must remain empty after reopening; it must not adopt same-named old members");
        });
    }

    [Test]
    public void EmptyAndPopulatedFoldersShareOneOrderThroughHideRestoreAndReopen()
    {
        var page = NewPage();
        Rebuild(page);
        page.CreateSection("video", "EmptyVideo");
        const string emptyId = "sec:EmptyVideo";
        Assert.That(page.HostLayout.FindSection(emptyId), Is.Not.Null);

        var initial = Rebuild(page);
        var beforeMove = RightPaneSectionIds(initial, page, "video");
        Assert.Multiple(() =>
        {
            Assert.That(beforeMove, Does.Contain("SectionVideoDecode")
                .And.Contain(Ui29LegacyWorld.VideoOne).And.Contain(emptyId));
            Assert.That(beforeMove[^2..], Is.EqualTo(new[] { Ui29LegacyWorld.VideoOne, emptyId }),
                "the new empty folder starts at the tail after the populated old folder");
            Assert.That(TreeSectionIds(page, "video"), Is.EqualTo(beforeMove));
        });

        // Move up once: the empty folder swaps with the populated old folder,
        // but keeps its slot after the earlier real folders. This is the mixed
        // empty/non-empty order the old append-only path could not render.
        page.MoveSection(emptyId, -1, page.HostCategoryCaption("video"));
        var expected = beforeMove.ToArray();
        var swappedAt = Array.IndexOf(expected, emptyId);
        (expected[swappedAt], expected[swappedAt - 1]) = (expected[swappedAt - 1], expected[swappedAt]);
        Assert.That(expected[^2..], Is.EqualTo(new[] { emptyId, Ui29LegacyWorld.VideoOne }));
        var moved = Rebuild(page);
        Assert.Multiple(() =>
        {
            Assert.That(RightPaneSectionIds(moved, page, "video"), Is.EqualTo(expected));
            Assert.That(TreeSectionIds(page, "video"), Is.EqualTo(expected));
            Assert.That(page.HostLayout.SectionOrder.IndexOf(emptyId),
                Is.LessThan(page.HostLayout.SectionOrder.IndexOf(Ui29LegacyWorld.VideoOne)));
        });

        // Hiding either side must not collapse the empty placeholder to the end
        // or lose its slot. The tree still lists hidden folders; the placeholder
        // carries the explicit hidden flags the row menu reads.
        page.SetSectionHidden(emptyId, true);
        var emptyHidden = Rebuild(page);
        var hiddenPlaceholder = Row(emptyHidden, "custom-section:" + emptyId);
        Assert.Multiple(() =>
        {
            Assert.That(hiddenPlaceholder.IsVisible, Is.False);
            Assert.That(hiddenPlaceholder.IsHiddenByUser, Is.True);
            Assert.That(hiddenPlaceholder.IsHiddenSection, Is.True);
            Assert.That(RightPaneSectionIds(emptyHidden, page, "video"), Is.EqualTo(expected));
            Assert.That(TreeSectionIds(page, "video"), Is.EqualTo(expected));
        });

        page.SetSectionHidden(Ui29LegacyWorld.VideoOne, true);
        var bothHidden = Rebuild(page);
        Assert.Multiple(() =>
        {
            Assert.That(Row(bothHidden, "V2").IsHiddenSection, Is.True);
            Assert.That(Row(bothHidden, "V2").IsVisible, Is.False);
            Assert.That(RightPaneSectionIds(bothHidden, page, "video"), Is.EqualTo(expected));
            Assert.That(TreeSectionIds(page, "video"), Is.EqualTo(expected));
        });

        page.RestoreHiddenSections();
        var restored = Rebuild(page);
        Assert.Multiple(() =>
        {
            Assert.That(page.HostLayout.HiddenSections, Is.Empty);
            Assert.That(Row(restored, "custom-section:" + emptyId).IsVisible, Is.True);
            Assert.That(Row(restored, "V2").IsVisible, Is.True);
            Assert.That(Row(restored, "V2").SectionId, Is.EqualTo(Ui29LegacyWorld.VideoOne));
            Assert.That(RightPaneSectionIds(restored, page, "video"), Is.EqualTo(expected));
            Assert.That(TreeSectionIds(page, "video"), Is.EqualTo(expected));
        });

        var reopened = Reopen(_root, LayoutPath);
        var reopenedOptions = Rebuild(reopened);
        Assert.Multiple(() =>
        {
            Assert.That(RightPaneSectionIds(reopenedOptions, reopened, "video"), Is.EqualTo(expected));
            Assert.That(TreeSectionIds(reopened, "video"), Is.EqualTo(expected));
            Assert.That(reopenedOptions.Single(o => o.Key == "custom-section:" + emptyId).IsVisible, Is.True);
            Assert.That(reopened.HostSectionPresentation(emptyId), Is.EqualTo("video"));
            Assert.That(reopened.HostSectionPresentation(Ui29LegacyWorld.VideoOne), Is.EqualTo("video"));
        });
    }
}
