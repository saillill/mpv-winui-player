using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI22 regressions for the remaining grouped audio/subtitle/network details:
/// audio-output (10), subtitles-position (14), subtitles-ass (14),
/// subtitles-filter (11), HTTP (9) and libcurl backend/connection (9).
/// tools/check-ui22.py proves the real builders render exactly these live key
/// sets and group shapes. These cases pin the live route tables and prove the
/// intentionally clear short pages were not fragmented or dropped; the
/// seven-row network/streaming page is hosted unchanged as one Shell group.
/// </summary>
[TestFixture]
public sealed class SettingsUi22Tests
{
    private static readonly (string Id, string Category, string[] Keys)[] Pages =
    [
        ("audio-output", "audio",
        [
            "AudioDevice", "AudioExclusive", "AudioChannels", "AudioFormat", "AudioSampleRate",
            "AudioSpdif", "AudioStreamSilence", "Mpv_wasapi_exclusive_buffer",
            "Mpv_audio_client_name", "Mpv_audio_set_media_role",
        ]),
        ("subtitles-position", "subtitles",
        [
            "SubDelay", "SubPos", "SubJustify", "SubAlignX", "SubAlignY", "SubMarginX",
            "SubMarginY", "SubMarginYOffset", "SubUseMargins", "SecondarySubDelay",
            "SecondarySubPos", "SecondarySubScale", "SubFixTiming", "SubFixTimingThreshold",
        ]),
        ("subtitles-ass", "subtitles",
        [
            "SubAssOverride", "SubAssUseVideoData", "SubAssVideoAspectOverride",
            "SubAssVsfilterColorCompat", "SubAssStyleOverrides", "SubAssForceMargins",
            "SubAssScaleWithWindow", "SubEmbeddedFonts", "BlendSubtitles", "SubAssJustify",
            "SubAssPruneDelay", "SecondarySubAssOverride", "Mpv_sub_ass", "Mpv_sub_ass_styles",
        ]),
        ("subtitles-filter", "subtitles",
        [
            "Mpv_sub_filter_jsre", "Mpv_sub_filter_regex", "Mpv_sub_filter_regex_enable",
            "Mpv_sub_filter_regex_plain", "Mpv_sub_filter_regex_warn", "Mpv_sub_speed",
            "Mpv_sub_stretch_durations", "Mpv_sub_fix_timing_keep", "Mpv_sub_fps",
            "Mpv_sub_past_video_end", "Mpv_sub_vsfilter_bidi_compat",
        ]),
        ("http", "network",
        [
            "UserAgent", "Referrer", "HttpHeaderFields", "CookiesFile", "TlsVerify",
            "Mpv_cookies", "Mpv_tls_ca_file", "Mpv_tls_cert_file", "Mpv_tls_key_file",
        ]),
        ("connection", "network",
        [
            "HttpProxy", "NetworkTimeout", "CurlMaxRedirects", "CurlMaxRetries",
            "CurlConnectTimeout", "CurlBufferSize", "CurlMaxRequestSize",
            "Mpv_curl_enabled", "Mpv_curl_http_version",
        ]),
    ];

    [Test]
    public void Ui22SixRemainingDetailPagesKeepEveryOriginalKeyUniqueAndRouted()
    {
        var allKeys = new HashSet<string>(StringComparer.Ordinal);
        var widths = new List<int>();
        foreach (var (id, category, keys) in Pages)
        {
            widths.Add(keys.Length);
            Assert.That(keys, Is.Unique, $"{id}: test key table contains a duplicate");
            foreach (var key in keys)
            {
                Assert.That(allKeys.Add(key), Is.True, $"{id}: duplicate key across UI22 pages: {key}");
                Assert.That(SettingsBrowsePages.GroupOverride(category, key, null), Is.EqualTo(id),
                    $"{id}: GroupOverride for {key}");
                Assert.That(SettingsBrowsePages.SemanticGroupFor(category, key),
                    Is.EqualTo(category == "network" ? null : id), $"{id}: SemanticGroupFor for {key}");
            }
        }

        Assert.That(widths, Is.EqualTo(new[] { 10, 14, 14, 11, 9, 9 }));
        Assert.That(allKeys, Has.Count.EqualTo(67));

        foreach (var (id, category, keys) in Pages.Where(page => page.Category != "network"))
        {
            var page = SettingsBrowsePages.SemanticPageFor(id);
            Assert.That(page, Is.Not.Null, id);
            Assert.That(page!.Id, Is.EqualTo(id), id);
            Assert.That(page.Keys, Is.EqualTo(keys), $"{id}: live semantic key order changed");
            Assert.That(SettingsBrowsePages.SemanticPageOrder(id), Is.GreaterThanOrEqualTo(0), id);
            Assert.That(SettingsBrowsePages.IsDetailGroup(id), Is.False, id);
        }
    }

    [Test]
    public void Ui22GroupedPagesBuildAsOrdinaryCategoryDetailsAndBackToTheirRoot()
    {
        foreach (var (id, category, keys) in Pages)
        {
            var rows = keys.Select(key => new SettingsBrowseRow(key, id, id, false)).ToList();
            var pages = SettingsBrowsePages.Build(rows);
            var page = SettingsRouting.PageFor(pages, id);
            Assert.That(page, Is.Not.Null, id);
            Assert.That(page!.Address, Is.EqualTo(id), id);
            Assert.That(page.IsAdvanced, Is.False, id);
            Assert.That(page.IsDirect, Is.False, id);
            Assert.That(page.Keys, Is.EquivalentTo(keys), id);
            Assert.That(SettingsRouting.ParentOf(pages, page), Is.Null, id);
            Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 0),
                Is.EqualTo(SettingsBreadcrumbTarget.Root), id);
            Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 1),
                Is.EqualTo(SettingsBreadcrumbTarget.None), id);

            var history = new SettingsNavigationHistory();
            history.Visit(new(category, null, false, ""), 0);
            history.Visit(new(category, page.Address, false, ""), 0);
            Assert.That(history.Back()!.Anchor, Is.Null, id);
        }
    }

    [Test]
    public void OriginalAudioAndSubtitleTablesStayCompleteAndShortPagesStayUnfragmented()
    {
        var allAudio = SettingsBrowsePages.AudioPages.SelectMany(page => page.Keys).ToArray();
        var allSubtitles = SettingsBrowsePages.SubtitlesPages.SelectMany(page => page.Keys).ToArray();
        Assert.That(allAudio, Has.Length.EqualTo(63));
        Assert.That(allAudio, Is.Unique);
        Assert.That(allSubtitles, Has.Length.EqualTo(91));
        Assert.That(allSubtitles, Is.Unique);
        Assert.That(allAudio.Intersect(allSubtitles, StringComparer.Ordinal), Is.Empty);

        var preserved = new (string Id, int Count)[]
        {
            (SettingsBrowsePages.AudioExternalPage, 6),
            (SettingsBrowsePages.AudioCoverPage, 6),
            (SettingsBrowsePages.AudioOnlinePage, 7),
            (SettingsBrowsePages.SubtitlesImagePage, 6),
        };
        foreach (var (id, count) in preserved)
        {
            var page = SettingsBrowsePages.SemanticPageFor(id);
            Assert.That(page, Is.Not.Null, id);
            Assert.That(page!.Keys, Has.Length.EqualTo(count), id);
            Assert.That(page.Keys, Is.Unique, id);
        }

        var online = SettingsBrowsePages.SemanticPageFor(SettingsBrowsePages.AudioOnlinePage)!;
        Assert.That(online.Keys, Does.Contain("MusicFingerprintTool"));
        foreach (var action in new[]
                 {
                     "ActionMusicOnlineLastFmKey", "ActionMusicOnlineCache",
                     "ActionMusicRecognitionAppKey", "ActionMusicRecognitionUserKey",
                 })
        {
            Assert.That(online.Keys, Does.Contain(action), $"audio-online dynamic Action missing: {action}");
        }

        var streamKeys = new[]
        {
            "Mpv_hls_bitrate", "Mpv_rtsp_transport", "Mpv_stream_dump", "Mpv_stream_record",
            "Mpv_ytdl", "Mpv_ytdl_format", "Mpv_ytdl_raw_options",
        };
        Assert.That(streamKeys, Has.Length.EqualTo(7));
        Assert.That(streamKeys, Is.Unique);
        foreach (var key in streamKeys)
        {
            Assert.That(SettingsBrowsePages.GroupOverride("network", key, "SectionGenStreamNetwork"),
                Is.EqualTo("stream"), key);
            Assert.That(SettingsBrowsePages.SemanticGroupFor("network", key), Is.Null, key);
        }
    }
}
