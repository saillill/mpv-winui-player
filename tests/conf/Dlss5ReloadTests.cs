using mpv_winui.Domains.Dlss5;
using NUnit.Framework;
using System;

namespace mpv_conf_test;

/// <summary>
/// UI09d: the host recreates its swap chain and ReShade runtime when the frame
/// size changes. ReShade 6.8.0 redraws its startup banner during that
/// recreation, so the reload must wait for a newer runtime epoch and its own
/// quiet ceiling instead of reusing the previous verification.
/// </summary>
[TestFixture]
public sealed class Dlss5ReloadTests
{
    private const string OldReshade =
        "08:31:31:083 [11752] | INFO | ... feature 18 created via the signed snippet after DLSS/DLAA for NR input 1184x496 -> output 1184x496\r\n" +
        "08:31:33:809 [11752] | INFO | ... inline feature 18 evaluation succeeded (count=60, NR input 1184x496 (guides 1184x496), output 1184x496, 1 stack pass(es) [native])\r\n" +
        "08:31:54:000 [11752] | INFO | ... NR-VERDICT v3 state=ENGAGED stage=- evals=500 presents=566\r\n";
    private const string NewReshade =
        "08:32:01:067 [29752] | INFO | Destroyed runtime environment on runtime old ('C:\\Apps\\mpvw\\dlss5-host\\ReShade.ini').\r\n" +
        "08:32:01:140 [29752] | INFO | Recreated runtime environment on runtime old ('C:\\Apps\\mpvw\\dlss5-host\\ReShade.ini').\r\n" +
        "08:32:05:511 [35376] | INFO | ... feature 18 created via the signed snippet after DLSS/DLAA for NR input 1600x644 -> output 1600x644\r\n" +
        "08:32:05:700 [35376] | INFO | ... inline feature 18 evaluation succeeded (count=1, NR input 1600x644 (guides 1600x644), output 1600x644, 1 stack pass(es) [native])\r\n" +
        "08:32:05:900 [35376] | INFO | ... NR-VERDICT v3 state=ENGAGED stage=- evals=1 presents=4\r\n";
    private const string Feeder =
        "08:31:30.708 [feed] feature ready: 1184x496 DLAA, flags=75 (HDR)\r\n" +
        "08:32:01.067 [feed] effect runtime old destroyed -- it was the bound one (0 runtimes left)\r\n" +
        "08:32:05.186 [feed] feature ready: 1600x644 DLAA, flags=75 (HDR)\r\n";

    [Test]
    public void LatestRuntimeEvidenceIgnoresTheEarlierRuntime()
    {
        var evidence = Dlss5HostEvidenceReader.ParseLatest(OldReshade + NewReshade, Feeder);
        Assert.Multiple(() =>
        {
            Assert.That(evidence.DlaaReady, Is.True);
            Assert.That(evidence.Width, Is.EqualTo(1600));
            Assert.That(evidence.Height, Is.EqualTo(644));
            Assert.That(evidence.Feature18Created, Is.True);
            Assert.That(evidence.Feature18Evals, Is.EqualTo(1), "old count=60 must not carry over");
            Assert.That(evidence.NrState, Is.EqualTo("ENGAGED"));
        });
    }

    [Test]
    public void DuringTheRecreateGapThereIsNoCurrentRuntimeEvidence()
    {
        var duringGap = OldReshade +
            "08:32:01:140 [29752] | INFO | Destroyed runtime environment on runtime old.\r\n" +
            "08:32:01:140 [29752] | INFO | Recreated runtime environment on runtime old.\r\n";
        var gapFeeder = "08:31:30.708 [feed] feature ready: 1184x496 DLAA\r\n" +
                        "08:32:01.139 [feed] effect runtime old destroyed -- it was the bound one\r\n";
        var evidence = Dlss5HostEvidenceReader.ParseLatest(duringGap, gapFeeder);
        Assert.That(evidence.Feature18Ran, Is.False);
        Assert.That(evidence.DlaaReady, Is.False);
        Assert.That(Dlss5HostEvidenceReader.RuntimeEpochOf(duringGap, gapFeeder),
                    Is.GreaterThan(Dlss5HostEvidenceReader.RuntimeEpochOf(OldReshade, Feeder)));
    }

    [Test]
    public void AReloadedRuntimeCanBeActiveWithoutRepeatingTheInlineSuccessLine()
    {
        var activeOnly = OldReshade +
            "09:09:33:686 [6008] | INFO | Destroyed runtime environment on runtime old.\r\n" +
            "09:09:33:758 [6008] | INFO | Recreated runtime environment on runtime old.\r\n" +
            "09:09:33:759 [12572] | INFO | ... NR-CARD v1 card=waiting_for_dlss tone=idle trigger=change\r\n" +
            "09:09:37:182 [12572] | INFO | ... feature 18 created via the signed snippet after DLSS/DLAA for NR input 1600x644 -> output 1600x644\r\n" +
            "09:09:37:261 [12572] | INFO | ... NR-CARD v1 card=active tone=good trigger=change\r\n" +
            "09:09:37:261 [12572] | INFO | ... NR pass 1 model: style=0 local_tone=1 structure=1\r\n";
        var activeFeeder = Feeder +
            "09:09:33.758 [feed] effect runtime old destroyed -- it was the bound one\r\n" +
            "09:09:36.803 [feed] feature ready: 1600x644 DLAA, flags=75 (HDR)\r\n";
        var evidence = Dlss5HostEvidenceReader.ParseLatest(activeOnly, activeFeeder);
        Assert.Multiple(() =>
        {
            Assert.That(evidence.Feature18Ran, Is.False, "the periodic inline-success line is absent after this reload");
            Assert.That(evidence.RuntimeActive, Is.True, "feed ready + created + NR-CARD active is live reload evidence");
            Assert.That(evidence.CanDisplay, Is.True,
                "the same active-only evidence must pass verified and TryOpenDisplayGate");
            Assert.That(evidence.NrActive, Is.True);
            Assert.That(evidence.Width, Is.EqualTo(1600));
            Assert.That(evidence.Height, Is.EqualTo(644));
        });
    }

    [Test]
    public void ReloadGateUsesItsOwnCeilingAndFreshEvidence()
    {
        var ceiling = Dlss5DisplayGate.ReloadOverlayCeiling;
        var quiet = Dlss5DisplayGate.PostVerificationQuietPeriod;
        Assert.Multiple(() =>
        {
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(true, true, "ENGAGED",
                        ceiling - TimeSpan.FromMilliseconds(1), quiet), Is.False);
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(true, true, "ENGAGED",
                        ceiling, quiet - TimeSpan.FromMilliseconds(1)), Is.False);
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(true, true, "ENGAGED", ceiling, quiet), Is.True);
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(false, true, "ENGAGED", ceiling, quiet), Is.False);
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(true, false, "ENGAGED", ceiling, quiet), Is.False);
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(true, true, "NOT_ENGAGED", ceiling, quiet), Is.False);
        });
    }
}
