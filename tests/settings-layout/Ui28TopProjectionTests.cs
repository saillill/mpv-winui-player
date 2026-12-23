using mpv_winui.Domains.Settings;
using mpv_winui.Domains.Settings.Layout;
using mpv_winui.Domains.SettingsModel;
using mpv_winui.Platform.FileSystem;
using NUnit.Framework;

namespace mp_layout_test;

/// <summary>
/// UI28 compatibility through the real SettingsPage.ApplyCategoryLayout
/// compiled into this host. Old categoryOrder/hiddenCategories are read as
/// display aliases; projection alone does not rewrite the layout object.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class Ui28TopProjectionTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-ui28-projection-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        AppData.Root = _root;
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // A temp-cleanup failure must not mask an assertion result.
        }
    }

    private SettingsPage NewPage(SettingsLayout layout)
    {
        var page = new SettingsPage();
        page.HostReset(_root);
        page.HostSetLayout(layout);
        return page;
    }

    private static List<(string Key, string Label)> AllPairs() =>
        SettingsTopNavigation.CategoryOrder
            .Select(key => (key, key))
            .Append(("cat:mine", "My category"))
            .ToList();

    [Test]
    public void OldOrderHiddenAndCustomCategoryProjectToUi28WithoutMutatingLayout()
    {
        var layout = new SettingsLayout
        {
            CategoryOrder = ["video", "desktop", "tools", "cat:mine"],
            HiddenCategories = ["audio"],
        };
        var page = NewPage(layout);
        var beforeOrder = layout.CategoryOrder.ToList();
        var beforeHidden = layout.HiddenCategories.ToList();
        var pairs = AllPairs();

        page.HostApplyCategoryLayout(pairs);

        Assert.That(pairs.Select(pair => pair.Key), Is.EqualTo(new[]
        {
            "video", "general", "about", "cat:mine", "appearance", "playback",
            "subtitles", "music", "network", "shortcuts-actions", "components",
        }));
        Assert.That(pairs, Has.None.Matches<(string Key, string Label)>(pair => pair.Key == "audio"));
        Assert.That(layout.CategoryOrder, Is.EqualTo(beforeOrder), "read projection must not rewrite old order");
        Assert.That(layout.HiddenCategories, Is.EqualTo(beforeHidden), "read projection must not rewrite old hidden list");
        Assert.That(layout.Version, Is.EqualTo(SettingsLayout.CurrentVersion));
    }

    [Test]
    public void LegacyCategoryRenameNamesItsPrimarySuccessorUntilExplicitReset()
    {
        var layout = new SettingsLayout();
        layout.Entries["category-label:desktop"] = new SettingsLayoutEntry { Label = "My general", Scope = "all" };
        layout.Entries["category-label:tools"] = new SettingsLayoutEntry { Label = "My tools", Scope = "all" };
        var page = NewPage(layout);
        Assert.Multiple(() =>
        {
            Assert.That(page.HostCategoryCaption("general"), Is.EqualTo("My general"));
            Assert.That(page.HostCategoryCaption("about"), Is.EqualTo("My tools"));
            Assert.That(page.HostCategoryCaption("appearance"), Is.EqualTo("Appearance"));
            Assert.That(layout.Entries.ContainsKey("category-label:desktop"), Is.True,
                "reading an old rename must not delete or migrate it");
        });

        page.RenameCategory("general", "General", allLanguages: true);

        Assert.Multiple(() =>
        {
            Assert.That(page.HostCategoryCaption("general"), Is.EqualTo("General"));
            Assert.That(layout.Entries.ContainsKey("category-label:general"), Is.False);
            Assert.That(layout.Entries.ContainsKey("category-label:desktop"), Is.False,
                "explicit reset must not let the old rename reappear through the alias");
            Assert.That(page.HostCategoryCaption("about"), Is.EqualTo("My tools"),
                "resetting General must not disturb another class");
        });
    }

    [Test]
    public void NewTopOrderAndHiddenFlagsOverrideLegacyAliasesAtDisplayTime()
    {
        var layout = new SettingsLayout
        {
            CategoryOrder = ["desktop", "music", "appearance", "cat:mine"],
            HiddenCategories = ["about", "desktop"],
        };
        var page = NewPage(layout);
        var pairs = AllPairs();

        page.HostApplyCategoryLayout(pairs);

        var keys = pairs.Select(pair => pair.Key).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(keys.Take(3), Is.EqualTo(new[] { "music", "appearance", "cat:mine" }));
            Assert.That(keys, Does.Not.Contain("about"), "new top hiding works");
            Assert.That(keys, Does.Not.Contain("general"), "legacy desktop hiding projects to general");
            Assert.That(keys, Does.Contain("music"));
            Assert.That(keys, Does.Contain("cat:mine"));
            Assert.That(layout.HiddenCategories, Is.EqualTo(new[] { "about", "desktop" }));
        });
    }

    [Test]
    public void Ui28HostDoublePersistsTheElevenCurrentKeysAndNoRetiredLegacyKeys()
    {
        // The layout host supplies its own CategoryKeys because it does not
        // compile the WinUI SettingsPage.xaml.cs. Keep that double aligned with
        // production: a tree drag appends the unlisted built-ins, and those
        // must be the UI28 keys rather than the retired 12-key legacy table.
        var layout = new SettingsLayout();
        var page = NewPage(layout);

        page.StoreTreeOrder(["video", "general", "cat:mine"], ["SectionVideoDecode"]);

        var order = layout.CategoryOrder;
        Assert.Multiple(() =>
        {
            Assert.That(order.Take(3), Is.EqualTo(new[] { "video", "general", "cat:mine" }));
            Assert.That(order.Distinct().Count(), Is.EqualTo(order.Count));
            Assert.That(order, Is.SupersetOf(SettingsTopNavigation.CategoryOrder));
            Assert.That(order, Does.Not.Contain("program"));
            Assert.That(order, Does.Not.Contain("tools"));
            Assert.That(order, Does.Not.Contain("window"));
        });

        page.CreateCategory("General", "\uE713");
        Assert.That(page.HostLayout.CustomCategories, Is.Empty,
            "the host double must reject a name already used by the UI28 General class");
    }
}
