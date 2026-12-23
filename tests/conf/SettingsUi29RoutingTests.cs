using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI29 targeted search-path / return routing over the UI28 eleven classes:
/// a moved old row must resolve only through the page that really renders it,
/// and the path's category + page anchor must come back to that same class.
/// Pure logic, no UI or stored configuration.
/// </summary>
[TestFixture]
public sealed class SettingsUi29RoutingTests
{
    [Test]
    public void MovedOldRowResolvesOnlyThroughItsProjectedCustomFolderAndReturnsThere()
    {
        var pages = SettingsBrowsePages.Build(new[]
        {
            new SettingsBrowseRow("ThemeType", "sec:DeskBoard", "DeskBoard", false, true, true),
            new SettingsBrowseRow("TitleBar", "sec:DeskBoard", "DeskBoard", false, true, true),
        });
        var folder = pages.Single(page => page.Address == "sec:DeskBoard");
        var realPath = new SettingsSearchPath(
            "appearance", "Appearance", folder.Address, "DeskBoard", "DeskBoard", false, true);
        var staleOldPage = realPath with { PageAddress = SettingsBrowsePages.DesktopAppearancePage };

        Assert.Multiple(() =>
        {
            Assert.That(folder.Keys, Is.EquivalentTo(new[] { "ThemeType", "TitleBar" }));
            Assert.That(realPath.DisplayText, Is.EqualTo("Appearance › DeskBoard"),
                "repeated folder/page/group captions are not repeated in the path label");
            var resolved = SettingsSearch.ResolvePage(pages, realPath, "ThemeType");
            Assert.That(resolved, Is.Not.Null);
            Assert.That(resolved!.Address, Is.EqualTo("sec:DeskBoard"));
            Assert.That(SettingsSearch.ResolvePage(pages, staleOldPage, "ThemeType"), Is.Null,
                "the row no longer lives on the unfiled old appearance page");
            Assert.That(SettingsTopNavigation.ResolveRoute("appearance", folder.Address),
                Is.EqualTo(("appearance", "sec:DeskBoard")),
                "following the path's class + folder anchor lands back on the same page");
        });
    }

    [Test]
    public void CustomCategoryFolderAnchorIsKeptIntactForReturnNavigation()
    {
        var folderId = "sec:MyFolder";
        var placeholderKey = "custom-section:" + folderId;
        var pages = SettingsBrowsePages.Build(new[]
        {
            new SettingsBrowseRow(placeholderKey, folderId, "MyFolder", false, true, true),
        });
        var page = pages.Single(p => p.Address == folderId);
        var path = new SettingsSearchPath(
            "cat:mine", "My category", page.Address, "MyFolder", "MyFolder", false, true);

        Assert.Multiple(() =>
        {
            Assert.That(SettingsSearch.ResolvePage(pages, path, placeholderKey), Is.Not.Null);
            Assert.That(SettingsTopNavigation.ResolveRoute("cat:mine", page.Address),
                Is.EqualTo(("cat:mine", folderId)));
        });
    }

    [TestCase("osd-behavior", "appearance")]
    [TestCase("appearance", "appearance")]
    [TestCase("desktop-window", "appearance")]
    [TestCase("general-application", "general")]
    [TestCase("about-update", "about")]
    [TestCase("music-library", "general")]
    [TestCase("shortcuts-input", "shortcuts-actions")]
    [TestCase("video-screenshot", "video")]
    [TestCase("tools-diagnostics", "general")]
    [TestCase("tools-config", "general", "desktop-config")]
    [TestCase("audio-online", "music")]
    [TestCase("desktop-encoding", "video")]
    public void OldDetailAddressesNormalizeToTheirUi28ClassAndStayStable(
        string pageAddress, string expectedClass, string? target = null)
    {
        var resolved = SettingsTopNavigation.ResolveRoute("osd", pageAddress);
        Assert.Multiple(() =>
        {
            Assert.That(resolved, Is.EqualTo((expectedClass, target ?? pageAddress)));
            Assert.That(SettingsTopNavigation.ResolveRoute(expectedClass, resolved.Section),
                Is.EqualTo(resolved), "a second hop must not drift the address");
        });
    }

    [Test]
    public void ShortcutsClassActionsStayOnItsNewClassAnchor()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SettingsTopNavigation.ResolveRoute("shortcuts-actions", "osd-text"),
                Is.EqualTo(("appearance", "osd-behavior")));
            Assert.That(SettingsTopNavigation.ResolveRoute("components", "SectionComponents"),
                Is.EqualTo(("components", "SectionComponents")));
            Assert.That(SettingsTopNavigation.ResolveRoute("tools", "ComponentCenter"),
                Is.EqualTo(("components", "SectionComponents")));
        });
    }
}
