using mpv_winui.Domains.Playback;

namespace mpv_winui_test;

/// <summary>
/// The NVIDIA card's status rules and the <c>vf</c> text they read.
///
/// Every filter string here is one the real build produces: they were taken from
/// <c>mpv-2.dll</c> by mounting the filters in an isolated instance and reading
/// <c>vf</c> back (evidence 2026-12-06-stage4a1-nvidia, probe-render.json and the
/// vf-shape probe). "What mpv prints" and "what the card says about it" are two
/// questions, and a mistake in either is silent without a test.
/// </summary>
[TestFixture]
public sealed class NvidiaEnhanceStateTests
{
    // The exact readback of `vf add @vsr:d3d11vpp=format=nv12:scale=2:scaling-mode=nvidia`.
    private const string VsrMounted = "@vsr:d3d11vpp=format=nv12:scale=2:scaling-mode=nvidia";

    // The same filter at the 1.5x the bundled right-click menu mounts.
    private const string VsrMounted15 = "@vsr:d3d11vpp=format=nv12:scale=1.5:scaling-mode=nvidia";

    // The exact readback of `vf add @hdr:d3d11vpp=nvidia-true-hdr`.
    private const string HdrMounted = "@hdr:d3d11vpp=nvidia-true-hdr=";

    private static NvidiaSnapshot Snapshot(
        string? chain = null,
        bool videoLoaded = true,
        int? width = 1280,
        int? height = 720,
        string? sourceGamma = "bt.1886",
        double? sigPeak = 0,
        double? maxLuma = null,
        string? targetGamma = "pq",
        string? colorKind = "HDR",
        bool configOwned = false,
        bool vsr = true,
        NvidiaHdrRequest hdr = NvidiaHdrRequest.Auto) =>
        new(chain, videoLoaded, width, height, sourceGamma, sigPeak, maxLuma,
            targetGamma, colorKind, configOwned, vsr, hdr);

    // ---------- parsing what mpv actually prints ----------

    [Test]
    public void ReadsTheMountReadbackOfBothFilters()
    {
        var chain = NvidiaFilterChain.Parse($"{VsrMounted},{HdrMounted}");

        Assert.Multiple(() =>
        {
            Assert.That(chain.VsrPresent, Is.True);
            Assert.That(chain.VsrEnabled, Is.True);
            Assert.That(chain.HdrPresent, Is.True);
            Assert.That(chain.HdrEnabled, Is.True);
            Assert.That(chain.OtherFiltersPresent, Is.False);
            Assert.That(chain.VsrScale, Is.EqualTo(2));
        });
    }

    [Test]
    public void ReadsTheFractionalScaleTheRightClickMenuMounts()
    {
        // 1.5x is a real option in the bundled menu, and it has to be read in
        // the invariant culture: a locale-aware parse finds nothing on a
        // comma-decimal machine and the card would deny the "1.5x" it is doing.
        var chain = NvidiaFilterChain.Parse(VsrMounted15);

        Assert.Multiple(() =>
        {
            Assert.That(chain.VsrPresent, Is.True);
            Assert.That(chain.VsrScale, Is.EqualTo(1.5));
        });
    }

    [Test]
    public void ReadsTheDisabledSpellingMpvUsesForAToggledFilter()
    {
        // `vf toggle @vsr` produces this, measured: the `!` after the label is
        // the only difference from an enabled filter.
        var chain = NvidiaFilterChain.Parse("@vsr:!d3d11vpp=format=nv12:scale=2:scaling-mode=nvidia");

        Assert.Multiple(() =>
        {
            Assert.That(chain.VsrPresent, Is.True);
            Assert.That(chain.VsrEnabled, Is.False);
        });
    }

    [Test]
    public void DoesNotReadAD3d11vppPassThatIsNotInNvidiaScalingModeAsVsr()
    {
        // Same filter, same label, different scaling mode: this is some other
        // d3d11vpp pass, not the NVIDIA upscale. Calling it VSR would report a
        // mount for a feature that is not running.
        var chain = NvidiaFilterChain.Parse("@vsr:d3d11vpp=format=nv12:scale=2:scaling-mode=bilinear");

        Assert.Multiple(() =>
        {
            Assert.That(chain.VsrPresent, Is.False);
            Assert.That(chain.VsrScale, Is.Null);
        });
    }

    [Test]
    public void TreatsAnyOtherFilterAsAConflict()
    {
        // A graph mpv quoted with %N% because it contains colons; it must not be
        // read as several filters, and must not be mistaken for RTX HDR.
        var chain = NvidiaFilterChain.Parse(
            $"{HdrMounted},@other:lavfi=graph=%15%unsharp=5:5:1.0");

        Assert.Multiple(() =>
        {
            Assert.That(chain.HdrPresent, Is.True);
            Assert.That(chain.OtherFiltersPresent, Is.True);
        });
    }

    [Test]
    public void DoesNotAcceptAnHdrFilterWithItsParameterTurnedOff()
    {
        var chain = NvidiaFilterChain.Parse("@hdr:d3d11vpp=nvidia-true-hdr=no");

        Assert.That(chain.HdrPresent, Is.False);
    }

    [Test]
    public void IgnoresAnUnlabelledD3d11vppFilter()
    {
        // Without the label neither script can address it, so it is not VSR;
        // it is just another filter in the chain.
        var chain = NvidiaFilterChain.Parse("d3d11vpp=format=nv12");

        Assert.Multiple(() =>
        {
            Assert.That(chain.VsrPresent, Is.False);
            Assert.That(chain.OtherFiltersPresent, Is.True);
        });
    }

    [Test]
    public void ReadsAnEmptyChainAsNothingMounted()
    {
        var chain = NvidiaFilterChain.Parse(string.Empty);

        Assert.That(chain, Is.EqualTo(default(NvidiaFilterChain)));
    }

    // ---------- what the card says ----------

    [Test]
    public void ReportsAMountedVsrFilterRatherThanTheSwitchThatAskedForIt()
    {
        var report = NvidiaReport.Evaluate(Snapshot(VsrMounted));

        Assert.Multiple(() =>
        {
            Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Mounted));
            Assert.That(report.VsrScale, Is.EqualTo(2));
        });
    }

    [Test]
    public void AMountedFilterOutranksASwitchThatIsNowOff()
    {
        // The row is off and the filter is visibly in the chain: the chain is
        // the result, the switch only a request. Saying "off" here would
        // contradict what the user can see in the player.
        var report = NvidiaReport.Evaluate(Snapshot(VsrMounted, vsr: false));

        Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Mounted));
    }

    [Test]
    public void AMountedFilterOutranksAConfigOwnedChain()
    {
        // A hand-written vf line is reported as owning the chain only when
        // nothing of ours is in it. When the filter is mounted, "config-owned"
        // is a claim the chain itself contradicts.
        var report = NvidiaReport.Evaluate(Snapshot($"{VsrMounted},{HdrMounted}", configOwned: true));

        Assert.Multiple(() =>
        {
            Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Mounted));
            Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.Mounted));
        });
    }

    [Test]
    public void ReportsOffWhenTheUserTurnedItOffAndNothingIsMounted()
    {
        var report = NvidiaReport.Evaluate(Snapshot(chain: null, vsr: false));

        Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Off));
    }

    [Test]
    public void DoesNotClaimAMountJustBecauseTheSwitchIsOn()
    {
        var report = NvidiaReport.Evaluate(Snapshot(chain: null));

        Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Pending));
    }

    [Test]
    public void DoesNotReportThePreviousFilesChainWhileNothingIsLoaded()
    {
        // Playback stopped, but a stale vf string was read: mpv clears the chain
        // when playback ends, so a leftover mount must not be shown as current.
        var report = NvidiaReport.Evaluate(Snapshot(
            $"{VsrMounted},{HdrMounted}", videoLoaded: false, width: null, height: null));

        Assert.Multiple(() =>
        {
            Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.NoVideo));
            Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.NoVideo));
        });
    }

    [Test]
    public void SaysTheScriptSteppedAsideWhenAnotherFilterIsActive()
    {
        var report = NvidiaReport.Evaluate(Snapshot("@other:lavfi=graph=%15%unsharp=5:5:1.0"));

        Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Yielded));
    }

    [Test]
    public void DoesNotSuppressVsrForAnUnlabelledRtxHdrFilter()
    {
        // vsr_auto.lua treats any nvidia-true-hdr pass as compatible with VSR,
        // whatever its label: the two filters stack by design.
        var chain = NvidiaFilterChain.Parse(
            "@vsr:d3d11vpp=format=nv12:scale=2:scaling-mode=nvidia,d3d11vpp=nvidia-true-hdr=");

        Assert.Multiple(() =>
        {
            Assert.That(chain.HdrPresent, Is.True);
            Assert.That(chain.OtherFiltersPresent, Is.False);
        });

        var report = NvidiaReport.Evaluate(Snapshot(
            "@vsr:d3d11vpp=format=nv12:scale=2:scaling-mode=nvidia,d3d11vpp=nvidia-true-hdr="));
        Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Mounted));
    }

    [Test]
    public void SaysWhyWhenTheSourceIsAlready4K()
    {
        var report = NvidiaReport.Evaluate(Snapshot(width: 3840, height: 2160));

        Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Above4K));
    }

    [Test]
    public void SaysThereIsNoVideoWhenNothingIsLoaded()
    {
        var report = NvidiaReport.Evaluate(Snapshot(videoLoaded: false, width: null, height: null));

        Assert.Multiple(() =>
        {
            Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.NoVideo));
            Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.NoVideo));
        });
    }

    [Test]
    public void RefusesToApplyRtxHdrToAnHdrSource()
    {
        // hdr_auto.lua never doubles an HDR source: mpv issue #17800, and this
        // build has no fix for it.
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null, sourceGamma: "pq", sigPeak: 0, hdr: NvidiaHdrRequest.On));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.SourceIsHdr));
    }

    [Test]
    public void RecognisesAnHdrSourceFromItsPeakAlone()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null, sourceGamma: "unknown", sigPeak: 8.0, hdr: NvidiaHdrRequest.On));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.SourceIsHdr));
    }

    [Test]
    public void WaitsInAutoModeWhenTheDisplayIsNotInHdrOutput()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null, targetGamma: "srgb", colorKind: "SDR"));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.DisplayNotHdr));
    }

    [Test]
    public void FallsBackToThePublishedMonitorKindWhenMpvCannotReadTheTarget()
    {
        // In composition mode mpv cannot get the display info, which is exactly
        // why the player publishes user-data/mpvw/color-kind.
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null, targetGamma: null, colorKind: "SDR"));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.DisplayNotHdr));
    }

    [Test]
    public void AppliesRtxHdrInForceModeEvenOnAnSdrDisplay()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null, targetGamma: "srgb", hdr: NvidiaHdrRequest.On));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.Pending));
    }

    [Test]
    public void ReportsAMountedHdrFilter()
    {
        var report = NvidiaReport.Evaluate(Snapshot(HdrMounted));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.Mounted));
    }

    [Test]
    public void WaitsWhenTheSourceKindIsUnknown()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null, sourceGamma: null, sigPeak: null, maxLuma: null));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.Pending));
    }

    [Test]
    public void ReportsAConfigOwnedChainForBothRows()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null, configOwned: true, hdr: NvidiaHdrRequest.On));

        Assert.Multiple(() =>
        {
            Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.ConfigOwned));
            Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.ConfigOwned));
        });
    }

    [Test]
    public void ReportsADisabledFilterWithoutCallingItMounted()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            "@vsr:!d3d11vpp=format=nv12:scale=2:scaling-mode=nvidia"));

        Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.MountedDisabled));
    }

    [Test]
    public void KeepsTheTwoRowsIndependent()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: VsrMounted, sourceGamma: "pq", hdr: NvidiaHdrRequest.Auto));

        Assert.Multiple(() =>
        {
            Assert.That(report.Vsr, Is.EqualTo(NvidiaStatus.Mounted));
            Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.SourceIsHdr));
        });
    }

    // ---------- the user-data values the card reads ----------

    [TestCase("\"HDR\"", "HDR")]
    [TestCase("HDR", "HDR")]
    [TestCase("\"\"", "")]
    [TestCase("", "")]
    public void AcceptsAUserDataStringWithOrWithoutItsQuotes(string raw, string expected)
    {
        // hdr_auto.lua records that a string read of user-data comes back quoted,
        // and that comparing it unquoted was why RTX Video HDR never engaged.
        Assert.That(NvidiaUserData.Unquote(raw), Is.EqualTo(expected));
    }

    [TestCase("\"yes\"", true)]
    [TestCase("yes", true)]
    [TestCase("\"no\"", false)]
    [TestCase("no", false)]
    [TestCase("", null)]
    [TestCase("\"\"", null)]
    public void ReadsTheVsrFlagInEitherSpelling(string raw, bool? expected)
    {
        Assert.That(NvidiaUserData.Flag(raw), Is.EqualTo(expected));
    }

    [TestCase("\"on\"", "On")]
    [TestCase("off", "Off")]
    [TestCase("\"auto\"", "Auto")]
    [TestCase("", "")]
    public void ReadsTheSessionHdrModeInEitherSpelling(string raw, string expected)
    {
        // The right-click menu sends hdr_auto a new mode for the session, so this
        // value can disagree with the stored setting and has to win.
        var mode = NvidiaUserData.HdrMode(raw);
        Assert.That(mode?.ToString() ?? string.Empty, Is.EqualTo(expected));
    }

    [Test]
    public void QuotedHdrSourceGammaIsStillAnHdrSource()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null,
            sourceGamma: NvidiaUserData.Unquote("\"pq\""),
            hdr: NvidiaHdrRequest.On));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.SourceIsHdr));
    }

    [Test]
    public void QuotedMonitorKindStillCountsAsHdrOutput()
    {
        var report = NvidiaReport.Evaluate(Snapshot(
            chain: null,
            targetGamma: null,
            colorKind: NvidiaUserData.Unquote("\"HDR\""),
            sourceGamma: "bt.1886"));

        Assert.That(report.Hdr, Is.EqualTo(NvidiaStatus.Pending));
    }
}
