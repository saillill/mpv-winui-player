using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

[TestFixture]
public sealed class EqualizerStateTests
{
    [Test]
    public void ParsesBandsAndPreampFromTheLiveGraph()
    {
        var state = EqualizerState.Parse(
            "volume=-3.5dB,superequalizer@eq:1:2:3:4:5:6:7:8:9:10");

        Assert.That(state.FoundFilter, Is.True);
        Assert.That(state.Preamp, Is.EqualTo(-3.5).Within(0.001));
        Assert.That(state.Gains, Is.EqualTo(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }));
    }

    [Test]
    public void MissingFilterIsFlatNotUnknown()
    {
        var state = EqualizerState.Parse("volume=2dB");

        Assert.That(state.FoundFilter, Is.False);
        Assert.That(state.Gains, Is.EqualTo(EqualizerState.FlatGains));
        Assert.That(state.Preamp, Is.Zero);
    }

    [Test]
    public void ComposeRoundTripsTheState()
    {
        var original = EqualizerState.Parse(
            "volume=4.5dB,superequalizer@eq:0:1:2:3:4:5:6:7:8:9");

        var reparsed = EqualizerState.Parse(original.Compose());

        Assert.That(reparsed.Preamp, Is.EqualTo(original.Preamp).Within(0.001));
        Assert.That(reparsed.Gains, Is.EqualTo(original.Gains));
    }

    [Test]
    public void ManagedEqualizerCanChangeAndResetWithoutLosingOtherFilters()
    {
        const string other = "lavfi=graph=%21%volume=2dB,acompressor";
        var state = new EqualizerState(-3, [4, 3, 2, 0, 0, -1, -1, 1, 3, 5]);
        var chain = EqualizerState.UpdateChain(other, state);
        var read = EqualizerState.Parse(chain);

        Assert.That(read.Gains, Is.EqualTo(state.Gains));
        Assert.That(read.Preamp, Is.EqualTo(-3));
        Assert.That(EqualizerState.UpdateChain(chain, null), Is.EqualTo(other));
    }
}
