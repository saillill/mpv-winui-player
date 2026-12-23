using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI23 regressions for the last ordinary page that still used the classic
/// list (video -> RIFE interpolation), plus table-driven coverage of every
/// video leaf. Row counts come from the real tables; no dynamic shortcut list
/// or fixed per-leaf total is asserted here.
/// </summary>
[TestFixture]
public sealed class SettingsUi23Tests
{
    [Test]
    public void InterpolationLeafKeepsItsOriginalActionRowsAndRemainsAnOrdinaryDetail()
    {
        const string group = SettingsBrowsePages.VideoInterpolationGroup;
        var keys = SettingsBrowsePages.VideoLeafKeys(group);
        Assert.That(keys, Is.Not.Empty);
        Assert.That(keys, Is.Unique);
        Assert.That(keys, Does.Contain("InterpStatus"));
        Assert.That(keys, Does.Contain("ActionInterpEnable"));
        Assert.That(keys, Does.Contain("ActionInterpRuntime"));
        Assert.That(keys, Does.Contain("ActionInterpCore"));
        Assert.That(keys, Does.Contain("ActionInterpUseCore"));
        Assert.That(keys, Does.Contain("InterpModel"));
        Assert.That(keys, Does.Contain("ActionInterpReprobe"));

        var page = SettingsBrowsePages.VideoPageFor(group);
        Assert.That(page, Is.Not.Null);
        Assert.That(page!.DetailOnly, Is.False);
        Assert.That(page.Glyph, Is.Not.Empty);
        Assert.That(SettingsBrowsePages.IsVideoPage(group), Is.True);
        Assert.That(SettingsBrowsePages.IsDetailGroup(group), Is.False);
        Assert.That(SettingsBrowsePages.IsSemanticPage(group), Is.False);
        Assert.That(SettingsBrowsePages.VideoPageOrder(group),
            Is.LessThan(SettingsBrowsePages.VideoPages.Count(item => !item.DetailOnly)));
        foreach (var key in keys)
        {
            Assert.That(SettingsBrowsePages.VideoLeafFor(key), Is.EqualTo(group), key);
            Assert.That(SettingsBrowsePages.GroupOverride("video", key, "SectionInterpolation"),
                Is.EqualTo(group), key);
            Assert.That(SettingDescriptor.Describe(key, null).IsGraphical, Is.True, key);
        }
    }

    [Test]
    public void InterpolationBuildsOneUnsplitOrdinaryPageAndReturnsToTheVideoRoot()
    {
        const string group = SettingsBrowsePages.VideoInterpolationGroup;
        var keys = SettingsBrowsePages.VideoLeafKeys(group);
        var rows = keys
            .Select(key => new SettingsBrowseRow(key, group, "Frame interpolation (RIFE)", true))
            .ToList();
        var pages = SettingsBrowsePages.Build(rows);

        Assert.That(pages, Has.Count.EqualTo(1));
        var page = SettingsRouting.PageFor(pages, group);
        Assert.That(page, Is.Not.Null);
        Assert.That(page!.Address, Is.EqualTo(group));
        Assert.That(page.IsAdvanced, Is.False);
        Assert.That(page.IsDirect, Is.False);
        Assert.That(page.Keys, Is.EqualTo(keys));
        Assert.That(SettingsRouting.ParentOf(pages, page), Is.Null);
        Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 0),
            Is.EqualTo(SettingsBreadcrumbTarget.Root));
        Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 1),
            Is.EqualTo(SettingsBreadcrumbTarget.None));

        var history = new SettingsNavigationHistory();
        history.Visit(new("video", null, false, ""), 0);
        history.Visit(new("video", page.Address, false, ""), 0);
        Assert.That(history.Back()!.Anchor, Is.Null);
    }

    [Test]
    public void EveryVideoLeafStillResolvesToItsTableOwnedPageWithoutFixedCounts()
    {
        Assert.That(SettingsBrowsePages.VideoLeaves, Is.Not.Empty);
        foreach (var (group, keys) in SettingsBrowsePages.VideoLeaves)
        {
            if (group == SettingsBrowsePages.VideoInterpolationGroup)
            {
                continue;
            }

            Assert.That(keys, Is.Not.Empty, group);
            Assert.That(keys, Is.Unique, group);
            Assert.That(SettingsBrowsePages.IsVideoPage(group), Is.True, group);
            Assert.That(SettingsBrowsePages.VideoPageFor(group), Is.Not.Null, group);
            foreach (var key in keys)
            {
                Assert.That(SettingsBrowsePages.VideoLeafFor(key), Is.EqualTo(group), key);
                Assert.That(SettingsBrowsePages.GroupOverride("video", key, null),
                    Is.EqualTo(group), key);
            }
        }
    }
}
