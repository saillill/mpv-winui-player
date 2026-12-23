using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

/// <summary>
/// The frame path's pure decisions: what size the enhancement asks mpv for, and
/// what the player's video output is doing to the picture.
///
/// <para>**Why these are pinned.** Round 15 shipped a picture that striped and
/// washed out because the session took whatever the video output produced
/// (3840x2160, PQ) and treated it as the 1920x1080 SDR frame it expected. These
/// two functions are where that is decided now, so each case that appeared in
/// the real player is a test rather than a comment: a 4K output, a 4:3 source, a
/// source smaller than the cap, a portrait one, and the PQ/HLG report that makes
/// an 8-bit screenshot unusable.</para>
/// </summary>
[TestFixture]
public sealed class Dlss5FramePipelineTests
{
    [TestCase(1920, 1080, 1920, 1080, Description = "the test media: nothing to do")]
    [TestCase(3840, 2160, 1920, 1080, Description = "VSR's 2x output comes back to the source size")]
    [TestCase(1440, 1080, 1440, 1080, Description = "4:3 keeps its width instead of being cropped to 16:9")]
    [TestCase(1280, 720, 1280, 720, Description = "a source below the cap is not upscaled")]
    [TestCase(720, 480, 720, 480, Description = "small sources pass through")]
    [TestCase(4096, 2160, 1920, 1012, Description = "a wider-than-16:9 4K frame fits the cap by width")]
    [TestCase(1080, 1920, 608, 1080, Description = "portrait fits by height")]
    [TestCase(3840, 1600, 1920, 800, Description = "2.4:1 keeps its aspect")]
    public void FitKeepsAspectAndNeverUpscales(int sourceWidth, int sourceHeight, int expectedWidth, int expectedHeight)
    {
        var (width, height) = Dlss5FramePipeline.Fit(sourceWidth, sourceHeight);
        Assert.Multiple(() =>
        {
            Assert.That(width, Is.EqualTo(expectedWidth));
            Assert.That(height, Is.EqualTo(expectedHeight));
        });
    }

    [TestCase(0, 0)]
    [TestCase(-1920, 1080)]
    [TestCase(1920, 0)]
    public void FitRejectsEmptySizes(int width, int height)
    {
        Assert.That(Dlss5FramePipeline.Fit(width, height), Is.EqualTo((0, 0)));
    }

    [Test]
    public void FitAlwaysProducesEvenDimensions()
    {
        // 1919x1081 is inside the cap, so its own size comes back: this is about
        // the reduced case, where odd sizes appear at fractional scale factors.
        foreach (var (width, height) in new[] { (2561, 1441), (3000, 1687), (1101, 1921), (3841, 2161) })
        {
            var (fitWidth, fitHeight) = Dlss5FramePipeline.Fit(width, height);
            Assert.Multiple(() =>
            {
                Assert.That(fitWidth % 2, Is.Zero, $"{width}x{height} -> {fitWidth}");
                Assert.That(fitHeight % 2, Is.Zero, $"{width}x{height} -> {fitHeight}");
                Assert.That(fitWidth, Is.LessThanOrEqualTo(Dlss5FramePipeline.MaximumProcessingWidth));
                Assert.That(fitHeight, Is.LessThanOrEqualTo(Dlss5FramePipeline.MaximumProcessingHeight));
            });
        }
    }

    [Test]
    public void FitKeepsAspectWithinOnePixel()
    {
        var (width, height) = Dlss5FramePipeline.Fit(3840, 2160);
        Assert.That((double)width / height, Is.EqualTo(16.0 / 9.0).Within(0.01));
    }

    [TestCase("""{"pixelformat":"d3d11","w":3840,"h":2160,"primaries":"bt.2020","gamma":"pq"}""", true)]
    [TestCase("""{"w":1920,"h":1080,"gamma":"hlg"}""", true)]
    [TestCase("""{"w":1920,"h":1080,"gamma":"st2084"}""", true)]
    [TestCase("""{"w":1920,"h":1080,"primaries":"bt.709","gamma":"bt.1886"}""", false)]
    [TestCase("""{"w":1920,"h":1080,"gamma":"srgb"}""", false)]
    [TestCase("""{"w":1920,"h":1080}""", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void OutputIsHdrReadsTheTransferFunction(string? videoOutParams, bool expected)
    {
        Assert.That(Dlss5FramePipeline.OutputIsHdr(videoOutParams), Is.EqualTo(expected));
    }

    [TestCase("""{"gamma":"pq"}""", true)]
    [TestCase("""{"gamma":"st2084"}""", true)]
    [TestCase("""{"gamma":"hlg"}""", false)]
    [TestCase("""{"gamma":"bt.1886"}""", false)]
    [TestCase(null, false)]
    public void OutputIsPqIsTheBridgePathOnly(string? videoOutParams, bool expected)
    {
        Assert.That(Dlss5FramePipeline.OutputIsPq(videoOutParams), Is.EqualTo(expected));
    }

    [TestCase("""{"gamma":"hlg"}""", true)]
    [TestCase("""{"gamma":"pq"}""", false)]
    [TestCase("""{"gamma":"bt.1886"}""", false)]
    [TestCase(null, false)]
    public void OutputIsHlgIsNamedRatherThanMisreadAsPq(string? videoOutParams, bool expected)
    {
        Assert.That(Dlss5FramePipeline.OutputIsHlg(videoOutParams), Is.EqualTo(expected));
    }

    [TestCase(3840, 1920, true)]
    [TestCase(1920, 1920, false)]
    [TestCase(1280, 1920, false)]
    [TestCase(0, 1920, false)]
    [TestCase(3840, 0, false)]
    public void OutputIsUpscaledComparesToTheVideoWidth(int outputWidth, int videoWidth, bool expected)
    {
        Assert.That(Dlss5FramePipeline.OutputIsUpscaled(outputWidth, videoWidth), Is.EqualTo(expected));
    }

    [TestCase("""{"pixelformat":"d3d11","w":1920,"h":1080,"dw":3840,"dh":2160,"crop-w":1920}""", 1920, 1080)]
    [TestCase("""{"w":3840,"h":1600}""", 3840, 1600)]
    [TestCase("""{"dw":3840,"dh":2160}""", 0, 0, Description = "display size is not the video size")]
    [TestCase("", 0, 0)]
    [TestCase(null, 0, 0)]
    public void ParseVideoSizeReadsTheVideoDimensions(string? videoParams, int expectedWidth, int expectedHeight)
    {
        Assert.That(Dlss5FramePipeline.ParseVideoSize(videoParams), Is.EqualTo((expectedWidth, expectedHeight)));
    }
}
