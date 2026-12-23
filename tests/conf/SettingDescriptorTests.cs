using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

[TestFixture]
public sealed class SettingDescriptorTests
{
    [TestCase("CurrentLanguage", "program")]
    [TestCase("Speed", "playback")]
    [TestCase("VolumeMax", "audio")]
    [TestCase("Hwdec", "video")]
    [TestCase("OsdLevel", "osd")]
    [TestCase("ActionOpenMpvConf", "tools")]
    [TestCase("ThemeType", "window")]
    [TestCase("Shortcut:pause", "shortcuts")]
    [TestCase("InputIme", "window")]
    [TestCase("InputIpcServer", "tools")]
    [TestCase("TestMpvCommandLog", "tools")]
    [TestCase("TestOsdMessage", "osd")]
    [TestCase("Mpv_video_crop", "video")]
    [TestCase("Mpv_sub_border_style", "subtitles")]
    [TestCase("Mpv_sub_speed", "subtitles")]
    [TestCase("AccentColorMode", "window")]
    [TestCase("AccentColor", "window")]
    [TestCase("Mpv_cookies", "network")]
    [TestCase("Mpv_curl_enabled", "network")]
    [TestCase("Mpv_curl_http_version", "network")]
    [TestCase("Mpv_hls_bitrate", "network")]
    [TestCase("Mpv_rtsp_transport", "network")]
    [TestCase("Mpv_stream_buffer_size", "network")]
    [TestCase("Mpv_tls_ca_file", "network")]
    [TestCase("Mpv_tls_cert_file", "network")]
    [TestCase("Mpv_tls_key_file", "network")]
    [TestCase("Mpv_demuxer_seekable_cache", "network")]
    public void OptionsWithCategoryOverridesBelongToASettingsPage(string key, string category)
    {
        var descriptor = SettingDescriptor.Describe(key, null);

        Assert.That(descriptor.Destination, Is.EqualTo(SettingDestination.SettingsPage));
        Assert.That(descriptor.CategoryOverride, Is.EqualTo(category));
        Assert.That(SettingDescriptor.BrowseCategoryOrder, Does.Contain(SettingDescriptor.BrowseCategoryKey(category)));
    }

    [Test]
    public void OverlayAndNetworkHaveIndependentBrowseCategories()
    {
        Assert.That(SettingDescriptor.BrowseCategoryOrder, Does.Contain("osd"));
        Assert.That(SettingDescriptor.BrowseCategoryOrder, Does.Contain("network"));
    }

    [TestCase("CacheSecs", "cache-secs")]
    public void CacheOptionsUseTheirExistingCategoryPage(string key, string? mpvName)
    {
        var descriptor = SettingDescriptor.Describe(key, mpvName);

        Assert.That(descriptor.CategoryOverride, Is.Null);
        Assert.That(descriptor.MpvName, Is.EqualTo(mpvName));
        Assert.That(descriptor.Destination, Is.EqualTo(SettingDestination.SettingsPage));
        Assert.That(descriptor.IsGraphical, Is.True);
    }

    [TestCase("Mpv_volume")]
    [TestCase("Mpv_osd_bar")]
    [TestCase("Mpv_demuxer")]
    [TestCase("Mpv_input_builtin_bindings")]
    [TestCase("Mpv_allow_delayed_peak_detect")]
    [TestCase("Mpv_sub_filter_regex")]
    public void GeneratedMpvOptionRemainsGraphicalOnItsDesignedPage(string key)
    {
        var descriptor = SettingDescriptor.Describe(key, "mpv-option");

        Assert.Multiple(() =>
        {
            Assert.That(SettingsBrowsePages.IsDesignedSettingKey(key), Is.True, key);
            Assert.That(descriptor.Destination, Is.EqualTo(SettingDestination.SettingsPage), key);
            Assert.That(descriptor.IsGraphical, Is.True, key);
            Assert.That(descriptor.MpvName, Is.EqualTo("mpv-option"), key);
        });
    }

}
