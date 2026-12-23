using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

[TestFixture]
public sealed class Dlss5HdrStatsTests
{
    [Test]
    public void ZeroBufferIsDetectedAsBlack()
    {
        var pixels = new byte[64 * 36 * 4];
        var stats = Dlss5BridgeSupport.SampleR10(pixels, 64, 36);
        Assert.Multiple(() =>
        {
            Assert.That(stats.Max, Is.EqualTo(0));
            Assert.That(stats.NonBlack, Is.EqualTo(0));
            Assert.That(stats.Samples, Is.GreaterThan(0));
        });
    }

    [Test]
    public void LegitimateDarkFrameIsNotMadeAnError()
    {
        var pixels = new byte[64 * 36 * 4];
        // Low but non-zero PQ code at one sampled pixel: a dark scene, not a
        // zero/undefined buffer.
        pixels[0] = 2;
        var stats = Dlss5BridgeSupport.SampleR10(pixels, 64, 36);
        Assert.That(stats.Max, Is.EqualTo(2));
        Assert.That(stats.NonBlack, Is.EqualTo(0));
    }

    [Test]
    public void NonBlackFrameReportsDistribution()
    {
        var pixels = new byte[64 * 36 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            // 10-bit 512 in the low R/G/B fields of the packed R10 word.
            pixels[i] = 0;
            pixels[i + 1] = 2;
            pixels[i + 2] = 0;
            pixels[i + 3] = 2;
        }
        var stats = Dlss5BridgeSupport.SampleR10(pixels, 64, 36);
        Assert.Multiple(() =>
        {
            Assert.That(stats.Max, Is.EqualTo(512));
            Assert.That(stats.NonBlack, Is.GreaterThan(0));
            Assert.That(stats.Mean, Is.GreaterThan(150));
        });
    }
}
