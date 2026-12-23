using System.Text.Json;
using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

[TestFixture]
public sealed class ControlBarProfileTests
{
    private static BarProfile Legacy => new("modernx",
        new("panel,random,pip", "tracks;aspect", "panel:2,pip:0"),
        new("tracks,volume,random", "fullwindow", "volume:2,random:0"), new());

    [Test]
    public void LegacyReadAndCancelledDraftLeaveBothStylesIntact()
    {
        var old = BarProfiles.Read(Legacy, "");
        var draft = old.Video.WithActive(new("volume", "panel", "volume:0"));
        Assert.That(draft.Active, Is.Not.EqualTo(old.Video.Active));
        Assert.That(draft.Classic, Is.EqualTo(Legacy.Classic));
        foreach (var mode in Enum.GetValues<BarMode>()) Assert.That(old.For(mode), Is.EqualTo(Legacy));
        Assert.That(old.Fullscreen, Is.Null);
    }

    [Test]
    public void FirstVideoEditPreservesOriginalMusicAndFeedsFullscreen()
    {
        var old = BarProfiles.Read(Legacy, "");
        var video = old.Video with { Layout = "classic", Options = new(Remaining: true, DelayMs: 3500) };
        var edited = old.Replace(BarMode.Video, video, false);
        var saved = BarProfiles.Read(video with { Options = new() }, edited.Serialize());
        Assert.That(saved.For(BarMode.Music), Is.EqualTo(Legacy));
        Assert.That(saved.For(BarMode.Fullscreen), Is.EqualTo(video));
        Assert.That(saved, Is.EqualTo(edited));
    }

    [Test]
    public void FullscreenOverrideAndReturnToInheritanceSurviveRoundTrips()
    {
        var old = BarProfiles.Read(Legacy, "");
        var fullscreen = BarProfile.Default with { Options = new(AutoHide: false, Preview: false, Chapters: false,
            Buffering: false, AbLoop: false, Background: BarBackground.Gradient, Opacity: 54) };
        var music = Legacy.WithActive(new("music-queue,audio-mini", "music-lyrics", "audio-mini:0"));
        var edited = old.Replace(BarMode.Fullscreen, fullscreen, false).Replace(BarMode.Music, music, false);
        var saved = BarProfiles.Read(Legacy, edited.Serialize());
        Assert.That(saved.For(BarMode.Fullscreen), Is.EqualTo(fullscreen));
        Assert.That(saved.Music, Is.EqualTo(music));
        Assert.That(saved.Video, Is.EqualTo(Legacy));
        var reset = saved.Replace(BarMode.Fullscreen, fullscreen, true);
        Assert.That(BarProfiles.Read(Legacy, reset.Serialize()).For(BarMode.Fullscreen), Is.EqualTo(Legacy));
    }

    [Test]
    public void HiddenAndForeignTokensRoundTripWhenEditingVisibleButtons()
    {
        var active = new BarLayout("PIP,unknown,volume", "tracks;custom;PIP", "pip:2,other:0");
        var saved = active.WithRows([new("volume", 2, true), new("pip", 0, false)]);
        Assert.That(saved.Order, Is.EqualTo("volume,pip,unknown"));
        Assert.That(saved.Hidden, Is.EqualTo("volume,tracks,custom"));
        Assert.That(saved.Zones, Is.EqualTo("volume:2,pip:0,other:0"));
    }

    [TestCase("invalid")]
    [TestCase("null")]
    [TestCase("{}")]
    [TestCase("{\"Version\":2}")]
    public void InvalidOrFutureProfileRejectedBeforeEditing(string json) =>
        Assert.Throws<JsonException>(() => BarProfiles.Read(Legacy, json));

    [TestCase(499, 100)]
    [TestCase(10001, 10)]
    [TestCase(1500, -1)]
    [TestCase(1500, 101)]
    public void InvalidValuesDoNotReachRuntimeTimersOrBrushes(int delay, int opacity)
    {
        var bad = Legacy with { Options = new(DelayMs: delay, Opacity: opacity) };
        var json = new BarProfiles(bad, Legacy, null).Serialize();
        Assert.Throws<JsonException>(() => BarProfiles.Read(Legacy, json));
    }
    [TestCase("music-queue")]
    [TestCase("music-lyrics")]
    public void HiddenMusicButtonsDoNotKeepEmptyOverflowAlive(string id)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { id };
        Assert.That(ControlBarAdaptiveLayout.OffersInOverflow(id, hidden), Is.False);
        Assert.That(ControlBarAdaptiveLayout.HasOverflowContent(ControlBarTier.Narrow, hidden, item => item == id), Is.False);
    }
}
