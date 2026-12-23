using mpv_winui.Domains.Playback;
using System;

namespace mpv_conf_test;

/// <summary>
/// The difference between "the payload loaded" and "the payload produced a
/// frame".
///
/// <para>**Why this fixture exists.** Round 5 measured a machine where the DLL,
/// its exports and the driver's NGX core were all present, the probe said
/// `ready`, and the first real frame was refused with `0xBAD0000B`. The card
/// had already told the user the backend was ready. These tests pin the
/// correction: loading is a capability, verification is evidence, and only the
/// second one may be called verified.</para>
///
/// <para>Every value here is a pure function of a probe, a verification record
/// and two byte arrays, so none of it needs a GPU, a window or the bridge
/// process.</para>
/// </summary>
[TestFixture]
public sealed class Dlss5VerificationTests
{
    /// <summary>Driver core, payload and NGX exports all found. Not a frame.</summary>
    private const string LoadedJson = """
    {"schema":2,"bridge":"2.0.0",
     "runtime":{"requested":"C:\\runtimes\\ngx","found":true,"directory":true,
      "files":[{"name":"nvngx_dlssnr.dll","present":true,"bytes":276162560,"sha256":"a8a237a967469c45"}],
      "loadable":true,"loadError":"","exports":{"NVSDK_NGX_D3D12_Init":true,"NVSDK_NGX_D3D12_CreateFeature":true},
      "signature":{"state":"unsigned","subject":"","status":-2146762496}},
     "gpu":{"open":true,"adapter":"NVIDIA GeForce RTX 4070 Ti SUPER","vendor":4318,"nvidia":true,"error":""},
     "backend":{"fixture":true,"ngx":true,"feature":18,"ngxStatus":"ready","ngxDetail":"",
      "ngxCore":{"found":true,"path":"_nvngx.dll","loadable":true,"error":"","exports":{}},
      "ngxModel":{"name":"nvngx_dlssnr.dll","path":"C:\\runtimes\\ngx\\nvngx_dlssnr.dll","present":true,"loadable":true,"contractStub":false,"error":"","exports":{}}}}
    """;

    private const string RuntimeMissingJson = """
    {"schema":2,"bridge":"2.0.0",
     "runtime":{"requested":"C:\\runtimes\\empty","found":false,"directory":true,
      "files":[{"name":"nvngx_dlssnr.dll","present":false}],"loadable":false,"loadError":"","exports":{},
      "signature":{"state":"unsigned","subject":"","status":0}},
     "gpu":{"open":true,"adapter":"NVIDIA GeForce RTX 4070 Ti SUPER","vendor":4318,"nvidia":true,"error":""},
     "backend":{"fixture":true,"ngx":true,"feature":18,"ngxStatus":"runtime-missing","ngxDetail":"",
      "ngxCore":{"found":true,"path":"_nvngx.dll","loadable":true,"error":"","exports":{}},
      "ngxModel":{"name":"nvngx_dlssnr.dll","path":"","present":false,"loadable":false,"contractStub":false,"error":"","exports":{}}}}
    """;

    [Test]
    public void ALoadedRuntimeIsReportedAsLoadedNotVerified()
    {
        var probe = Dlss5BridgeSupport.Parse(LoadedJson);

        Assert.That(probe.NgxStatus, Is.EqualTo(Dlss5NgxStatus.Loaded),
            "the probe token 'ready' means the files and the core were found, and the type now says exactly that");
        Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.True,
            "the switch has to be able to start the attempt that verifies it");

        var notes = Dlss5BridgeSupport.Evaluate(probe);
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxRuntimeLoaded));
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxVerificationVerified),
            "loading a DLL is not evidence that a frame came out of it");
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxVerificationFailed));
    }

    [Test]
    public void OnlyASuccessfulFrameMarksTheRuntimeVerified()
    {
        var probe = Dlss5BridgeSupport.Parse(LoadedJson);
        var verified = Dlss5Verification.Verified("feature 18, 1920x1080, 41.2 ms");

        var notes = Dlss5BridgeSupport.Evaluate(probe, verified);

        Assert.That(verified.IsVerified, Is.True);
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxVerificationVerified));
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxRuntimeLoaded),
            "a verified runtime must not also be described as merely loaded");
    }

    [Test]
    public void AVerificationInProgressIsNotAPass()
    {
        var probe = Dlss5BridgeSupport.Parse(LoadedJson);
        var notes = Dlss5BridgeSupport.Evaluate(probe, Dlss5Verification.Pending);

        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxVerificationPending));
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxVerificationVerified));
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxVerificationFailed));
    }

    [Test]
    public void AVerificationFailureStaysVisibleWithItsStage()
    {
        var probe = Dlss5BridgeSupport.Parse(LoadedJson);
        var failed = Dlss5BridgeSupport.FailureFrom(
            "CreateFeature(feature 18) was refused, result=-1160773621");

        var notes = Dlss5BridgeSupport.Evaluate(probe, failed);

        Assert.That(failed.State, Is.EqualTo(Dlss5VerificationState.Failed));
        Assert.That(failed.Failure, Is.EqualTo(Dlss5FailureKind.FeatureCreateRefused));
        Assert.That(failed.ResultCode, Is.EqualTo(unchecked((int)0xBAD0000B)));
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxVerificationFailed));
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxVerificationVerified));
    }

    [Test]
    public void AMissingRuntimeNeverGainsAVerificationNote()
    {
        var probe = Dlss5BridgeSupport.Parse(RuntimeMissingJson);
        var failed = Dlss5BridgeSupport.FailureFrom("dlss5-bridge.exe is not deployed");

        Assert.That(Dlss5BridgeSupport.Evaluate(probe), Does.Not.Contain(Dlss5BridgeNote.NgxVerificationPending));
        Assert.That(Dlss5BridgeSupport.Evaluate(probe, failed), Does.Not.Contain(Dlss5BridgeNote.NgxVerificationFailed),
            "there was nothing to verify, so the missing-runtime reason is the whole truth");
    }

    [Test]
    public void TheResultCodeIsReadFromTheBridgesOwnText()
    {
        Assert.That(Dlss5BridgeSupport.TryReadNgxResult(
            "CreateFeature(feature 18) was refused, result=-1160773621", out var decimalCode), Is.True);
        Assert.That(decimalCode, Is.EqualTo(unchecked((int)0xBAD0000B)));

        Assert.That(Dlss5BridgeSupport.TryReadNgxResult("NGX refused: 0xBAD00002", out var hexCode), Is.True);
        Assert.That(hexCode, Is.EqualTo(unchecked((int)0xBAD00002)));

        Assert.That(Dlss5BridgeSupport.TryReadNgxResult("0xbad0000d", out var lowerHex), Is.True);
        Assert.That(lowerHex, Is.EqualTo(unchecked((int)0xBAD0000D)));

        Assert.That(Dlss5BridgeSupport.TryReadNgxResult("the bridge stopped answering", out _), Is.False);
        Assert.That(Dlss5BridgeSupport.TryReadNgxResult("", out _), Is.False);
    }

    [Test]
    public void TheRefusalCodeNamesTheStageThatRefused()
    {
        AssertFailure("CreateFeature(feature 18) was refused, result=-1160773621",
            Dlss5FailureKind.FeatureCreateRefused);
        AssertFailure("CreateFeature(feature 18) was refused, result=-1160773630",
            Dlss5FailureKind.PlatformRejected);
        AssertFailure("0xBAD00001", Dlss5FailureKind.ArchitectureUnsupported);
        AssertFailure("0xBAD0000D", Dlss5FailureKind.OutOfMemory);
    }

    [Test]
    public void NonNgxFailuresKeepTheirOwnReasons()
    {
        AssertFailure("dlss5-bridge.exe is not deployed", Dlss5FailureKind.BridgeMissing);
        AssertFailure("the bridge refused to start", Dlss5FailureKind.SessionRefused);
        AssertFailure("mpv did not produce a screenshot", Dlss5FailureKind.CaptureMissing);
        AssertFailure("the captured frame could not be decoded", Dlss5FailureKind.CaptureUndecodable);
        AssertFailure("the bridge stopped answering", Dlss5FailureKind.Timeout);
        AssertFailure("the bridge announced an inconsistent frame", Dlss5FailureKind.InvalidOutput);
        AssertFailure("the bridge returned no usable frame", Dlss5FailureKind.InvalidOutput);
        AssertFailure("something else entirely", Dlss5FailureKind.Unknown);
    }

    private static void AssertFailure(string error, Dlss5FailureKind expected)
    {
        var verification = Dlss5BridgeSupport.FailureFrom(error);
        Assert.That(verification.Failure, Is.EqualTo(expected), error);
    }

    [Test]
    public void AFrameWithNoPixelsIsNotAValidatedOutput()
    {
        const int width = 4;
        const int height = 2;
        var input = Gradient(width, height);

        Assert.That(Dlss5BridgeSupport.IsValidOutput(input, null, width, height, out var missing), Is.False);
        Assert.That(missing, Is.EqualTo(Dlss5FailureKind.InvalidOutput));

        Assert.That(Dlss5BridgeSupport.IsValidOutput(input, new byte[width * height * 4 - 1], width, height, out _), Is.False);
        Assert.That(Dlss5BridgeSupport.IsValidOutput(input, new byte[width * height * 4], width, height, out _), Is.False,
            "an all-zero frame from a picture with content is not evidence the backend ran");
        Assert.That(Dlss5BridgeSupport.IsValidOutput(input, Gradient(width, height), width, height, out var valid), Is.True);
        Assert.That(valid, Is.EqualTo(Dlss5FailureKind.None));
    }

    [Test]
    public void AUniformInputMayProduceAUniformOutput()
    {
        const int width = 3;
        const int height = 3;
        var input = new byte[width * height * 4];
        Array.Fill(input, (byte)0x20);

        Assert.That(Dlss5BridgeSupport.IsValidOutput(input, new byte[width * height * 4], width, height, out _), Is.True,
            "a black source may legitimately produce a black frame; the check is not a brightness test");
    }

    [Test]
    public void AZeroSizedFrameIsNeverValid()
    {
        Assert.That(Dlss5BridgeSupport.IsValidOutput(null, Array.Empty<byte>(), 0, 0, out _), Is.False);
    }

    [Test]
    public void ReplacingTheRuntimeFileInvalidatesTheVerification()
    {
        var before = Dlss5BridgeSupport.Parse(LoadedJson);
        var replaced = Dlss5BridgeSupport.Parse(LoadedJson.Replace("a8a237a967469c45", "bb22cc33dd44ee55"));
        var moved = Dlss5BridgeSupport.Parse(LoadedJson.Replace("C:\\\\runtimes\\\\ngx", "C:\\\\runtimes\\\\other"));

        Assert.That(Dlss5BridgeSupport.SameRuntimeIdentity(before, before), Is.True,
            "re-probing the same folder must not throw away a verification the session already earned");
        Assert.That(Dlss5BridgeSupport.SameRuntimeIdentity(before, replaced), Is.False,
            "a replaced file is a different runtime, whatever the folder is called");
        Assert.That(Dlss5BridgeSupport.SameRuntimeIdentity(before, moved), Is.False);
    }

    private static byte[] Gradient(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)((i * 37 + 11) & 0xFF);
        }
        return pixels;
    }
}
