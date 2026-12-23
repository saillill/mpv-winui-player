using mpv_winui.Domains.Playback;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace mpv_conf_test;

/// <summary>
/// The DLSS 5 bridge: what a probe means, whether the compiled-in feature-18
/// backend can run, and whether the real call sequence is the one the community
/// video projects proved.
///
/// <para>**Why the contract tests are here.** This machine has no legal
/// Neural Rendering model, so the real kernel cannot be executed and no frame
/// can honestly be called a DLSS frame. What can be proven is the other half:
/// the binary contains the backend, it opens the driver's real NGX core (this is
/// measured, not stubbed), and the create/evaluate/release sequence it sends —
/// feature 18, the DLSSNR parameter block, the bound colour/output resources —
/// is executed against a stand-in runtime that records every call. The stand-in
/// is a fixture; the JSON says `kernel: "stub"` so it can never be mistaken for
/// NVIDIA's output.</para>
///
/// <para>The GPU tests that remain run the self-check pass against an
/// independent CPU implementation, byte for byte. That pass is not DLSS and the
/// product no longer offers it as a preview.</para>
/// </summary>
[TestFixture]
public sealed class Dlss5BridgeTests
{
    private const string RuntimeMissingJson = """
    {"schema":2,"bridge":"2.0.0",
     "runtime":{"requested":"C:\\runtimes\\empty","found":false,"directory":true,
      "files":[{"name":"nvngx_dlssnr.dll","present":false}],"loadable":false,"loadError":"","exports":{},
      "signature":{"state":"unsigned","subject":"","status":0}},
     "gpu":{"open":true,"adapter":"NVIDIA GeForce RTX 4070 Ti SUPER","vendor":4318,"nvidia":true,"error":""},
     "backend":{"fixture":true,"ngx":true,"feature":18,"ngxStatus":"runtime-missing",
      "ngxDetail":"the folder holds no nvngx_dlssnr.dll","ngxCore":{"found":true,"path":"_nvngx.dll","loadable":true,"error":"","exports":{}},
      "ngxModel":{"name":"nvngx_dlssnr.dll","path":"","present":false,"loadable":false,"contractStub":false,"error":"","exports":{}}}}
    """;

    private const string ReadyJson = """
    {"schema":2,"bridge":"2.0.0",
     "runtime":{"requested":"C:\\runtimes\\ngx","found":true,"directory":true,
      "files":[{"name":"nvngx_dlssnr.dll","present":true,"bytes":90000000,"sha256":"aa11"}],
      "loadable":true,"loadError":"","exports":{"NVSDK_NGX_D3D12_Init":true,"NVSDK_NGX_D3D12_CreateFeature":true},
      "signature":{"state":"signed","subject":"NVIDIA Corporation","status":0}},
     "gpu":{"open":true,"adapter":"NVIDIA GeForce RTX 5090","vendor":4318,"nvidia":true,"error":""},
     "backend":{"fixture":true,"ngx":true,"feature":18,"ngxStatus":"ready","ngxDetail":"",
      "ngxCore":{"found":true,"path":"_nvngx.dll","loadable":true,"error":"","exports":{}},
      "ngxModel":{"name":"nvngx_dlssnr.dll","path":"C:\\runtimes\\ngx\\nvngx_dlssnr.dll","present":true,"loadable":true,"contractStub":false,"error":"","exports":{}}}}
    """;

    private const string ShimModelJson = """
    {"schema":2,"bridge":"2.0.0",
     "runtime":{"requested":"C:\\runtimes\\shim","found":true,"directory":true,
      "files":[{"name":"nvngx.dll_dlssnr.dll","present":true,"bytes":115200,"sha256":"903d1b39889d"}],
      "loadable":true,"loadError":"","exports":{"NVSDK_NGX_D3D12_Init":false},
      "signature":{"state":"unsigned","subject":"","status":-2146762496}},
     "gpu":{"open":true,"adapter":"NVIDIA GeForce RTX 4070 Ti SUPER","vendor":4318,"nvidia":true,"error":""},
     "backend":{"fixture":true,"ngx":true,"feature":18,"ngxStatus":"runtime-without-ngx-exports",
      "ngxDetail":"this file is a forwarder, not the Neural Rendering runtime",
      "ngxCore":{"found":true,"path":"_nvngx.dll","loadable":true,"error":"","exports":{}},
      "ngxModel":{"name":"nvngx.dll_dlssnr.dll","path":"","present":true,"loadable":true,"contractStub":false,"error":"","exports":{}}}}
    """;

    private const string CoreMissingJson = """
    {"schema":2,"bridge":"2.0.0",
     "runtime":{"requested":"","found":false,"directory":false,"files":[],"loadable":false,"loadError":"","exports":{},
      "signature":{"state":"unsigned","subject":"","status":0}},
     "gpu":{"open":true,"adapter":"NVIDIA GeForce RTX 4070 Ti SUPER","vendor":4318,"nvidia":true,"error":""},
     "backend":{"fixture":true,"ngx":true,"feature":18,"ngxStatus":"core-missing","ngxDetail":"",
      "ngxCore":{"found":false,"path":"","loadable":false,"error":"","exports":{}},
      "ngxModel":{"name":"nvngx_dlssnr.dll","path":"","present":false,"loadable":false,"contractStub":false,"error":"","exports":{}}}}
    """;

    private const string ContractStubJson = """
    {"schema":2,"bridge":"2.0.0",
     "runtime":{"requested":"C:\\stub","found":true,"directory":true,"files":[],"loadable":true,"loadError":"","exports":{},
      "signature":{"state":"unsigned","subject":"","status":0}},
     "gpu":{"open":true,"adapter":"NVIDIA GeForce RTX 4070 Ti SUPER","vendor":4318,"nvidia":true,"error":""},
     "backend":{"fixture":true,"ngx":true,"feature":18,"ngxStatus":"ready","ngxDetail":"",
      "ngxCore":{"found":true,"path":"stub.dll","loadable":true,"error":"","exports":{}},
      "ngxModel":{"name":"nvngx_dlssnr.dll","path":"stub.dll","present":true,"loadable":true,"contractStub":true,"error":"","exports":{}}}}
    """;

    [Test]
    public void ACompiledBackendWithoutARuntimeSaysExactlyThat()
    {
        var probe = Dlss5BridgeSupport.Parse(RuntimeMissingJson);
        var notes = Dlss5BridgeSupport.Evaluate(probe);

        Assert.That(probe.NgxBackend, Is.True, "the backend is compiled in and the probe must say so");
        Assert.That(probe.NgxFeature, Is.EqualTo(18), "the feature id is part of the contract");
        Assert.That(probe.NgxStatus, Is.EqualTo(Dlss5NgxStatus.RuntimeMissing));
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxRuntimeMissing));
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxBackendNotBuilt),
            "'compiled in, runtime missing' and 'built without the backend' are different facts");
        Assert.That(Dlss5BridgeSupport.BackendOf(probe), Is.EqualTo(Dlss5BackendKind.None));
        Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.False,
            "no runtime means no preview, not a fallback shader labelled DLSS");
    }

    [Test]
    public void ALoadedBackendIsTheOnlyThingThatMayLabelAFrame()
    {
        var probe = Dlss5BridgeSupport.Parse(ReadyJson);
        var notes = Dlss5BridgeSupport.Evaluate(probe);

        Assert.That(probe.NgxStatus, Is.EqualTo(Dlss5NgxStatus.Loaded));
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxRuntimeLoaded));
        Assert.That(notes, Does.Not.Contain(Dlss5BridgeNote.NgxVerificationVerified),
            "the probe saw files, not a frame");
        Assert.That(Dlss5BridgeSupport.BackendOf(probe), Is.EqualTo(Dlss5BackendKind.Ngx));
        Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.True);
    }

    [Test]
    public void AForwarderIsNeverReady()
    {
        var probe = Dlss5BridgeSupport.Parse(ShimModelJson);
        var notes = Dlss5BridgeSupport.Evaluate(probe);

        Assert.That(probe.NgxStatus, Is.EqualTo(Dlss5NgxStatus.RuntimeShim));
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxRuntimeShim));
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.RuntimeIsCommunity));
        Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.False);
    }

    [Test]
    public void AMissingDriverCoreIsItsOwnReason()
    {
        var probe = Dlss5BridgeSupport.Parse(CoreMissingJson);
        Assert.That(Dlss5BridgeSupport.Evaluate(probe), Does.Contain(Dlss5BridgeNote.NgxCoreMissing));
        Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.False);
    }

    [Test]
    public void TheTestFixtureIsNeverOfferedAsADlssBackend()
    {
        var probe = Dlss5BridgeSupport.Parse(ContractStubJson);
        var notes = Dlss5BridgeSupport.Evaluate(probe);

        Assert.That(probe.NgxContractStub, Is.True);
        Assert.That(notes, Does.Contain(Dlss5BridgeNote.NgxContractStub));
        Assert.That(Dlss5BridgeSupport.BackendOf(probe), Is.EqualTo(Dlss5BackendKind.None));
        Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.False);
    }

    [Test]
    public void PreviewNeedsAnNvidiaDevice()
    {
        var probe = Dlss5BridgeSupport.Parse(ReadyJson.Replace("\"nvidia\":true", "\"nvidia\":false"));
        Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.False);
    }

    [Test]
    public void AProbeThatIsNotAnObjectIsAnErrorRatherThanAGuess()
    {
        Assert.Catch<System.Text.Json.JsonException>(() => Dlss5BridgeSupport.Parse("no json here"));
        Assert.Throws<FormatException>(() => Dlss5BridgeSupport.Parse("[1,2,3]"));
    }

    [TestCase(-5, 0)]
    [TestCase(0, 0)]
    [TestCase(50, 50)]
    [TestCase(100, 100)]
    [TestCase(250, 100)]
    public void StrengthIsClampedToWhatTheBridgeAccepts(int input, int expected) =>
        Assert.That(Dlss5BridgeSupport.ClampStrength(input), Is.EqualTo(expected));

    [Test]
    public void TheCyclingControlsWrapInsteadOfStopping()
    {
        Assert.That(Dlss5BridgeSupport.Next(100, Dlss5BridgeSupport.StrengthSteps), Is.EqualTo(0));
        Assert.That(Dlss5BridgeSupport.Next(0, Dlss5BridgeSupport.StrengthSteps), Is.EqualTo(25));
        Assert.That(Dlss5BridgeSupport.Next(24, Dlss5BridgeSupport.FrameRateSteps), Is.EqualTo(30));
    }

    // ---- The parts that run the real bridge ----------------------------------

    private static string RequireBridge()
    {
        var executable = Dlss5BridgeSession.ResolveExecutable();
        if (string.IsNullOrEmpty(executable))
        {
            Assert.Ignore("dlss5-bridge.exe has not been built; run tools\\dlss5-bridge\\build.ps1 first");
        }
        return executable;
    }

    private static string BridgeDirectory() => Path.GetDirectoryName(RequireBridge())!;

    private static string ContractRuntime() => Path.Combine(BridgeDirectory(), "contract", "runtime");

    private static string ContractCore() => Path.Combine(BridgeDirectory(), "contract", "dlss5-ngx-stub.dll");

    private sealed record BridgeRun(int ExitCode, string Output, string Error);

    private static BridgeRun RunBridge(string arguments, string? contractLog = null)
    {
        var executable = RequireBridge();
        var start = new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (contractLog is not null)
        {
            start.Environment["DLSS5_NGX_CONTRACT_LOG"] = contractLog;
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException("the bridge did not start");
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(60000))
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
            throw new TimeoutException($"the bridge did not exit: {arguments}");
        }
        return new BridgeRun(process.ExitCode, output.Trim(), error.Trim());
    }

    private static string EmptyRuntimeFolder()
    {
        var folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, "dlss5-tmp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Test]
    public void TheInstalledProbeReportsTheCompiledBackendAndTheMissingRuntime()
    {
        _ = RequireBridge();
        var folder = EmptyRuntimeFolder();
        try
        {
            var probe = Dlss5BridgeSession.Probe(folder, TimeSpan.FromSeconds(30), out var error);

            Assert.That(error, Is.Empty);
            Assert.That(probe.NgxBackend, Is.True, "this build carries the NGX backend");
            Assert.That(probe.NgxFeature, Is.EqualTo(18));
            Assert.That(probe.NgxStatus, Is.EqualTo(Dlss5NgxStatus.RuntimeMissing));
            Assert.That(probe.Runtime.State, Is.EqualTo(Dlss5RuntimeState.Missing));
            Assert.That(probe.GpuAdapter, Does.Contain("NVIDIA"));
            Assert.That(Dlss5BridgeSupport.CanPreview(probe), Is.False);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The isolated interface contract test: a stand-in core and model record
    /// every call. The assertions are about the sequence and the parameters, not
    /// about pixels, because the stand-in renders nothing and the JSON says so.
    /// </summary>
    [Test]
    public void TheBridgeCallsInitCreateEvaluateAndReleaseForFeature18()
    {
        _ = RequireBridge();
        if (!Directory.Exists(ContractRuntime()) || !File.Exists(ContractCore()))
        {
            Assert.Ignore("the contract stub has not been built; run tools\\dlss5-bridge\\build.ps1 first");
        }

        var folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, "dlss5-tmp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var input = Path.Combine(folder, "in.bgra");
        const int width = 64, height = 36;
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)((i * 37 + 11) & 0xFF);
        }
        File.WriteAllBytes(input, pixels);
        var log = Path.Combine(folder, "calls.log");
        var projectId = "11111111-2222-3333-4444-555555555555";

        try
        {
            var run = RunBridge(
                $"ngx-eval --runtime \"{ContractRuntime()}\" --contract-test --core \"{ContractCore()}\" " +
                $"--in \"{input}\" --w {width} --h {height} --intensity 75 --project-id {projectId}", log);

            Assert.That(run.ExitCode, Is.EqualTo(0), run.Output + run.Error);
            Assert.That(run.Output, Does.Contain("\"backend\":\"ngx\""));
            Assert.That(run.Output, Does.Contain("\"feature\":18"));
            Assert.That(run.Output, Does.Contain("\"contract\":true"));
            Assert.That(run.Output, Does.Contain("\"kernel\":\"stub\""));
            Assert.That(run.Output, Does.Contain("\"output_written\":false"));

            var calls = File.ReadAllText(log);
            Assert.That(calls, Does.Contain($"INIT_PROJECTID project={projectId}"));
            Assert.That(calls, Does.Contain("ALLOCATE"));
            Assert.That(calls, Does.Contain("CREATE feature=18 width=64 height=36"));
            Assert.That(calls, Does.Contain("color=1 output=1 backbuffer=1 subrect=64x36"));
            Assert.That(calls, Does.Contain("EVALUATE feature=18"));
            Assert.That(calls, Does.Contain("reset=1 color=1 output=1"));
            Assert.That(calls, Does.Contain("RELEASE handle="));
            Assert.That(calls, Does.Contain("DESTROY"));
            Assert.That(calls, Does.Contain("SHUTDOWN"));
            Assert.That(calls.IndexOf("CREATE", StringComparison.Ordinal),
                Is.LessThan(calls.IndexOf("EVALUATE", StringComparison.Ordinal)),
                "create must precede evaluate");
            Assert.That(calls.IndexOf("EVALUATE", StringComparison.Ordinal),
                Is.LessThan(calls.IndexOf("RELEASE", StringComparison.Ordinal)),
                "release must follow evaluate");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The real driver core, opened on this machine. It cannot create feature 18
    /// without NVIDIA's model, but it can answer whether the core itself works —
    /// and the capability values this reads are the driver's own.
    /// </summary>
    [Test]
    public void TheDriverCoreCanBeOpenedAndAnswersItsCapabilityBlock()
    {
        _ = RequireBridge();
        var run = RunBridge("ngx-core-session");
        Assert.That(run.ExitCode, Is.EqualTo(0), run.Output + run.Error);

        var json = System.Text.Json.JsonDocument.Parse(run.Output).RootElement;
        Assert.That(json.GetProperty("ok").GetBoolean(), Is.True);
        Assert.That(json.GetProperty("adapter").GetString(), Does.Contain("NVIDIA"));
        Assert.That(json.GetProperty("capability").GetProperty("queried").GetBoolean(), Is.True,
            "the cap came from a real NGX session, not a constant");
        var steps = json.GetProperty("steps").GetRawText();
        Assert.That(steps, Does.Contain("\"step\":\"init-projectid\",\"result\":1"));
        Assert.That(steps, Does.Contain("skipped for the driver core"),
            "Shutdown1 faults on this driver core; skipping it is recorded, not hidden");
    }

    [Test]
    public void TheFixtureBackendStillMatchesTheCpuReference()
    {
        _ = RequireBridge();
        const int width = 37;
        const int height = 21;
        const int strength = 75;

        var input = new byte[width * height * 4];
        for (var i = 0; i < input.Length; i++)
        {
            input[i] = (byte)((i * 53 + 17) & 0xFF);
        }

        var expected = Dlss5BridgeSupport.FixtureReference(input, width, height, strength);

        using var session = Dlss5BridgeSession.Start(string.Empty, strength, TimeSpan.FromSeconds(30),
            out var error);
        Assert.That(session, Is.Not.Null, error);
        Assert.That(session!.TryProcess(input, width, height, TimeSpan.FromSeconds(30),
            out var output, out var gpuMs, out var processError), Is.True, processError);

        Assert.That(output, Is.EqualTo(expected), "the GPU must produce the reference, not roughly it");
        Assert.That(gpuMs, Is.GreaterThan(0), "a pass that reports no time did not run");
    }

    [Test]
    public void AStrengthOfZeroHandsTheFrameBackUnchanged()
    {
        _ = RequireBridge();
        const int width = 16;
        const int height = 9;

        var input = new byte[width * height * 4];
        for (var i = 0; i < input.Length; i++)
        {
            input[i] = (byte)((i * 29 + 7) & 0xFF);
        }

        using var session = Dlss5BridgeSession.Start(string.Empty, 0, TimeSpan.FromSeconds(30),
            out var error);
        Assert.That(session, Is.Not.Null, error);
        Assert.That(session!.TryProcess(input, width, height, TimeSpan.FromSeconds(30),
            out var output, out _, out var processError), Is.True, processError);

        Assert.That(output, Is.EqualTo(input), "strength 0 is a passthrough and has to be exactly one");
    }

    [Test]
    public void TheLocalCommunityPayloadIsProbedAsAForwarder()
    {
        var folder = Environment.GetEnvironmentVariable("MPVW_DLSS5_COMMUNITY_PAYLOAD");
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Assert.Ignore("set MPVW_DLSS5_COMMUNITY_PAYLOAD to a local community payload folder");
        }

        _ = RequireBridge();
        var probe = Dlss5BridgeSession.Probe(folder, TimeSpan.FromSeconds(30), out var error);

        Assert.That(error, Is.Empty);
        Assert.That(probe.Runtime.State, Is.EqualTo(Dlss5RuntimeState.Shim));
        Assert.That(probe.Runtime.IsSigned, Is.False);
        Assert.That(Dlss5BridgeSupport.Evaluate(probe), Does.Contain(Dlss5BridgeNote.RuntimeIsCommunity));
    }

    [Test]
    public void TheSessionRejectsAFrameThatIsNotWidthByHeightBgra()
    {
        _ = RequireBridge();
        using var session = Dlss5BridgeSession.Start(string.Empty, 100, TimeSpan.FromSeconds(30),
            out var error);
        Assert.That(session, Is.Not.Null, error);

        var tooShort = new byte[16 * 9 * 4 - 4];
        Assert.That(session!.TryProcess(tooShort, 16, 9, TimeSpan.FromSeconds(10),
            out _, out _, out var message), Is.False);
        Assert.That(message, Does.Contain("BGRA"));
    }

    /// <summary>
    /// The product path, on a machine with a real payload: `serve --backend ngx`
    /// opens, and the first frame is the thing that decides whether the runtime
    /// works. Gated by an environment variable because the payload is the user's
    /// own file and is not redistributed; without it the test is skipped, not
    /// faked. The expected refusal is the one round 5 measured on this machine
    /// (feature 18, <c>0xBAD0000B</c>) and predates the card's verified state.
    /// </summary>
    [Test]
    public void TheRealNgxSessionRefusesTheFirstFrameWithAFeature18Code()
    {
        var runtime = Environment.GetEnvironmentVariable("MPVW_DLSS5_NGX_RUNTIME");
        if (string.IsNullOrWhiteSpace(runtime) || !Directory.Exists(runtime))
        {
            Assert.Ignore("set MPVW_DLSS5_NGX_RUNTIME to a folder holding nvngx_dlssnr.dll");
        }

        _ = RequireBridge();
        using var session = Dlss5BridgeSession.Start(runtime, 100, TimeSpan.FromSeconds(60),
            out var error, backend: "ngx");
        Assert.That(session, Is.Not.Null, error);

        const int width = 256;
        const int height = 144;
        var frame = new byte[width * height * 4];
        for (var i = 0; i < frame.Length; i++)
        {
            frame[i] = (byte)((i * 31 + 7) & 0xFF);
        }

        Assert.That(session!.TryProcess(frame, width, height, TimeSpan.FromSeconds(60),
            out _, out _, out var processError), Is.False,
            "this machine's driver core refuses feature 18; a success here would mean the machine changed");

        var verification = Dlss5BridgeSupport.FailureFrom(processError);
        Assert.That(verification.Failure, Is.EqualTo(Dlss5FailureKind.FeatureCreateRefused));
        Assert.That(verification.ResultCode, Is.EqualTo(unchecked((int)0xBAD0000B)));
        Assert.That(verification.Detail, Does.Contain("CreateFeature"));
    }
}
