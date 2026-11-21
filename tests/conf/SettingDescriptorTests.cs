using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

[TestFixture]
public sealed class SettingDescriptorTests
{
    [TestCase("CurrentLanguage", "program")]
    [TestCase("Speed", "playback")]
    [TestCase("VolumeMax", "audio")]
    [TestCase("Hwdec", "video")]
    [TestCase("OsdLevel", "window")]
    [TestCase("ActionOpenMpvConf", "tools")]
    [TestCase("ThemeType", "window")]
    [TestCase("Shortcut:pause", "shortcuts")]
    public void CommonOptionsBelongToOneBasicCategory(string key, string category)
    {
        var descriptor = SettingDescriptor.Describe(key, null);

        Assert.That(descriptor.IsBasic, Is.True);
        Assert.That(descriptor.BasicCategory, Is.EqualTo(category));
        Assert.That(SettingDescriptor.BasicCategories, Does.Contain(category));
    }

    [TestCase("CacheSecs", "cache-secs")]
    public void TechnicalOptionsStayInAdvancedSettings(string key, string? mpvName)
    {
        var descriptor = SettingDescriptor.Describe(key, mpvName);

        Assert.That(descriptor.IsBasic, Is.False);
        Assert.That(descriptor.MpvName, Is.EqualTo(mpvName));
        Assert.That(descriptor.Destination, Is.EqualTo(SettingDestination.AdvancedCard));
    }

    [Test]
    public void ManualGeneratedOptionKeepsItsConfigurationName()
    {
        var descriptor = SettingDescriptor.Describe("Mpv_audio_resample_filter_size", "audio-resample-filter-size");

        Assert.That(descriptor.Destination, Is.EqualTo(SettingDestination.ConfigurationFile));
        Assert.That(descriptor.IsGraphical, Is.False);
        Assert.That(descriptor.MpvName, Is.EqualTo("audio-resample-filter-size"));
    }
}
