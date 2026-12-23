using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace mpv_winui.Domains.Playback;

/// <summary>What the bridge's own probe said about a user-supplied runtime.</summary>
internal enum Dlss5RuntimeState
{
    /// <summary>No folder has been chosen yet.</summary>
    NotConfigured,

    /// <summary>A folder was chosen and holds none of the expected files.</summary>
    Missing,

    /// <summary>Files are present but Windows could not load them.</summary>
    Unloadable,

    /// <summary>Loaded, but without the NGX entry points a caller needs (a forwarder/shim).</summary>
    Shim,

    /// <summary>Loaded and exports the NGX D3D12 entry points.</summary>
    NgxRuntime,
}

/// <summary>Which backend actually produced a frame. Never conflated with DLSS.</summary>
internal enum Dlss5BackendKind
{
    /// <summary>Nothing ran; the preview is off.</summary>
    None,

    /// <summary>The bridge's own D3D12 pass: real GPU work, not DLSS.</summary>
    Fixture,

    /// <summary>A user-supplied Neural Rendering runtime.</summary>
    Ngx,
}

/// <summary>
/// Whether the compiled-in feature-18 backend can actually run, and if not, at
/// which step it stops. This is the second half of the probe: `NgxBackend` in
/// <see cref="Dlss5BridgeProbe"/> is the compile-time fact, this is the
/// run-time one.
/// </summary>
internal enum Dlss5NgxStatus
{
    /// <summary>A bridge that predates this field, or no answer.</summary>
    Unknown,

    /// <summary>
    /// The driver core and a model with the feature-18 entry points were found.
    /// This is a capability, not evidence: round 5 measured a machine in exactly
    /// this state whose first real frame was refused, so nothing may call it
    /// "ready" before a frame has come out of it.
    /// </summary>
    Loaded,

    /// <summary>The backend is compiled in but the user has not supplied a model.</summary>
    RuntimeMissing,

    /// <summary>The file is a forwarder: it exports none of the NGX entry points.</summary>
    RuntimeShim,

    /// <summary>The file exists but Windows refused to load it.</summary>
    RuntimeUnloadable,

    /// <summary>The driver's NGX core (_nvngx.dll) was not found.</summary>
    CoreMissing,

    /// <summary>The driver's core loads but lacks entry points this backend calls.</summary>
    CoreIncomplete,
}

/// <summary>One file the scan looked for.</summary>
internal readonly record struct Dlss5RuntimeFile(string Name, bool Present, long Bytes, string Sha256);

/// <summary>The runtime half of the bridge's probe, as values.</summary>
internal sealed record Dlss5RuntimeScan(
    string RequestedPath,
    bool Found,
    bool Directory,
    IReadOnlyList<Dlss5RuntimeFile> Files,
    bool Loadable,
    string LoadError,
    IReadOnlyDictionary<string, bool> Exports,
    string SignatureState,
    string SignatureSubject)
{
    internal static readonly Dlss5RuntimeScan Empty = new(
        string.Empty, false, false, Array.Empty<Dlss5RuntimeFile>(), false, string.Empty,
        new Dictionary<string, bool>(StringComparer.Ordinal), "unsigned", string.Empty);

    /// <summary>
    /// The state that decides what the card and the preview are allowed to say.
    ///
    /// A shim is its own state rather than "found": the shim OptiScaler ships is
    /// loadable, unsigned, and exports none of the NGX entry points, and calling
    /// that "found" is exactly the sentence that made the previous round's
    /// status line wrong in the other direction.
    /// </summary>
    internal Dlss5RuntimeState State
    {
        get
        {
            if (string.IsNullOrWhiteSpace(RequestedPath))
            {
                return Dlss5RuntimeState.NotConfigured;
            }
            if (!Found)
            {
                return Dlss5RuntimeState.Missing;
            }
            if (!Loadable)
            {
                return Dlss5RuntimeState.Unloadable;
            }

            var required = 0;
            var present = 0;
            foreach (var pair in Exports)
            {
                if (!pair.Key.StartsWith("NVSDK_NGX_D3D12_", StringComparison.Ordinal))
                {
                    continue;
                }
                required++;
                if (pair.Value)
                {
                    present++;
                }
            }

            return present == 0 ? Dlss5RuntimeState.Shim : Dlss5RuntimeState.NgxRuntime;
        }
    }

    /// <summary>True when the runtime verified against a trusted root.</summary>
    internal bool IsSigned => string.Equals(SignatureState, "signed", StringComparison.Ordinal);
}

/// <summary>Everything one `probe` run reported.</summary>
internal sealed record Dlss5BridgeProbe(
    Dlss5RuntimeScan Runtime,
    bool FixtureBackend,
    bool NgxBackend,
    string NgxReason,
    string GpuAdapter,
    bool GpuNvidia,
    string GpuError,
    int NgxFeature,
    Dlss5NgxStatus NgxStatus,
    string NgxDetail,
    bool NgxContractStub)
{
    internal static readonly Dlss5BridgeProbe Missing = new(
        Dlss5RuntimeScan.Empty, false, false, "the bridge did not answer", string.Empty, false,
        "probe not run", 18, Dlss5NgxStatus.Unknown, string.Empty, false);
}

/// <summary>Why the preview is, or is not, offered. Same contract as <see cref="Dlss5Block"/>.</summary>
internal enum Dlss5BridgeNote
{
    /// <summary>No runtime folder has been chosen.</summary>
    RuntimeNotConfigured,

    /// <summary>The chosen folder has none of the expected files.</summary>
    RuntimeMissing,

    /// <summary>The files are there but Windows refused to load them.</summary>
    RuntimeUnloadable,

    /// <summary>The payload forwards to a runtime it does not contain.</summary>
    RuntimeIsShim,

    /// <summary>The payload is unsigned or its signature does not verify: community, not NVIDIA.</summary>
    RuntimeIsCommunity,

    /// <summary>This bridge binary was built without the NGX backend.</summary>
    NgxBackendNotBuilt,

    /// <summary>No NVIDIA adapter was found for the bridge's own device.</summary>
    NoNvidiaAdapter,

    /// <summary>The bridge's own D3D12 pass could not open a device.</summary>
    GpuUnavailable,

    /// <summary>The pass is the self-check one, not Neural Rendering.</summary>
    FixtureIsNotDlss,

    /// <summary>The compiled-in feature-18 backend has a driver core and a model.</summary>
    NgxRuntimeLoaded,

    /// <summary>The runtime loaded; a real frame is being requested and none has succeeded yet.</summary>
    NgxVerificationPending,

    /// <summary>A real frame was produced, validated and shown by the feature-18 backend.</summary>
    NgxVerificationVerified,

    /// <summary>A real frame was requested and did not produce valid output.</summary>
    NgxVerificationFailed,

    /// <summary>The backend is compiled in, but no model has been supplied.</summary>
    NgxRuntimeMissing,

    /// <summary>The chosen file is a forwarder, not the Neural Rendering runtime.</summary>
    NgxRuntimeShim,

    /// <summary>The file exists but Windows could not load it.</summary>
    NgxRuntimeUnloadable,

    /// <summary>The driver's NGX core was not found.</summary>
    NgxCoreMissing,

    /// <summary>The driver's core is missing entry points this backend calls.</summary>
    NgxCoreIncomplete,

    /// <summary>The payload is the test fixture, not a runtime.</summary>
    NgxContractStub,
}

/// <summary>
/// How far the one thing that matters has got: a real frame out of the
/// feature-18 backend.
///
/// <para>**Why this is separate from the probe.** The probe answers "are the
/// files and the core there", which round 5 measured to be insufficient: a
/// machine can answer yes to every file and export and still refuse the first
/// frame. Verification is evidence, it is produced asynchronously by the
/// preview loop, and it lives only for the session and for one runtime file --
/// replacing the payload invalidates it.</para>
/// </summary>
internal enum Dlss5VerificationState
{
    /// <summary>No frame has been requested yet.</summary>
    NotAttempted,

    /// <summary>The preview is running and waiting for the first playable frame.</summary>
    InProgress,

    /// <summary>A real frame was produced, validated and shown.</summary>
    Verified,

    /// <summary>A real frame was requested and the backend refused or returned nothing usable.</summary>
    Failed,
}

/// <summary>Why a real frame did not come out, as a value the card translates.</summary>
internal enum Dlss5FailureKind
{
    /// <summary>Nothing failed.</summary>
    None,

    /// <summary>The bridge executable is not deployed beside the app.</summary>
    BridgeMissing,

    /// <summary>The bridge refused to open a session (wrong backend, bad ready line).</summary>
    SessionRefused,

    /// <summary>The driver core refused feature 18 (<c>0xBAD0000B</c>).</summary>
    FeatureCreateRefused,

    /// <summary>The payload or platform rejected the caller (<c>0xBAD00002</c>).</summary>
    PlatformRejected,

    /// <summary>The device or architecture is not supported (<c>0xBAD00001</c>).</summary>
    ArchitectureUnsupported,

    /// <summary>Out of video memory (<c>0xBAD0000D</c>).</summary>
    OutOfMemory,

    /// <summary>mpv did not produce the screenshot the preview needs.</summary>
    CaptureMissing,

    /// <summary>The screenshot exists but could not be decoded.</summary>
    CaptureUndecodable,

    /// <summary>The bridge answered, but the frame it returned was not usable.</summary>
    InvalidOutput,

    /// <summary>The bridge stopped answering, or did not answer in time.</summary>
    Timeout,

    /// <summary>None of the above, recorded with the bridge's own text.</summary>
    Unknown,
}

/// <summary>
/// One verification result: the state, and for a failure the stage and the
/// bridge's own result code. <see cref="Detail"/> is the raw text, kept for the
/// log; the card shows a translated sentence for <see cref="Failure"/>.
/// </summary>
internal sealed record Dlss5Verification(
    Dlss5VerificationState State,
    Dlss5FailureKind Failure,
    int? ResultCode,
    string Detail)
{
    internal static readonly Dlss5Verification NotAttempted =
        new(Dlss5VerificationState.NotAttempted, Dlss5FailureKind.None, null, string.Empty);

    internal static readonly Dlss5Verification Pending =
        new(Dlss5VerificationState.InProgress, Dlss5FailureKind.None, null, string.Empty);

    internal static Dlss5Verification Verified(string detail) =>
        new(Dlss5VerificationState.Verified, Dlss5FailureKind.None, null, detail ?? string.Empty);

    internal static Dlss5Verification Failed(Dlss5FailureKind failure, int? resultCode, string detail) =>
        new(Dlss5VerificationState.Failed, failure, resultCode, detail ?? string.Empty);

    internal bool IsVerified => State == Dlss5VerificationState.Verified;

    internal bool IsFailed => State == Dlss5VerificationState.Failed;
}

/// <summary>
/// The NGX result codes this app can name. Values from the SDK's own result
/// table; <c>0xBAD0000B</c> is `NVSDK_NGX_Result_FAIL_UnableToInitializeFeature`
/// and <c>0xBAD00002</c> is `NVSDK_NGX_Result_FAIL_PlatformError`, both measured
/// on this machine in round 5.
/// </summary>
internal static class Dlss5NgxResult
{
    internal const int FailPlatformError = unchecked((int)0xBAD00002);
    internal const int FailArchitectureNotSupported = unchecked((int)0xBAD00001);
    internal const int FailUnableToInitializeFeature = unchecked((int)0xBAD0000B);
    internal const int FailOutOfMemory = unchecked((int)0xBAD0000D);
}

/// <summary>
/// The bridge's rules, as pure functions: what a probe means, which backend a
/// frame is allowed to claim, and which parameter values are legal.
///
/// <para>**Why this is separate from the process and the window.** Every
/// question here is a decision about values -- a scan, a set of exports, a
/// signature state -- and the previous round failed exactly at that boundary:
/// a hard-coded verdict was shipped as if it were a measurement. Keeping the
/// decision pure is what lets a test pin it, including the case that matters
/// most: a community runtime is described as community, and a self-check pass is
/// never described as DLSS.</para>
/// </summary>
internal static class Dlss5BridgeSupport
{
    internal const int MinimumStrength = 0;
    internal const int MaximumStrength = 100;

    /// <summary>
    /// The processing cadence, in frames per second. The capture side is paced by
    /// mpv's own presented frames, so the ceiling is a real cap on this loop and
    /// not a rate the loop can invent: 24 matches the test media and 30 covers
    /// 30 fps sources.
    /// </summary>
    internal const int MinimumFrameRate = 12;
    internal const int MaximumFrameRate = 30;

    /// <summary>The strengths the card cycles through, in the order it shows them.</summary>
    internal static readonly int[] StrengthSteps = { 0, 25, 50, 75, 100 };

    /// <summary>The rates the card cycles through.</summary>
    internal static readonly int[] FrameRateSteps = { 12, 24, 30 };

    internal static int ClampStrength(int value) => Math.Clamp(value, MinimumStrength, MaximumStrength);

    internal static int ClampFrameRate(int value) => Math.Clamp(value, MinimumFrameRate, MaximumFrameRate);

    /// <summary>The next value in a cycling control, wrapping to the first.</summary>
    internal static int Next(int current, int[] steps)
    {
        if (steps.Length == 0)
        {
            return current;
        }
        var index = Array.IndexOf(steps, current);
        return steps[(index + 1) % steps.Length];
    }

    /// <summary>
    /// Parses one probe line. Tolerant about fields that are absent (a newer or
    /// older bridge), strict about the shape: a line that is not a JSON object,
    /// or that carries no `runtime` object, is an error the caller reports
    /// rather than a probe it silently invents.
    /// </summary>
    internal static Dlss5BridgeProbe Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("probe output is not a JSON object");
        }

        var runtime = root.TryGetProperty("runtime", out var runtimeElement) && runtimeElement.ValueKind == JsonValueKind.Object
            ? ParseRuntime(runtimeElement)
            : Dlss5RuntimeScan.Empty;

        var fixture = root.TryGetProperty("backend", out var backend)
            && backend.ValueKind == JsonValueKind.Object
            && backend.TryGetProperty("fixture", out var fixtureValue)
            && fixtureValue.ValueKind == JsonValueKind.True;

        var ngx = root.TryGetProperty("backend", out var backend2)
            && backend2.ValueKind == JsonValueKind.Object
            && backend2.TryGetProperty("ngx", out var ngxValue)
            && ngxValue.ValueKind == JsonValueKind.True;

        var ngxReason = root.TryGetProperty("backend", out var backend3)
            && backend3.ValueKind == JsonValueKind.Object
            && backend3.TryGetProperty("ngxReason", out var reasonValue)
            && reasonValue.ValueKind == JsonValueKind.String
                ? reasonValue.GetString() ?? string.Empty
                : string.Empty;

        var feature = 18;
        var status = Dlss5NgxStatus.Unknown;
        var detail = string.Empty;
        var contractStub = false;
        if (root.TryGetProperty("backend", out var backend4) && backend4.ValueKind == JsonValueKind.Object)
        {
            if (backend4.TryGetProperty("feature", out var featureValue)
                && featureValue.ValueKind == JsonValueKind.Number
                && featureValue.TryGetInt32(out var parsedFeature))
            {
                feature = parsedFeature;
            }
            if (backend4.TryGetProperty("ngxStatus", out var statusValue)
                && statusValue.ValueKind == JsonValueKind.String)
            {
                status = ParseNgxStatus(statusValue.GetString());
            }
            if (backend4.TryGetProperty("ngxDetail", out var detailValue)
                && detailValue.ValueKind == JsonValueKind.String)
            {
                detail = detailValue.GetString() ?? string.Empty;
            }
            if (backend4.TryGetProperty("ngxModel", out var modelValue)
                && modelValue.ValueKind == JsonValueKind.Object
                && modelValue.TryGetProperty("contractStub", out var stubValue)
                && stubValue.ValueKind == JsonValueKind.True)
            {
                contractStub = true;
            }
        }

        var gpu = root.TryGetProperty("gpu", out var gpuElement) && gpuElement.ValueKind == JsonValueKind.Object
            ? gpuElement
            : default;

        var adapter = gpu.ValueKind == JsonValueKind.Object
            && gpu.TryGetProperty("adapter", out var adapterValue)
            && adapterValue.ValueKind == JsonValueKind.String
                ? adapterValue.GetString() ?? string.Empty
                : string.Empty;

        var nvidia = gpu.ValueKind == JsonValueKind.Object
            && gpu.TryGetProperty("nvidia", out var nvidiaValue)
            && nvidiaValue.ValueKind == JsonValueKind.True;

        var gpuError = gpu.ValueKind == JsonValueKind.Object
            && gpu.TryGetProperty("error", out var gpuErrorValue)
            && gpuErrorValue.ValueKind == JsonValueKind.String
                ? gpuErrorValue.GetString() ?? string.Empty
                : string.Empty;

        return new Dlss5BridgeProbe(runtime, fixture, ngx, ngxReason, adapter, nvidia, gpuError,
            feature, status, detail, contractStub);
    }

    private static Dlss5NgxStatus ParseNgxStatus(string? status) => status switch
    {
        "ready" => Dlss5NgxStatus.Loaded,
        "runtime-missing" => Dlss5NgxStatus.RuntimeMissing,
        "runtime-without-ngx-exports" => Dlss5NgxStatus.RuntimeShim,
        "runtime-unloadable" => Dlss5NgxStatus.RuntimeUnloadable,
        "core-missing" => Dlss5NgxStatus.CoreMissing,
        "core-incomplete" or "core-unloadable" => Dlss5NgxStatus.CoreIncomplete,
        _ => Dlss5NgxStatus.Unknown,
    };

    private static Dlss5RuntimeScan ParseRuntime(JsonElement element)
    {
        var files = new List<Dlss5RuntimeFile>();
        if (element.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in filesElement.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }
                files.Add(new Dlss5RuntimeFile(
                    ReadString(file, "name"),
                    file.TryGetProperty("present", out var present) && present.ValueKind == JsonValueKind.True,
                    ReadLong(file, "bytes"),
                    ReadString(file, "sha256")));
            }
        }

        var exports = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (element.TryGetProperty("exports", out var exportsElement) && exportsElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in exportsElement.EnumerateObject())
            {
                exports[property.Name] = property.Value.ValueKind == JsonValueKind.True;
            }
        }

        var signature = element.TryGetProperty("signature", out var signatureElement)
            && signatureElement.ValueKind == JsonValueKind.Object
                ? signatureElement
                : default;

        return new Dlss5RuntimeScan(
            ReadString(element, "requested"),
            element.TryGetProperty("found", out var found) && found.ValueKind == JsonValueKind.True,
            element.TryGetProperty("directory", out var directory) && directory.ValueKind == JsonValueKind.True,
            files,
            element.TryGetProperty("loadable", out var loadable) && loadable.ValueKind == JsonValueKind.True,
            ReadString(element, "loadError"),
            exports,
            signature.ValueKind == JsonValueKind.Object ? ReadString(signature, "state") : "unsigned",
            signature.ValueKind == JsonValueKind.Object ? ReadString(signature, "subject") : string.Empty);
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static long ReadLong(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var number)
                ? number
                : 0;

    /// <summary>
    /// The notes that hold for this probe, most fundamental first. This is the
    /// text the card shows, and it is computed from what was read: a missing
    /// runtime and a shim runtime produce different sentences, and neither is a
    /// constant in the UI.
    ///
    /// <para>The one-argument overload is a runtime that has not been asked for
    /// a frame yet, so a loaded runtime is described as loaded and nothing
    /// stronger.</para>
    /// </summary>
    internal static IReadOnlyList<Dlss5BridgeNote> Evaluate(Dlss5BridgeProbe probe) =>
        Evaluate(probe, Dlss5Verification.NotAttempted);

    /// <summary>
    /// The same notes, with the verification this session actually earned. A
    /// loaded runtime is only called verified when a real frame succeeded;
    /// otherwise the note says what the frame attempt did.
    /// </summary>
    internal static IReadOnlyList<Dlss5BridgeNote> Evaluate(Dlss5BridgeProbe probe, Dlss5Verification verification)
    {
        var notes = new List<Dlss5BridgeNote>(5);

        switch (probe.Runtime.State)
        {
            case Dlss5RuntimeState.NotConfigured:
                notes.Add(Dlss5BridgeNote.RuntimeNotConfigured);
                break;
            case Dlss5RuntimeState.Missing:
                notes.Add(Dlss5BridgeNote.RuntimeMissing);
                break;
            case Dlss5RuntimeState.Unloadable:
                notes.Add(Dlss5BridgeNote.RuntimeUnloadable);
                break;
            case Dlss5RuntimeState.Shim:
                notes.Add(Dlss5BridgeNote.RuntimeIsShim);
                break;
        }

        if (probe.Runtime.State is Dlss5RuntimeState.Shim or Dlss5RuntimeState.NgxRuntime
            && !probe.Runtime.IsSigned)
        {
            // Unsigned is not a defect of the payload, it is what makes the
            // payload community rather than NVIDIA. Saying which one it is is
            // the difference the last round got wrong.
            notes.Add(Dlss5BridgeNote.RuntimeIsCommunity);
        }

        if (!probe.NgxBackend)
        {
            notes.Add(Dlss5BridgeNote.NgxBackendNotBuilt);
        }
        else
        {
            switch (probe.NgxStatus)
            {
                case Dlss5NgxStatus.Loaded:
                    notes.Add(verification.State switch
                    {
                        Dlss5VerificationState.Verified => Dlss5BridgeNote.NgxVerificationVerified,
                        Dlss5VerificationState.Failed => Dlss5BridgeNote.NgxVerificationFailed,
                        Dlss5VerificationState.InProgress => Dlss5BridgeNote.NgxVerificationPending,
                        _ => Dlss5BridgeNote.NgxRuntimeLoaded,
                    });
                    break;
                case Dlss5NgxStatus.RuntimeMissing:
                    notes.Add(Dlss5BridgeNote.NgxRuntimeMissing);
                    break;
                case Dlss5NgxStatus.RuntimeShim:
                    notes.Add(Dlss5BridgeNote.NgxRuntimeShim);
                    break;
                case Dlss5NgxStatus.RuntimeUnloadable:
                    notes.Add(Dlss5BridgeNote.NgxRuntimeUnloadable);
                    break;
                case Dlss5NgxStatus.CoreMissing:
                    notes.Add(Dlss5BridgeNote.NgxCoreMissing);
                    break;
                case Dlss5NgxStatus.CoreIncomplete:
                    notes.Add(Dlss5BridgeNote.NgxCoreIncomplete);
                    break;
            }
            if (probe.NgxContractStub)
            {
                notes.Add(Dlss5BridgeNote.NgxContractStub);
            }
        }

        if (!probe.GpuNvidia)
        {
            notes.Add(string.IsNullOrEmpty(probe.GpuError)
                ? Dlss5BridgeNote.NoNvidiaAdapter
                : Dlss5BridgeNote.GpuUnavailable);
        }

        return notes;
    }

    /// <summary>
    /// Which backend may label a frame this session produced. Only a loaded
    /// feature-18 backend may say "NGX"; the fixture pass is never offered as a
    /// preview now that the real backend ships, because a self-check frame
    /// labelled "DLSS 5" would be exactly the false effect this card must not
    /// leave in the user's settings.
    /// </summary>
    internal static Dlss5BackendKind BackendOf(Dlss5BridgeProbe probe) =>
        probe.NgxBackend && probe.NgxStatus == Dlss5NgxStatus.Loaded && !probe.NgxContractStub
            ? Dlss5BackendKind.Ngx
            : Dlss5BackendKind.None;

    /// <summary>
    /// True when the switch may start the attempt at all: the runtime loaded and
    /// the bridge owns an NVIDIA device. Whether it <em>works</em> is a separate
    /// fact, recorded by <see cref="Dlss5Verification"/>; the attempt is exactly
    /// how that fact is obtained.
    /// </summary>
    internal static bool CanPreview(Dlss5BridgeProbe probe) =>
        BackendOf(probe) != Dlss5BackendKind.None && probe.GpuNvidia;

    /// <summary>
    /// Classifies a failure the bridge, the session or the preview loop reported.
    /// A result code wins over the text because it is the number the backend
    /// itself produced; the text is the fallback for failures that never reached
    /// NGX (capture, protocol, missing executable).
    /// </summary>
    internal static Dlss5Verification FailureFrom(string? error)
    {
        var text = error ?? string.Empty;
        var hasCode = TryReadNgxResult(text, out var code);

        var kind = hasCode
            ? code switch
            {
                Dlss5NgxResult.FailUnableToInitializeFeature => Dlss5FailureKind.FeatureCreateRefused,
                Dlss5NgxResult.FailPlatformError => Dlss5FailureKind.PlatformRejected,
                Dlss5NgxResult.FailArchitectureNotSupported => Dlss5FailureKind.ArchitectureUnsupported,
                Dlss5NgxResult.FailOutOfMemory => Dlss5FailureKind.OutOfMemory,
                _ => Dlss5FailureKind.Unknown,
            }
            : ClassifyText(text);

        return Dlss5Verification.Failed(kind, hasCode ? code : null, text);
    }

    private static Dlss5FailureKind ClassifyText(string text)
    {
        if (text.Contains("not deployed", StringComparison.OrdinalIgnoreCase))
        {
            return Dlss5FailureKind.BridgeMissing;
        }
        if (text.Contains("did not produce a screenshot", StringComparison.OrdinalIgnoreCase))
        {
            return Dlss5FailureKind.CaptureMissing;
        }
        if (text.Contains("could not be decoded", StringComparison.OrdinalIgnoreCase))
        {
            return Dlss5FailureKind.CaptureUndecodable;
        }
        if (text.Contains("stopped answering", StringComparison.OrdinalIgnoreCase)
            || text.Contains("in time", StringComparison.OrdinalIgnoreCase)
            || text.Contains("timed out", StringComparison.OrdinalIgnoreCase))
        {
            return Dlss5FailureKind.Timeout;
        }
        if (text.Contains("refused to start", StringComparison.OrdinalIgnoreCase)
            || text.Contains("closed its output", StringComparison.OrdinalIgnoreCase)
            || text.Contains("announced the", StringComparison.OrdinalIgnoreCase))
        {
            return Dlss5FailureKind.SessionRefused;
        }
        if (text.Contains("inconsistent frame", StringComparison.OrdinalIgnoreCase)
            || text.Contains("truncated", StringComparison.OrdinalIgnoreCase)
            || text.Contains("no usable frame", StringComparison.OrdinalIgnoreCase)
            || text.Contains("not width*height*4", StringComparison.OrdinalIgnoreCase))
        {
            return Dlss5FailureKind.InvalidOutput;
        }

        return Dlss5FailureKind.Unknown;
    }

    /// <summary>
    /// Reads the NGX result code out of a bridge message. Both spellings occur:
    /// the bridge prints <c>result=-1160773621</c> (a signed decimal) and logs
    /// sometimes carry <c>0xBAD0000B</c>.
    /// </summary>
    internal static bool TryReadNgxResult(string? text, out int result)
    {
        result = 0;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var decimalMatch = System.Text.RegularExpressions.Regex.Match(text, @"result\s*=\s*(-?\d+)");
        if (decimalMatch.Success
            && int.TryParse(decimalMatch.Groups[1].Value, System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture, out result))
        {
            return true;
        }

        var hexMatch = System.Text.RegularExpressions.Regex.Match(text, @"0[xX]([0-9A-Fa-f]{8})");
        if (hexMatch.Success
            && int.TryParse(hexMatch.Groups[1].Value, System.Globalization.NumberStyles.HexNumber,
                            System.Globalization.CultureInfo.InvariantCulture, out result))
        {
            // HexNumber into int keeps the bit pattern, so 0xBAD0000B arrives
            // as the same negative number the bridge prints in decimal.
            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a bridge answer is a frame that may be shown. Structural first
    /// (exact byte count, positive dimensions) and then one content check: when
    /// the input had picture content and the output is a single repeated colour,
    /// the backend did not produce a frame, it produced a buffer. A uniform
    /// input is allowed to produce a uniform output -- a black source is not a
    /// failure.
    /// </summary>
    internal static bool IsValidOutput(byte[]? input, byte[]? output, int width, int height,
                                       out Dlss5FailureKind failure)
    {
        failure = Dlss5FailureKind.InvalidOutput;
        if (width <= 0 || height <= 0)
        {
            return false;
        }
        if (output is null || output.Length != width * height * 4)
        {
            return false;
        }
        if (input is { } source && source.Length == output.Length
            && !IsUniformRgb(source) && IsUniformRgb(output))
        {
            return false;
        }

        failure = Dlss5FailureKind.None;
        return true;
    }

    private static bool IsUniformRgb(byte[] pixels)
    {
        if (pixels.Length < 4)
        {
            return true;
        }

        var r = pixels[0];
        var g = pixels[1];
        var b = pixels[2];
        for (var i = 4; i + 2 < pixels.Length; i += 4)
        {
            if (pixels[i] != r || pixels[i + 1] != g || pixels[i + 2] != b)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Whether two probes describe the same runtime file. Verification is valid
    /// for one payload in one session, so a reprobe of the same file must keep
    /// it while a replaced file (different hash), a moved folder or a different
    /// core state must drop it.
    /// </summary>
    internal static bool SameRuntimeIdentity(Dlss5BridgeProbe left, Dlss5BridgeProbe right) =>
        string.Equals(left.Runtime.RequestedPath, right.Runtime.RequestedPath, StringComparison.OrdinalIgnoreCase)
        && left.NgxStatus == right.NgxStatus
        && string.Equals(IdentityOf(left), IdentityOf(right), StringComparison.OrdinalIgnoreCase);

    private static string IdentityOf(Dlss5BridgeProbe probe)
    {
        foreach (var file in probe.Runtime.Files)
        {
            if (file.Present)
            {
                return $"{file.Name}|{file.Bytes}|{file.Sha256}";
            }
        }
        return probe.Runtime.Found ? "present" : "absent";
    }

    /// <summary>
    /// The CPU reference for the fixture pass, used by the tests to check that
    /// the GPU produced what the pass claims. Deliberately a second
    /// implementation in another language rather than a call into the bridge: a
    /// test that asks the subject for the answer proves nothing.
    /// </summary>
    internal static byte[] FixtureReference(byte[] input, int width, int height, int strength)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (input.Length < width * height * 4)
        {
            throw new ArgumentException("input is shorter than width*height*4", nameof(input));
        }

        strength = ClampStrength(strength);
        var output = new byte[width * height * 4];

        int Offset(int x, int y)
        {
            x = Math.Clamp(x, 0, width - 1);
            y = Math.Clamp(y, 0, height - 1);
            return (y * width + x) * 4;
        }

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var c = Offset(x, y);
                var l = Offset(x - 1, y);
                var r = Offset(x + 1, y);
                var u = Offset(x, y - 1);
                var d = Offset(x, y + 1);
                for (var channel = 0; channel < 3; channel++)
                {
                    var sum = input[l + channel] + input[r + channel] + input[u + channel] + input[d + channel] + 2;
                    var average = sum >> 2;
                    var delta = input[c + channel] - average;
                    var adjusted = input[c + channel] + delta * strength / 100;
                    output[c + channel] = (byte)Math.Clamp(adjusted, 0, 255);
                }
                output[c + 3] = input[c + 3];
            }
        }

        return output;
    }

    /// <summary>One decimal, invariant: the numbers the badge shows are measured, not estimated.</summary>
    internal static string FormatRate(double framesPerSecond) =>
        framesPerSecond.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>
    /// How much of the picture the effect changed, sampled rather than exhaustive:
    /// the question is "is the frame on the panel the processed one or the frame
    /// that went in", and a sampled share answers it in a millisecond at 1080p.
    /// A pass-through frame scores 0; a super-sampled or neural one does not.
    /// </summary>
    internal static double ChangedFraction(byte[]? before, byte[]? after, int width, int height)
    {
        if (before is null || after is null || width <= 0 || height <= 0)
        {
            return 0;
        }
        var length = width * height * 4;
        if (before.Length < length || after.Length < length)
        {
            return 0;
        }

        var changed = 0;
        var sampled = 0;
        // 7 is coprime with the row width in pixels for every common size, so the
        // sample walks different columns on different rows instead of one column.
        for (var i = 0; i + 2 < length; i += 4 * 7)
        {
            var delta = Math.Abs(before[i] - after[i])
                        + Math.Abs(before[i + 1] - after[i + 1])
                        + Math.Abs(before[i + 2] - after[i + 2]);
            if (delta > 8)
            {
                changed++;
            }
            sampled++;
        }

        return sampled == 0 ? 0 : (double)changed / sampled;
    }

    internal readonly record struct R10Stats(uint Min, uint Max, double Mean, uint NonBlack, uint Samples);

    /// <summary>
    /// Low-cost sampled RGB distribution of a packed R10G10B10A2 buffer. This is
    /// deliberately a sampled reading: it is a diagnostic and an all-zero guard,
    /// not a per-pixel image analysis. A true black frame can therefore be held
    /// as black, but the session is never failed for it.
    /// </summary>
    internal static R10Stats SampleR10(byte[]? pixels, int width, int height)
    {
        if (pixels is null || width <= 0 || height <= 0 || pixels.Length < width * height * 4)
        {
            return new R10Stats(0, 0, 0, 0, 0);
        }
        var stepX = Math.Max(1, width / 64);
        var stepY = Math.Max(1, height / 36);
        var min = 1023u;
        var max = 0u;
        var nonBlack = 0u;
        var samples = 0u;
        ulong sum = 0;
        for (var y = 0; y < height; y += stepY)
        {
            var row = y * width * 4;
            for (var x = 0; x < width; x += stepX)
            {
                var offset = row + x * 4;
                var value = (uint)(pixels[offset]
                                   | (pixels[offset + 1] << 8)
                                   | (pixels[offset + 2] << 16)
                                   | (pixels[offset + 3] << 24));
                var r = value & 0x3FFu;
                var g = (value >> 10) & 0x3FFu;
                var b = (value >> 20) & 0x3FFu;
                var pixelMax = Math.Max(r, Math.Max(g, b));
                min = Math.Min(min, pixelMax);
                max = Math.Max(max, pixelMax);
                if (pixelMax > 4)
                {
                    nonBlack++;
                }
                sum += r + g + b;
                samples++;
            }
        }
        return new R10Stats(min, max, samples == 0 ? 0 : (double)sum / (samples * 3.0), nonBlack, samples);
    }

    /// <summary>
    /// Prepares an R10G10B10A2 frame for the presenter on the frame-loop thread.
    /// The maximized panel can be larger than the host's processing size; doing
    /// this CPU scaling in the dispatcher was the UI freeze. Alpha is forced
    /// opaque so the SwapChainPanel composition cannot black the overlay.
    /// </summary>
    internal static byte[] ScaleR10ForDisplay(byte[]? source, int sourceWidth, int sourceHeight,
                                              int targetWidth, int targetHeight, byte[]? reusable)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (sourceWidth <= 0 || sourceHeight <= 0 || targetWidth <= 0 || targetHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetWidth));
        var sourceLength = sourceWidth * sourceHeight * 4;
        if (source.Length < sourceLength)
            throw new ArgumentException("source frame is smaller than its dimensions", nameof(source));
        var needed = targetWidth * targetHeight * 4;
        var target = reusable is not null && reusable.Length >= needed ? reusable : new byte[needed];
        if (sourceWidth == targetWidth && sourceHeight == targetHeight)
        {
            System.Buffer.BlockCopy(source, 0, target, 0, needed);
        }
        else if (targetWidth <= sourceWidth && targetHeight <= sourceHeight)
        {
            DownscaleR10(source, sourceWidth, sourceHeight, target, targetWidth, targetHeight);
        }
        else
        {
            UpscaleR10Bilinear(source, sourceWidth, sourceHeight, target, targetWidth, targetHeight);
        }
        ForceOpaqueR10(target, targetWidth * targetHeight);
        return target;
    }

    private static void ForceOpaqueR10(byte[] pixels, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var offset = i * 4;
            pixels[offset + 3] |= 0xC0;
        }
    }

    private static void DownscaleR10(byte[] source, int sourceWidth, int sourceHeight,
                                     byte[] target, int targetWidth, int targetHeight)
    {
        for (var y = 0; y < targetHeight; y++)
        {
            var y0 = (int)((long)y * sourceHeight / targetHeight);
            var y1 = (int)(((long)y + 1) * sourceHeight / targetHeight);
            if (y1 <= y0) y1 = y0 + 1;
            if (y1 > sourceHeight) y1 = sourceHeight;
            for (var x = 0; x < targetWidth; x++)
            {
                var x0 = (int)((long)x * sourceWidth / targetWidth);
                var x1 = (int)(((long)x + 1) * sourceWidth / targetWidth);
                if (x1 <= x0) x1 = x0 + 1;
                if (x1 > sourceWidth) x1 = sourceWidth;
                long r = 0, g = 0, b = 0, count = 0;
                for (var sy = y0; sy < y1; sy++)
                {
                    var row = sy * sourceWidth * 4;
                    for (var sx = x0; sx < x1; sx++)
                    {
                        var i = row + sx * 4;
                        var v = (uint)(source[i]
                                       | (source[i + 1] << 8)
                                       | (source[i + 2] << 16)
                                       | (source[i + 3] << 24));
                        r += v & 0x3FFu;
                        g += (v >> 10) & 0x3FFu;
                        b += (v >> 20) & 0x3FFu;
                        count++;
                    }
                }
                var o = (y * targetWidth + x) * 4;
                var value = (uint)((r + count / 2) / count)
                            | ((uint)((g + count / 2) / count) << 10)
                            | ((uint)((b + count / 2) / count) << 20)
                            | 0xC0000000u;
                target[o] = (byte)value;
                target[o + 1] = (byte)(value >> 8);
                target[o + 2] = (byte)(value >> 16);
                target[o + 3] = (byte)(value >> 24);
            }
        }
    }

    private static void UpscaleR10Bilinear(byte[] source, int sourceWidth, int sourceHeight,
                                           byte[] target, int targetWidth, int targetHeight)
    {
        for (var y = 0; y < targetHeight; y++)
        {
            var sy = (int)(((long)y * sourceHeight << 16) / targetHeight);
            var y0 = Math.Min(sy >> 16, sourceHeight - 1);
            var y1 = Math.Min(y0 + 1, sourceHeight - 1);
            var wy = sy & 0xFFFF;
            var row0 = y0 * sourceWidth * 4;
            var row1 = y1 * sourceWidth * 4;
            for (var x = 0; x < targetWidth; x++)
            {
                var sx = (int)(((long)x * sourceWidth << 16) / targetWidth);
                var x0 = Math.Min(sx >> 16, sourceWidth - 1);
                var x1 = Math.Min(x0 + 1, sourceWidth - 1);
                var wx = sx & 0xFFFF;
                var i00 = row0 + x0 * 4;
                var i10 = row0 + x1 * 4;
                var i01 = row1 + x0 * 4;
                var i11 = row1 + x1 * 4;
                var p00 = (uint)(source[i00] | (source[i00 + 1] << 8) | (source[i00 + 2] << 16));
                var p10 = (uint)(source[i10] | (source[i10 + 1] << 8) | (source[i10 + 2] << 16));
                var p01 = (uint)(source[i01] | (source[i01 + 1] << 8) | (source[i01 + 2] << 16));
                var p11 = (uint)(source[i11] | (source[i11 + 1] << 8) | (source[i11 + 2] << 16));
                var r = Lerp(Lerp((int)(p00 & 0x3FF), (int)(p10 & 0x3FF), wx),
                             Lerp((int)(p01 & 0x3FF), (int)(p11 & 0x3FF), wx), wy);
                var g = Lerp(Lerp((int)((p00 >> 10) & 0x3FF), (int)((p10 >> 10) & 0x3FF), wx),
                             Lerp((int)((p01 >> 10) & 0x3FF), (int)((p11 >> 10) & 0x3FF), wx), wy);
                var b = Lerp(Lerp((int)((p00 >> 20) & 0x3FF), (int)((p10 >> 20) & 0x3FF), wx),
                             Lerp((int)((p01 >> 20) & 0x3FF), (int)((p11 >> 20) & 0x3FF), wx), wy);
                var o = (y * targetWidth + x) * 4;
                var value = (uint)r | ((uint)g << 10) | ((uint)b << 20) | 0xC0000000u;
                target[o] = (byte)value;
                target[o + 1] = (byte)(value >> 8);
                target[o + 2] = (byte)(value >> 16);
                target[o + 3] = (byte)(value >> 24);
            }
        }
    }

    private static int Lerp(int a, int b, int weight) =>
        a + (((b - a) * weight + 0x8000) >> 16);
}
