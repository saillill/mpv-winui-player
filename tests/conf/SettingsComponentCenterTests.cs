using mpv_winui.Domains.Settings.Layout;
using NUnit.Framework;
using System.Linq;

namespace mpv_conf_test;

/// <summary>
/// The route and the moved rows of the component centre.
///
/// <para>These are data assertions, not drawing assertions: the defect they
/// prevent is a navigation that lands on the wrong page or a Back step that
/// skips the DLSS 5 detail. The UI-03 round already proved that a wrong tag
/// falls through silently; this fixture keeps the new tag and the focus request
/// on the same stable ids the page uses.</para>
/// </summary>
[TestFixture]
public sealed class SettingsComponentCenterTests
{
    [Test]
    public void ANormalOpenDoesNotRequestFocus()
    {
        Assert.That(SettingsComponentCenter.FocusId(fromDlss5Detail: false), Is.Null);
    }

    [Test]
    public void TheDlss5DetailRequestsTheDlss5Entry()
    {
        Assert.That(SettingsComponentCenter.FocusId(fromDlss5Detail: true),
            Is.EqualTo(SettingsComponentCenter.Dlss5EntryId));
    }

    [Test]
    public void TheAddressesAreStableAndNotLocalized()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SettingsComponentCenter.PageKey, Is.EqualTo("ComponentCenter"));
            Assert.That(SettingsComponentCenter.Dlss5EntryId, Is.EqualTo("dlss5"));
            Assert.That(SettingsComponentCenter.NavigationTag, Is.EqualTo("navigation:component-center"));
        });
    }

    [Test]
    public void BackFromTheComponentCentreReturnsToTheDlss5Detail()
    {
        var pages = SettingsBrowsePages.Build([
            new("ActionDlss5Preview", SettingsBrowsePages.VideoDlss5Group, "DLSS 5", true),
            new("NvidiaDlss5Status", SettingsBrowsePages.VideoDlss5Group, "DLSS 5", false),
        ]);
        var dlss = SettingsRouting.PageFor(pages, SettingsBrowsePages.VideoDlss5Group)!;
        var history = new SettingsNavigationHistory();

        history.Visit(new("video", null, false, ""), 0);
        history.Visit(new("video", dlss.Address, false, ""), 0);
        history.Visit(new("tools", SettingsComponentCenter.PageKey, false, ""), 0);

        Assert.Multiple(() =>
        {
            Assert.That(history.CanGoBack, Is.True);
            Assert.That(history.Back()!.Anchor, Is.EqualTo(dlss.Address),
                "one Back step from the component centre must land on the DLSS 5 detail, not the category");
            Assert.That(history.Back()!.Anchor, Is.Null);
        });
    }

    [Test]
    public void OpeningTheComponentCentreAgainDoesNotPushASecondBackStep()
    {
        var history = new SettingsNavigationHistory();
        var detail = new SettingsLocation("video", SettingsBrowsePages.VideoDlss5Group, false, "");
        var centre = new SettingsLocation("tools", SettingsComponentCenter.PageKey, false, "");

        history.Visit(detail, 0);
        history.Visit(centre, 0);
        history.Visit(centre, 0);

        Assert.That(history.Back()!.Anchor, Is.EqualTo(detail.Anchor));
        Assert.That(history.CanGoBack, Is.False, "the second identical visit must not add another step");
    }

    [Test]
    public void TheThreeOldDetailRowsAreTheMovedSet()
    {
        Assert.That(SettingsComponentCenter.Dlss5MovedKeys, Is.EquivalentTo(new[]
        {
            "ActionDlss5PickRuntime",
            "ActionDlss5Reprobe",
            "NvidiaDlss5Status",
        }));
    }

    [Test]
    public void MovedRowsKeepTheirKeysAndStayOwnedByTheDlss5Leaf()
    {
        var leaf = SettingsBrowsePages.VideoLeafKeys(SettingsBrowsePages.VideoDlss5Group);

        Assert.Multiple(() =>
        {
            foreach (var key in SettingsComponentCenter.Dlss5MovedKeys)
            {
                Assert.That(SettingsComponentCenter.IsDlss5Moved(key), Is.True, key);
                Assert.That(leaf, Does.Contain(key), key);
            }

            Assert.That(SettingsComponentCenter.IsDlss5Moved("ActionDlss5Preview"), Is.False);
        });
    }

    [Test]
    public void TheMovedRowsAreNotAlsoNormalRowsOfAnotherVideoLeaf()
    {
        var otherKeys = SettingsBrowsePages.VideoLeaves
            .Where(leaf => leaf.Group != SettingsBrowsePages.VideoDlss5Group)
            .SelectMany(leaf => leaf.Keys)
            .ToHashSet();

        Assert.That(SettingsComponentCenter.Dlss5MovedKeys.Where(otherKeys.Contains), Is.Empty);
    }
}
