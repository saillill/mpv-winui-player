using mpv_winui.Domains.Settings.Layout;
namespace mpv_winui_test;

[TestFixture]
public sealed class SettingsNavigationHistoryTests
{
    [Test]
    public void BackRestoresLeafCategoryAndScrollAcrossBranches()
    {
        var history = new SettingsNavigationHistory();
        var root = new SettingsLocation("desktop", null, false, "");
        var leaf = new SettingsLocation("desktop", "ThemeType", false, "");
        var advanced = new SettingsLocation("video", "ToneMapping", true, "");
        history.Visit(root, 0);
        history.Visit(leaf, 240);
        history.Visit(advanced, 72);
        Assert.That(history.Back(), Is.EqualTo(leaf with { Offset = 72 }));
        Assert.That(history.Back(), Is.EqualTo(root with { Offset = 240 }));
        Assert.That(history.CanGoBack, Is.False);
        Assert.That(history.Back(), Is.Null);
    }

    [Test]
    public void EditingSearchCoalescesAndReturnsToOriginalLeaf()
    {
        var history = new SettingsNavigationHistory();
        var leaf = new SettingsLocation("audio", "AudioDevice", false, "");
        history.Visit(leaf, 0);
        history.Visit(new("audio", null, false, "sub"), 80);
        history.Visit(new("audio", null, false, "sub-font"), 0);
        Assert.That(history.Back(), Is.EqualTo(leaf with { Offset = 80 }));
        Assert.That(history.CanGoBack, Is.False);
    }

    [Test]
    public void RebuildOfSameStableLocationDoesNotCreateHistory()
    {
        var history = new SettingsNavigationHistory();
        history.Visit(new("desktop", "CurrentLanguage", false, ""), 0);
        history.Visit(new("desktop", "CurrentLanguage", false, ""), 60);
        Assert.That(history.CanGoBack, Is.False);
    }

    [TestCase("program")]
    [TestCase("window")]
    [TestCase("input")]
    public void LegacySourceCategoriesShareDesktopBrowseLocation(string source)
        => Assert.That(SettingDescriptor.BrowseCategoryKey(source), Is.EqualTo("desktop"));
}
