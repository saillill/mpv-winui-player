using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using NUnit.Framework;
using System;
using System.IO;

namespace mpv_conf_test;

/// <summary>
/// The component centre's DLSS 5 state, asserted without a window or a GPU.
///
/// <para>What matters here is the ladder the UI is allowed to say: a resolved
/// folder, a present host, a complete payload, a loadable runtime, and finally a
/// real frame. The old card collapsed the first four into "no runtime imported"
/// whenever the stored preference was empty, even when the deployed default
/// payload was sitting beside the application. These tests pin the distinction
/// so that sentence cannot come back.</para>
/// </summary>
[TestFixture]
public sealed class Dlss5ComponentTests
{
    private string _folder = string.Empty;

    [SetUp]
    public void CreateFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), "mpvw-ui05-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void DeleteFolder()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private void WritePayload(params string[] skip)
    {
        foreach (var name in Dlss5HostFolder.PayloadFiles)
        {
            if (Array.IndexOf(skip, name) >= 0)
            {
                continue;
            }

            File.WriteAllBytes(Path.Combine(_folder, name), [1, 2, 3]);
        }
    }

    private static Dlss5BridgeProbe ProbeFor(string folder, Dlss5NgxStatus status) => new(
        Dlss5RuntimeScan.Empty with { RequestedPath = folder, Found = true, Directory = true },
        false,
        true,
        string.Empty,
        "NVIDIA GeForce RTX 4070 Ti SUPER",
        true,
        string.Empty,
        18,
        status,
        string.Empty,
        false);

    private Dlss5ComponentState Inspect(Dlss5BridgeProbe? probe = null, Dlss5Verification? verification = null) =>
        Dlss5ComponentInspector.Inspect(_folder, probe, verification);

    [Test]
    public void AnEmptyPreferenceResolvesToTheDeployedDefaultFolderAndIsNotCustom()
    {
        var installRoot = Path.Combine(_folder, "install-root");
        var state = Dlss5ComponentInspector.Inspect(null, null, null, installRoot, null);

        Assert.Multiple(() =>
        {
            Assert.That(state.Folder, Is.EqualTo(Path.Combine(installRoot, Dlss5HostFolder.DefaultFolderName)));
            Assert.That(state.IsCustomFolder, Is.False);
            Assert.That(state.HasHost, Is.False, "this test names a folder that does not exist; it asserts the resolved path, not the machine");
        });
    }

    [Test]
    public void AStoredFolderWinsAndClearingItReturnsToTheDefault()
    {
        var custom = Path.Combine(Path.GetTempPath(), "a-user-chosen-payload");
        var installRoot = Path.Combine(_folder, "install-root");

        Assert.Multiple(() =>
        {
            Assert.That(Dlss5HostFolder.Resolve(custom, installRoot, null), Is.EqualTo(custom));
            Assert.That(Dlss5HostFolder.Resolve(null, installRoot, null),
                Is.EqualTo(Path.Combine(installRoot, Dlss5HostFolder.DefaultFolderName)));
            Assert.That(Dlss5ComponentInspector.Inspect(custom, null, null, installRoot, null).IsCustomFolder, Is.True);
            Assert.That(Dlss5ComponentInspector.Inspect(null, null, null, installRoot, null).IsCustomFolder, Is.False);
        });
    }

    [Test]
    public void AnEmptyFolderIsHostMissingRatherThanNotConfigured()
    {
        var state = Inspect();

        Assert.Multiple(() =>
        {
            Assert.That(state.HasHost, Is.False);
            Assert.That(state.MissingFiles, Is.Not.Empty);
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.HostMissing));
        });
    }

    [Test]
    public void AHostWithoutItsPayloadIsIncompleteNotMissing()
    {
        WritePayload(skip: ["dxgi.dll"]);
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);

        var state = Inspect();

        Assert.Multiple(() =>
        {
            Assert.That(state.HasHost, Is.True);
            Assert.That(state.HasCompletePayload, Is.False);
            Assert.That(state.MissingFiles, Does.Contain("dxgi.dll"));
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.PayloadIncomplete),
                "a present host with missing payload is not the same answer as a folder with no host");
        });
    }

    [Test]
    public void ACompletePayloadBeforeTheProbeIsCheckingNotInstalledAndNotVerified()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);

        var state = Inspect();

        Assert.Multiple(() =>
        {
            Assert.That(state.HasCompletePayload, Is.True);
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.Checking));
            Assert.That(state.IsVerifiedInPlayback, Is.False);
        });
    }

    [Test]
    public void AProbeForAnotherFolderDoesNotMakeThisFolderLoaded()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var other = Path.Combine(Path.GetTempPath(), "some-other-payload");
        var probe = ProbeFor(other, Dlss5NgxStatus.Loaded);

        var state = Inspect(probe);

        Assert.Multiple(() =>
        {
            Assert.That(state.ProbeCompleted, Is.False);
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.Checking),
                "a stale probe of a different folder must not report this folder as loaded");
        });
    }

    [Test]
    public void ALoadedRuntimeIsStillNotVerifiedUntilARealFrameRan()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.Loaded);

        var state = Inspect(probe, Dlss5Verification.NotAttempted);

        Assert.Multiple(() =>
        {
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.Loaded));
            Assert.That(state.IsVerifiedInPlayback, Is.False,
                "a loaded runtime is not a verified frame");
        });
    }

    [Test]
    public void OnlyTheRealFrameVerdictSetsVerified()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.Loaded);
        var verification = Dlss5Verification.Verified("one frame");

        var state = Inspect(probe, verification);

        Assert.Multiple(() =>
        {
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.Verified));
            Assert.That(state.IsVerifiedInPlayback, Is.True);
        });
    }

    [Test]
    public void AnUnloadableProbeWithPresentFilesIsLoadFailedNotMissing()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.RuntimeUnloadable);

        var state = Inspect(probe);

        Assert.Multiple(() =>
        {
            Assert.That(state.HasCompletePayload, Is.True);
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.LoadFailed));
        });
    }

    [Test]
    public void AProbeThatNamesNoRuntimeWithPresentFilesIsLoadFailed()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.RuntimeMissing);

        var state = Inspect(probe);

        Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.LoadFailed));
    }

    [Test]
    public void AnInProgressAttemptIsVerifyingNotVerified()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.Loaded);

        var state = Inspect(probe, Dlss5Verification.Pending);

        Assert.Multiple(() =>
        {
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.Verifying));
            Assert.That(state.IsVerifiedInPlayback, Is.False);
        });
    }

    [Test]
    public void AFailedFrameIsReportedSeparatelyFromALoadFailure()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.Loaded);
        var failed = Dlss5Verification.Failed(Dlss5FailureKind.Timeout, null, "no frame");

        var state = Inspect(probe, failed);

        Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.VerificationFailed));
    }

    [Test]
    public void AProbeThatLoadedTheRuntimeDoesNotChangeTheFolderItDescribes()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.Loaded);

        var state = Inspect(probe);

        Assert.Multiple(() =>
        {
            Assert.That(state.Folder, Is.EqualTo(_folder));
            Assert.That(state.IsCustomFolder, Is.True, "the test folder is passed as the configured folder");
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.Loaded));
        });
    }

    [Test]
    public void TheSameFolderMovesFromCheckingToLoadedToVerifiedAsEvidenceArrives()
    {
        WritePayload();
        File.WriteAllBytes(Path.Combine(_folder, Dlss5HostFolder.ExecutableName), [1]);
        var probe = ProbeFor(_folder, Dlss5NgxStatus.Loaded);

        var checking = Inspect();
        var loaded = Inspect(probe, Dlss5Verification.NotAttempted);
        var verifying = Inspect(probe, Dlss5Verification.Pending);
        var verified = Inspect(probe, Dlss5Verification.Verified("frame"));

        Assert.Multiple(() =>
        {
            Assert.That(checking.Status, Is.EqualTo(Dlss5ComponentStatus.Checking));
            Assert.That(loaded.Status, Is.EqualTo(Dlss5ComponentStatus.Loaded));
            Assert.That(verifying.Status, Is.EqualTo(Dlss5ComponentStatus.Verifying));
            Assert.That(verified.Status, Is.EqualTo(Dlss5ComponentStatus.Verified));
            Assert.That(verified.IsVerifiedInPlayback, Is.True);
        });
    }

    [Test]
    public void TheDeployedDefaultFolderIsRecognisedWithoutACustomPreference()
    {
        const string deployedRoot = @"C:\Apps\mpvw";
        var folder = Path.Combine(deployedRoot, Dlss5HostFolder.DefaultFolderName);
        if (!File.Exists(Path.Combine(folder, Dlss5HostFolder.ExecutableName)))
        {
            Assert.Ignore("the deployed dlss5-host payload is not present on this machine");
        }

        var state = Dlss5ComponentInspector.Inspect(
            null,
            ProbeFor(folder, Dlss5NgxStatus.Loaded),
            Dlss5Verification.NotAttempted,
            deployedRoot,
            null);

        Assert.Multiple(() =>
        {
            Assert.That(state.Folder, Is.EqualTo(folder));
            Assert.That(state.IsCustomFolder, Is.False);
            Assert.That(state.HasHost, Is.True);
            Assert.That(state.HasCompletePayload, Is.True);
            Assert.That(state.Status, Is.EqualTo(Dlss5ComponentStatus.Loaded),
                "the deployed default payload must not be reported as 'no runtime imported'");
        });
    }
}
