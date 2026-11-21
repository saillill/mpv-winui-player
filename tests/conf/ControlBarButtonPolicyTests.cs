using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

[TestFixture]
public sealed class ControlBarButtonPolicyTests
{
    [TestCase(ControlBarButtonPolicy.TracksId)]
    [TestCase(ControlBarButtonPolicy.AspectId)]
    [TestCase(ControlBarButtonPolicy.VideoPipId)]
    [TestCase(ControlBarButtonPolicy.FullWindowId)]
    [TestCase(ControlBarButtonPolicy.FullScreenId)]
    public void AudioHidesVideoOnlyButtons(string id)
    {
        Assert.That(
            ControlBarButtonPolicy.IsAvailable(id, ControlBarMediaKind.Audio, 2),
            Is.False);
    }

    [Test]
    public void AudioShowsTheMiniEntry()
    {
        Assert.That(
            ControlBarButtonPolicy.IsAvailable(
                ControlBarButtonPolicy.AudioMiniId,
                ControlBarMediaKind.Audio,
                1),
            Is.True);
    }

    [Test]
    public void VideoDoesNotShowTheAudioMiniEntry()
    {
        Assert.That(
            ControlBarButtonPolicy.IsAvailable(
                ControlBarButtonPolicy.AudioMiniId,
                ControlBarMediaKind.Video,
                2),
            Is.False);
    }

    [TestCase(0, false)]
    [TestCase(1, false)]
    [TestCase(2, true)]
    [TestCase(3, true)]
    public void AudioTrackEntryNeedsMoreThanOneTrack(int count, bool expected)
    {
        Assert.That(
            ControlBarButtonPolicy.ShowsAudioTrackEntry(
                ControlBarMediaKind.Audio,
                count),
            Is.EqualTo(expected));
    }

    [Test]
    public void VideoNeverUsesThePanelTrackShortcutRule()
    {
        Assert.That(
            ControlBarButtonPolicy.ShowsAudioTrackEntry(
                ControlBarMediaKind.Video,
                3),
            Is.False);
    }

    [TestCase(ControlBarButtonPolicy.MusicLyricsId)]
    public void LyricsAreAvailableInAudioModeOnly(string id)
    {
        Assert.That(ControlBarButtonPolicy.IsAvailable(id, ControlBarMediaKind.Audio, 1), Is.True);
        Assert.That(ControlBarButtonPolicy.IsAvailable(id, ControlBarMediaKind.Video, 2), Is.False);
    }

    [Test]
    public void PortraitBarKeepsTheQueueAndOffersLyricsInOverflow()
    {
        Assert.That(ControlBarButtonPolicy.IsAvailable(ControlBarButtonPolicy.MusicQueueId, ControlBarMediaKind.Video, 1), Is.True);
        Assert.That(ControlBarAdaptiveLayout.VisibleAtTier(ControlBarButtonPolicy.MusicQueueId, ControlBarTier.Minimal), Is.True);
        Assert.That(ControlBarAdaptiveLayout.VisibleAtTier(ControlBarButtonPolicy.MusicLyricsId, ControlBarTier.Minimal), Is.False);
        Assert.That(ControlBarAdaptiveLayout.OverflowEntries.Any(entry => entry.Id == ControlBarButtonPolicy.MusicLyricsId), Is.True);
    }
}
