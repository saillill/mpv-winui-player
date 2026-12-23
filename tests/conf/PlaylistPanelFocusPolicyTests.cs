using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// P0g focus-return contract for the playlist panel. These cases exercise the
/// pure resolver without constructing WinUI controls; the final two cases feed
/// it the real video-bar width plans that move music-queue between the bar and
/// the More menu.
/// </summary>
[TestFixture]
public sealed class PlaylistPanelFocusPolicyTests
{
    [TestCase(440, 2100, 560, 0, 3100, true)]
    [TestCase(440, 2100, 560, 0, 3099, false)]
    [TestCase(-1920, 1600, 320, -1920, 1920, true)]
    [TestCase(-1919, 1600, 320, -1920, 1920, false)]
    [TestCase(1920, 1310, 480, 1920, 1920, true)]
    [TestCase(0, 1280, 0, 0, 1920, false)]
    [TestCase(int.MaxValue, 1000, 560, 0, 1920, false)]
    public void QueueUsesOnlyAvailableSpaceOnTheRight(
        int x, int width, int extra, int workX, int workWidth, bool expected)
    {
        Assert.That(QueueWindowLayout.CanExtend(x, width, extra, workX, workWidth), Is.EqualTo(expected));
    }

    [TestCase(100, 1600, 0, 560, 560)]
    [TestCase(100, 2160, 560, 560, 560)]
    [TestCase(100, 2160, 560, 320, 320)]
    [TestCase(100, 2160, 560, 0, 0)]
    [TestCase(401, 2160, 560, 560, 0)]
    [TestCase(401, 1600, 0, 560, 0)]
    [TestCase(400, 1600, 0, 560, 560)]
    [TestCase(-80, 1600, 0, 560, 0)]
    [TestCase(100, 2560, 0, 560, 0)]
    public void QueueRecomputesFromVideoWidth(int x, int width, int borrowed, int requested, int expected)
    {
        Assert.That(QueueWindowLayout.ResolveExtra(x, width, borrowed, requested, 0, 2560), Is.EqualTo(expected));
    }

    private const string QueueId = "music-queue";

    private static readonly string[] ModernLeft =
        ["volume", "volume-slider", "tracks", "random", "panel"];

    private static readonly string[] ModernCenter =
        ["previous", "skip-back", "play", "skip-forward", "next"];

    private static readonly string[] ModernRight =
        ["aspect", "pip", "fullwindow", "fullscreen", "rate", "equalizer", "delay", "ab-loop", QueueId];

    private static ControlBarVideoPlan Plan(double width) =>
        ControlBarAdaptiveLayout.ResolveVideo(
            width,
            centered: true,
            ModernLeft,
            ModernCenter,
            ModernRight,
            showVideoTools: true,
            exposeAllVideoTools: false);

    private static PlaylistPanelFocusEntry Resolve(
        bool restoreFocus,
        PlaylistPanelFocusEntry original,
        bool originalUsable,
        bool counterpartUsable) =>
        PlaylistPanelFocusPolicy.Resolve(restoreFocus, original, originalUsable, counterpartUsable);

    [Test]
    public void RestoreFocusFalseNeverMovesFocus()
    {
        foreach (var original in new[]
                 {
                     PlaylistPanelFocusEntry.MoreButton,
                     PlaylistPanelFocusEntry.MusicQueueButton,
                 })
        {
            foreach (var originalUsable in new[] { false, true })
            {
                foreach (var counterpartUsable in new[] { false, true })
                {
                    Assert.That(
                        Resolve(false, original, originalUsable, counterpartUsable),
                        Is.EqualTo(PlaylistPanelFocusEntry.None),
                        $"{original}, original={originalUsable}, counterpart={counterpartUsable}");
                }
            }
        }
    }

    [Test]
    public void MoreOriginPrefersStillUsableMoreOverVisibleQueue()
    {
        Assert.That(
            Resolve(true, PlaylistPanelFocusEntry.MoreButton, true, true),
            Is.EqualTo(PlaylistPanelFocusEntry.MoreButton));
    }

    [Test]
    public void DirectOriginPrefersStillUsableQueueOverVisibleMore()
    {
        Assert.That(
            Resolve(true, PlaylistPanelFocusEntry.MusicQueueButton, true, true),
            Is.EqualTo(PlaylistPanelFocusEntry.MusicQueueButton));
    }

    [Test]
    public void MoreOriginFallsBackToVisibleQueueWhenMoreIsNoLongerUsable()
    {
        Assert.That(
            Resolve(true, PlaylistPanelFocusEntry.MoreButton, false, true),
            Is.EqualTo(PlaylistPanelFocusEntry.MusicQueueButton));
    }

    [Test]
    public void DirectOriginFallsBackToVisibleMoreWhenQueueIsNoLongerUsable()
    {
        Assert.That(
            Resolve(true, PlaylistPanelFocusEntry.MusicQueueButton, false, true),
            Is.EqualTo(PlaylistPanelFocusEntry.MoreButton));
    }

    [Test]
    public void NeitherEntryUsableLeavesFocusUntouched()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                Resolve(true, PlaylistPanelFocusEntry.MoreButton, false, false),
                Is.EqualTo(PlaylistPanelFocusEntry.None));
            Assert.That(
                Resolve(true, PlaylistPanelFocusEntry.MusicQueueButton, false, false),
                Is.EqualTo(PlaylistPanelFocusEntry.None));
        });
    }

    [Test]
    public void UnknownOriginNeverPicksAnEntryEvenWhenBothAreUsable()
    {
        Assert.That(
            Resolve(true, PlaylistPanelFocusEntry.None, true, true),
            Is.EqualTo(PlaylistPanelFocusEntry.None));
    }

    [Test]
    public void CounterpartSwapsOnlyTheTwoQueueEntries()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                PlaylistPanelFocusPolicy.Counterpart(PlaylistPanelFocusEntry.MoreButton),
                Is.EqualTo(PlaylistPanelFocusEntry.MusicQueueButton));
            Assert.That(
                PlaylistPanelFocusPolicy.Counterpart(PlaylistPanelFocusEntry.MusicQueueButton),
                Is.EqualTo(PlaylistPanelFocusEntry.MoreButton));
            Assert.That(
                PlaylistPanelFocusPolicy.Counterpart(PlaylistPanelFocusEntry.None),
                Is.EqualTo(PlaylistPanelFocusEntry.None));
        });
    }

    [Test]
    public void DirectButtonOpenedAtWideWidthFallsBackToMoreWhenShrunkIntoOverflow()
    {
        var opened = Plan(900);
        var closed = Plan(500);

        Assert.That(opened.VisibleIds, Does.Contain(QueueId), "900 DIP keeps the direct queue button");
        Assert.That(closed.VisibleIds, Does.Not.Contain(QueueId), "500 DIP moves the queue entry into More");
        Assert.That(closed.ShowMore, Is.True, "the More button is visible after shrinking");

        var target = Resolve(
            true,
            PlaylistPanelFocusEntry.MusicQueueButton,
            originalUsable: closed.VisibleIds.Contains(QueueId),
            counterpartUsable: closed.ShowMore);
        Assert.That(target, Is.EqualTo(PlaylistPanelFocusEntry.MoreButton));
    }

    [Test]
    public void MoreOpenedAtNarrowWidthKeepsMoreWhenWidenedAndQueueReappears()
    {
        var opened = Plan(500);
        var closed = Plan(900);

        Assert.That(opened.VisibleIds, Does.Not.Contain(QueueId));
        Assert.That(opened.OverflowIds, Does.Contain(QueueId));
        Assert.That(opened.ShowMore, Is.True, "the More button opened the panel");
        Assert.That(closed.VisibleIds, Does.Contain(QueueId), "the original entry is now visible");
        Assert.That(closed.ShowMore, Is.True, "the More entry is still valid");

        var target = Resolve(
            true,
            PlaylistPanelFocusEntry.MoreButton,
            originalUsable: closed.ShowMore,
            counterpartUsable: closed.VisibleIds.Contains(QueueId));
        Assert.That(target, Is.EqualTo(PlaylistPanelFocusEntry.MoreButton),
            "a still-valid original entry wins even after its counterpart becomes visible");
    }
}
