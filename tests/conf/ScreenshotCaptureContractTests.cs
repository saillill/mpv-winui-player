using mpv_winui.Domains.Playback;
using mpv_winui.Domains.SettingsModel;

namespace mpv_conf_test;

[TestFixture]
public class ScreenshotCaptureContractTests
{
    [TestCase("subtitles", true)]
    [TestCase("video", true)]
    [TestCase("window", true)]
    [TestCase("video-window", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void SupportedScreenshotModesAreExact(string? mode, bool expected)
    {
        Assert.That(ScreenshotModes.IsSupported(mode), Is.EqualTo(expected));
    }

    [Test]
    public void NativeFailureKeepsReturnCodeAndReason()
    {
        var message = ScreenshotCaptureContract.ValidateNativeResult(
            -12, "", "error running command");
        Assert.That(message, Does.Contain("-12"));
        Assert.That(message, Does.Contain("error running command"));
    }

    [Test]
    public void NativeSuccessWithoutFilenameIsRejected()
    {
        var message = ScreenshotCaptureContract.ValidateNativeResult(
            0, "", "mpv returned no screenshot filename");
        Assert.That(message, Is.EqualTo("mpv returned no screenshot filename"));
        Assert.That(ScreenshotCaptureContract.ValidateNativeResult(0, "C:/tmp/shot.png", ""), Is.Null);
    }

    [Test]
    public void ScreenshotDefaultsMatchTheShippedConfiguration()
    {
        Assert.That(ScreenshotDefaults.Template, Is.EqualTo("MPV-%P-N%n"));
        Assert.That(ScreenshotDefaults.Directory, Does.EndWith(Path.Combine("Pictures", "Screenshots")));
    }
}
