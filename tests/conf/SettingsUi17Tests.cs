using mpv_winui.Domains.Settings.Layout;

namespace mpv_winui_test;

/// <summary>
/// UI17 regressions for the four already-semantic audio/subtitle pages and the
/// two network detail pages. Key sets come from the live semantic tables or the
/// real GroupOverride calls, so this file does not duplicate a 128-key manifest.
/// </summary>
[TestFixture]
public sealed class SettingsUi17Tests
{
    [Test]
    public void GroupedAudioAndSubtitlePagesKeepTheirCompleteLiveKeySetsAndRouting()
    {
        var targets = new[]
        {
            (SettingsBrowsePages.AudioPages.Single(p => p.Id == SettingsBrowsePages.AudioVolumePage), "audio"),
            (SettingsBrowsePages.AudioPages.Single(p => p.Id == SettingsBrowsePages.AudioQualityPage), "audio"),
            (SettingsBrowsePages.SubtitlesPages.Single(p => p.Id == SettingsBrowsePages.SubtitlesBehaviorPage), "subtitles"),
            (SettingsBrowsePages.SubtitlesPages.Single(p => p.Id == SettingsBrowsePages.SubtitlesStylePage), "subtitles"),
        };

        Assert.That(targets.Select(target => target.Item1.Keys.Length), Is.EqualTo(new[] { 16, 18, 21, 25 }));
        foreach (var (page, category) in targets)
        {
            Assert.That(page.Keys, Is.Unique, page.Id);
            Assert.That(page.Keys.Length, Is.GreaterThanOrEqualTo(2), page.Id);
            Assert.That(SettingsBrowsePages.SemanticPageFor(page.Id), Is.SameAs(page), page.Id);
            Assert.That(SettingsBrowsePages.IsSemanticPage(page.Id), Is.True, page.Id);
            Assert.That(SettingsBrowsePages.IsDetailGroup(page.Id), Is.False, page.Id);
            foreach (var key in page.Keys)
            {
                Assert.That(SettingsBrowsePages.SemanticGroupFor(category, key), Is.EqualTo(page.Id),
                    $"{page.Id}: {key}");
                Assert.That(SettingsBrowsePages.GroupOverride(category, key, null), Is.EqualTo(page.Id),
                    $"{page.Id}: {key}");
            }
        }
    }

    [Test]
    public void NetworkCacheAndDemuxerDetailsKeepStableAddressesAndReturnToTheCategory()
    {
        // Both hand-written and generated rows route to these design addresses;
        // the complete 21/27 coverage is checked against the live inventory by
        // tools/check-ui17.py. Here the compiled routing types prove identity,
        // breadcrumb and Back behavior for the two pages that gained designs.
        Assert.Multiple(() =>
        {
            Assert.That(SettingsBrowsePages.GroupOverride("network", "CacheEnabled", null), Is.EqualTo("cache"));
            Assert.That(SettingsBrowsePages.GroupOverride(
                "network", "Mpv_demuxer_cache_wait", "SectionGenStreamCache"), Is.EqualTo("cache"));
            Assert.That(SettingsBrowsePages.GroupOverride(
                "network", "Mpv_demuxer", "SectionGenStreamDemuxer"), Is.EqualTo("demuxer"));
            Assert.That(SettingsBrowsePages.GroupOverride(
                "network", "Mpv_demuxer_rawvideo_w", "SectionGenStreamDemuxer"), Is.EqualTo("demuxer"));
        });

        var rows = new List<SettingsBrowseRow>
        {
            new("CacheEnabled", "cache", "Cache & read-ahead", false),
            new("Mpv_demuxer_cache_wait", "cache", "Cache & read-ahead", false),
            new("Mpv_demuxer", "demuxer", "Demuxer details", false),
            new("Mpv_demuxer_rawvideo_w", "demuxer", "Demuxer details", false),
        };
        var pages = SettingsBrowsePages.Build(rows);
        foreach (var id in new[] { "cache", "demuxer" })
        {
            var page = SettingsRouting.PageFor(pages, id);
            Assert.That(page, Is.Not.Null, id);
            Assert.That(page!.Address, Is.EqualTo(id), id);
            Assert.That(page.IsAdvanced, Is.False, id);
            Assert.That(page.IsDirect, Is.False, id);
            Assert.That(SettingsRouting.ParentOf(pages, page), Is.Null, id);
            Assert.That(SettingsRouting.BreadcrumbTarget(page, false, 0),
                Is.EqualTo(SettingsBreadcrumbTarget.Root), id);
            Assert.That(SettingsRouting.Trail("network", page.Caption, null, false, "advanced"),
                Is.EqualTo(new[] { "network", page.Caption }), id);

            var history = new SettingsNavigationHistory();
            history.Visit(new("network", null, false, ""), 0);
            history.Visit(new("network", page.Address, false, ""), 0);
            Assert.That(history.Back()!.Anchor, Is.Null, id);
        }
    }
}
