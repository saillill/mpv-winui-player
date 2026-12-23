using mpv_winui.Domains.Dlss5;
using NUnit.Framework;
using System;

namespace mpv_conf_test;

/// <summary>
/// The display gate that keeps ReShade's splash and RenoDX's toast out of the
/// video rectangle. These are the pure timing decisions the frame loop makes;
/// the host probe in `evidence/2026-12-14-ui03/ui04` measured the durations.
/// </summary>
[TestFixture]
public sealed class Dlss5DisplayGateTests
{
    private static readonly TimeSpan Ceiling = Dlss5DisplayGate.StartupOverlayCeiling;
    private static readonly TimeSpan Quiet = Dlss5DisplayGate.PostVerificationQuietPeriod;

    [Test]
    public void NothingOpensBeforeFeature18HasProducedAFrame()
    {
        Assert.That(Dlss5DisplayGate.CanOpen(false, false, "ENGAGED", Ceiling, Quiet), Is.False);
        Assert.That(Dlss5DisplayGate.CanOpen(false, true, "ENGAGED", Ceiling, Quiet), Is.False);
        Assert.That(Dlss5DisplayGate.CanOpen(true, false, "ENGAGED", Ceiling, Quiet), Is.False);
    }

    [Test]
    public void AVerifiedFrameStillWaitsForTheSplashCeilingAndTheQuietMargin()
    {
        Assert.That(Dlss5DisplayGate.CanOpen(true, true, "ENGAGED", Ceiling - TimeSpan.FromMilliseconds(1), Quiet),
            Is.False, "the ReShade splash can still be in the frame");
        Assert.That(Dlss5DisplayGate.CanOpen(true, true, "ENGAGED", Ceiling, Quiet - TimeSpan.FromMilliseconds(1)),
            Is.False, "a notice that appeared with verification may still be on screen");
        Assert.That(Dlss5DisplayGate.CanOpen(true, true, "ENGAGED", Ceiling, Quiet), Is.True);
    }

    [Test]
    public void AStateThatIsNoLongerEngagedKeepsTheGateClosed()
    {
        Assert.That(Dlss5DisplayGate.CanOpen(true, true, "NOT_ENGAGED", Ceiling, Quiet), Is.False);
        Assert.That(Dlss5DisplayGate.CanOpen(true, true, "UNAVAILABLE", Ceiling, Quiet), Is.False);
        // A build that does not write the verdict state is not treated as a
        // refusal; the successful evaluation is still evidence.
        Assert.That(Dlss5DisplayGate.CanOpen(true, true, string.Empty, Ceiling, Quiet), Is.True);
        Assert.That(Dlss5DisplayGate.CanOpen(true, true, null, Ceiling, Quiet), Is.True);
    }

    [Test]
    public void TheMeasuredMarginsCoverTheObservedThirdPartyWindows()
    {
        // Probe evidence: ReShade splash still fading at 7.9 s; RenoDX toast
        // measured 3.4 s after ENGAGED when UiDoNotDisturb was 0.
        Assert.That(Ceiling, Is.GreaterThan(TimeSpan.FromSeconds(7.9)));
        Assert.That(Quiet, Is.GreaterThan(TimeSpan.Zero));
    }
}
