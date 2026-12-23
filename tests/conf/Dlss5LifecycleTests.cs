using mpv_winui.Domains.Dlss5;
using NUnit.Framework;
using System;

namespace mpv_conf_test;

/// <summary>
/// UI09f end-to-end gate sequence: first start at 1184x496, maximize to
/// 1600x644, restore to 1184x496. Each new host runtime must pass the same
/// live-activity predicate used by verified and TryOpenDisplayGate, without
/// waiting for a periodic inline-success line or the 30 s NR-VERDICT.
/// </summary>
[TestFixture]
public sealed class Dlss5LifecycleTests
{
    private const string Initial =
        "09:18:00:500 [1] feature 18 created via the signed snippet after DLSS/DLAA for NR input 1184x496 -> output 1184x496\r\n" +
        "09:18:00:700 [1] inline feature 18 evaluation succeeded (count=1, NR input 1184x496, output 1184x496, 1 stack pass(es) [native])\r\n" +
        "09:18:00:900 [1] NR-VERDICT v3 state=ENGAGED stage=- evals=1 presents=2\r\n";
    private const string InitialFeed = "09:18:00.600 [feed] feature ready: 1184x496 DLAA, flags=75\r\n";

    private const string Maximize =
        "\r\n09:18:15:432 [2] Destroyed runtime environment on runtime old\r\n" +
        "09:18:15:432 [2] Recreated runtime environment on runtime old\r\n" +
        "09:18:15:500 [2] NR-CARD v1 card=waiting_for_dlss tone=idle trigger=change\r\n" +
        "09:18:17:000 [2] feature 18 created via the signed snippet after DLSS/DLAA for NR input 1600x644 -> output 1600x644\r\n" +
        "09:18:17:080 [2] NR-CARD v1 card=active tone=good trigger=change\r\n" +
        "09:18:17:081 [2] NR pass 1 model: style=0 local_tone=1 structure=1\r\n";
    private const string MaximizeFeed =
        "\r\n09:18:15.432 [feed] effect runtime old destroyed -- it was the bound one\r\n" +
        "09:18:16.700 [feed] feature ready: 1600x644 DLAA, flags=75\r\n";

    private const string Restore =
        "\r\n09:18:54:720 [3] Destroyed runtime environment on runtime old\r\n" +
        "09:18:54:721 [3] Recreated runtime environment on runtime old\r\n" +
        "09:18:55:300 [3] NR-CARD v1 card=waiting_for_dlss tone=idle trigger=change\r\n" +
        "09:18:56:500 [3] feature 18 created via the signed snippet after DLSS/DLAA for NR input 1184x496 -> output 1184x496\r\n" +
        "09:18:56:600 [3] NR-CARD v1 card=active tone=good trigger=change\r\n" +
        "09:18:56:601 [3] NR pass 1 model: style=0 local_tone=1 structure=1\r\n";
    private const string RestoreFeed =
        "\r\n09:18:54.721 [feed] effect runtime old destroyed -- it was the bound one\r\n" +
        "09:18:56.300 [feed] feature ready: 1184x496 DLAA, flags=75\r\n";

    [Test]
    public void StartMaximizeRestoreEachUseFreshActivityAndItsOwnNineSecondGate()
    {
        var ceiling = Dlss5DisplayGate.ReloadOverlayCeiling;
        var quiet = Dlss5DisplayGate.PostVerificationQuietPeriod;

        var start = Dlss5HostEvidenceReader.ParseLatest(Initial, InitialFeed);
        var startEpoch = Dlss5HostEvidenceReader.RuntimeEpochOf(Initial, InitialFeed);
        Assert.Multiple(() =>
        {
            Assert.That(start.Feature18Ran, Is.True);
            Assert.That(start.CanDisplay, Is.True);
            Assert.That(Dlss5DisplayGate.CanOpen(true, start.CanDisplay, start.NrState,
                        ceiling - TimeSpan.FromMilliseconds(1), quiet), Is.False);
            Assert.That(Dlss5DisplayGate.CanOpen(true, start.CanDisplay, start.NrState,
                        ceiling, quiet), Is.True);
        });

        // Maximize: old runtime lines remain; new feed + created + CARD active
        // exists, but the periodic inline-success line is never reprinted.
        var maxLog = Initial + Maximize;
        var maxFeed = InitialFeed + MaximizeFeed;
        var max = Dlss5HostEvidenceReader.ParseLatest(maxLog, maxFeed);
        var maxEpoch = Dlss5HostEvidenceReader.RuntimeEpochOf(maxLog, maxFeed);
        Assert.Multiple(() =>
        {
            Assert.That(maxEpoch, Is.GreaterThan(startEpoch));
            Assert.That(max.Width, Is.EqualTo(1600));
            Assert.That(max.Height, Is.EqualTo(644));
            Assert.That(max.Feature18Ran, Is.False);
            Assert.That(max.RuntimeActive, Is.True);
            Assert.That(max.CanDisplay, Is.True, "verified and gate share this predicate");
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(
                        true, max.CanDisplay, null, ceiling - TimeSpan.FromMilliseconds(1), quiet), Is.False);
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(
                        true, max.CanDisplay, null, ceiling, quiet), Is.True);
        });

        // Restore: another runtime epoch, another fresh active-only proof.
        var restoreLog = maxLog + Restore;
        var restoreFeed = maxFeed + RestoreFeed;
        var restore = Dlss5HostEvidenceReader.ParseLatest(restoreLog, restoreFeed);
        var restoreEpoch = Dlss5HostEvidenceReader.RuntimeEpochOf(restoreLog, restoreFeed);
        Assert.Multiple(() =>
        {
            Assert.That(restoreEpoch, Is.GreaterThan(maxEpoch));
            Assert.That(restore.Width, Is.EqualTo(1184));
            Assert.That(restore.Height, Is.EqualTo(496));
            Assert.That(restore.Feature18Ran, Is.False);
            Assert.That(restore.CanDisplay, Is.True);
            Assert.That(Dlss5DisplayGate.CanOpenAfterReload(
                        true, restore.CanDisplay, null, ceiling, quiet), Is.True);
        });
    }

    [Test]
    public void TheOldRuntimeCannotSatisfyTheNewOneDuringAReloadGap()
    {
        var gapLog = Initial + "\r\n09:18:15:432 [2] Destroyed runtime environment on runtime old\r\n";
        var gapFeed = InitialFeed + "\r\n09:18:15.432 [feed] effect runtime old destroyed -- it was the bound one\r\n";
        var gap = Dlss5HostEvidenceReader.ParseLatest(gapLog, gapFeed);
        Assert.That(gap.CanDisplay, Is.False);
        Assert.That(Dlss5DisplayGate.CanOpenAfterReload(
                    true, gap.CanDisplay, null, Dlss5DisplayGate.ReloadOverlayCeiling,
                    Dlss5DisplayGate.PostVerificationQuietPeriod), Is.False);
    }
}
