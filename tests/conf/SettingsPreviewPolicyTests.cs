using mpv_winui.Domains.Settings.Layout;
namespace mpv_conf_test;
[TestFixture]
public class SettingsPreviewPolicyTests
{
    [TestCase("desktop", "ThemeType", "desktop")]
    [TestCase("desktop", "ControlBarLayout", "controls")]
    [TestCase("subtitles", "SubFont", "subtitle-style")]
    [TestCase("subtitles", "SubPos", "subtitle-position")]
    [TestCase("osd", "OsdFont", "osd-style")]
    [TestCase("osd", "OsdAlignY", "osd-position")]
    public void PreviewRepresentsTheSelectedLeaf(string category, string key, string expected)
        => Assert.That(SettingsPreviewPolicy.Resolve(category, new[] { key }), Is.EqualTo(expected));
    [TestCase("desktop", "VideoLibraryFolders")]
    [TestCase("subtitles", "SubAuto")]
    [TestCase("osd", "OsdDuration")]
    [TestCase("network", "Cache")]
    public void UnrelatedLeavesHaveNoDecorativePreview(string category, string key)
        => Assert.That(SettingsPreviewPolicy.Resolve(category, new[] { key }), Is.Null);
    [TestCase("desktop")]
    [TestCase("subtitles")]
    [TestCase("osd")]
    public void CategoryOverviewHasNoPreview(string category)
        => Assert.That(SettingsPreviewPolicy.Resolve(category, null), Is.Null);
}
