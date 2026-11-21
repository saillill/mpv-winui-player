using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

[TestFixture]
public sealed class AudioMiniPlacementTests
{
    [Test]
    public void NewWindowIsPinnedWithMeterOff()
    {
        Assert.That(AudioMiniSettings.Parse(null), Is.EqualTo(new AudioMiniSettings(null, true, false)));
    }

    [Test]
    public void PreferencesPreserveBoundsOnAMonitorLeftOfPrimary()
    {
        var saved = new AudioMiniSettings(new AudioMiniBounds(-1150, 96, 506, 314), false, true);
        var reopened = AudioMiniSettings.Parse(saved.Serialize());

        Assert.That(reopened, Is.EqualTo(saved));
        var work = new AudioMiniBounds(-1920, 0, 1920, 1080);
        Assert.That(reopened.Bounds!.Value.FitInside(work, 372, 246), Is.EqualTo(saved.Bounds));
    }

    [Test]
    public void RestoreBringsAnOffscreenWindowIntoTheAvailableWorkArea()
    {
        var saved = new AudioMiniBounds(2100, -600, 1200, 150);
        var work = new AudioMiniBounds(0, 0, 1024, 740);

        Assert.That(saved.FitInside(work, 372, 246), Is.EqualTo(new AudioMiniBounds(0, 0, 1024, 246)));
    }

    [Test]
    public void InvalidBoundsStillPreservePinAndMeterChoices()
    {
        Assert.That(AudioMiniSettings.Parse("0,0,0,246,False,True"),
            Is.EqualTo(new AudioMiniSettings(null, false, true)));
    }
}
