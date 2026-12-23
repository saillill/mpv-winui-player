using mpv_winui.Domains.Playback;

namespace mpv_conf_test;

[TestFixture]
public sealed class Dlss5ScaleTests
{
    private static byte[] Frame(int w, int h, uint rgb)
    {
        var data = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            var v = rgb & 0x3FFFFFFFu;
            data[i * 4] = (byte)v;
            data[i * 4 + 1] = (byte)(v >> 8);
            data[i * 4 + 2] = (byte)(v >> 16);
            data[i * 4 + 3] = 0; // intentionally not opaque
        }
        return data;
    }

    [Test]
    public void UpscaleIsOpaqueAndKeepsNonBlackR10()
    {
        var source = Frame(4, 4, 0x3FC00000); // bright B
        var scaled = Dlss5BridgeSupport.ScaleR10ForDisplay(source, 4, 4, 16, 9, null);
        Assert.That(scaled.Length, Is.EqualTo(16 * 9 * 4));
        Assert.That(scaled[3] & 0xC0, Is.EqualTo(0xC0), "R10 alpha bits must be opaque");
        Assert.That(Dlss5BridgeSupport.SampleR10(scaled, 16, 9).NonBlack, Is.GreaterThan(0));
    }

    [Test]
    public void DownscaleIsOpaqueAndKeepsNonBlackR10()
    {
        var source = Frame(16, 9, 0x3FC00000); // bright B
        var scaled = Dlss5BridgeSupport.ScaleR10ForDisplay(source, 16, 9, 4096, 2, null);
        Assert.That(scaled.Length, Is.EqualTo(4096 * 2 * 4));
        Assert.That(scaled[3] & 0xC0, Is.EqualTo(0xC0));
        Assert.That(Dlss5BridgeSupport.SampleR10(scaled, 4096, 2).Max, Is.GreaterThan(0));
    }

    [Test]
    public void SameSizeReusesBufferForcesOpaqueAndKeepsMaximum()
    {
        var source = Frame(3, 2, 0x00000100);
        var buffer = new byte[3 * 2 * 4];
        var result = Dlss5BridgeSupport.ScaleR10ForDisplay(source, 3, 2, 3, 2, buffer);
        Assert.That(result, Is.SameAs(buffer));
        Assert.That(result[3] & 0xC0, Is.EqualTo(0xC0));
        Assert.That(Dlss5BridgeSupport.SampleR10(result, 3, 2).Max, Is.EqualTo(256));
    }
}
