using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using mpv_winui.Domains.Playback;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage.Streams;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// The live enhancement: takes real frames out of the playing video, pushes them
/// through the host process, and shows what comes back over the video panel.
///
/// <para>**What runs where.** The player never loads ReShade. mpv keeps its own
/// composition swap chain, audio, OSD and subtitles; this loop grabs the picture
/// mpv presented (subtitles included, the app's UI excluded), sends it to
/// `dlss5-host.exe`, and receives the frame the host read back *after* its own
/// swap chain present — which is after ReShade's hook, Feeder's DLSS SR pass and
/// RenoDX's feature 18 evaluation. Those pixels cover the video area, so what the
/// user watches is the community route's output rather than a badge.</para>
///
/// <para>**What the picture is, not just how big it is.** A screenshot is
/// whatever the video output currently produces. With the player's own chain
/// mounted that is NVIDIA VSR's 2x upscale in RTX HDR's PQ output — four times
/// the pixels and an HDR transfer function — and round 15 handed that buffer to
/// the host labelled as 1080p SDR, which is why its picture striped and washed
/// out. The session therefore takes those two filters out of the chain for as
/// long as it runs (<see cref="RelieveVideoChain"/>, reversible through
/// `vf toggle`), asks mpv for a size it can afford
/// (<see cref="Dlss5FramePipeline.Fit"/>), and lets the native side refuse
/// anything that is still HDR rather than display it as SDR.</para>
///
/// <para>**Why two threads.** `screenshot-raw` is paced by mpv's own presented
/// frames: one grab costs about one frame interval because it returns the next
/// presented frame. Processing a frame takes about as long again. Run in series
/// they would deliver roughly half the video rate, so capture and processing
/// overlap: the capture thread waits for the player, the processing thread waits
/// for the host, and only one frame is ever in flight. A newer frame that arrives
/// while the previous one is still being processed replaces it — nothing queues,
/// so memory cannot grow and no frame older than the newest one is shown.</para>
///
/// <para>**Why the verdict needs the host's logs.** Feature 18 is created and
/// evaluated inside ReShade's present hook by RenoDX. Neither the player nor the
/// frame loop can see that happen, so the frame path alone cannot tell a
/// pass-through frame from a neural one. The add-ons log both facts; the verdict
/// is derived from them and only then from a frame that arrived. A frame that
/// arrives before the feature exists is still shown — it is mpv's own picture
/// with Feeder's super sampling — but the card is not told it verified anything.</para>
///
/// <para>**Why it stops itself.** A refusal is not retried: the same session
/// cannot create a feature on its second frame when the first was refused, so
/// retrying only spends the user's time. Capture hiccups get a few quiet
/// attempts; after that the overlay is hidden first and the picture falls back to
/// mpv's own output. Every failure path hides the overlay before it reports, and
/// every exit path puts the player's own video chain back.</para>
/// </summary>
internal sealed class Dlss5PreviewController : IDisposable
{
    private const int SoftFailureBudget = 3;

    /// <summary>How often the host's logs are re-read while a session is unverified.</summary>
    private static readonly TimeSpan EvidenceInterval = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// How often the video chain is re-checked for the player's own scaler/HDR
    /// landing back in it (a new file, or the settings window). Cheap: two
    /// property reads, and a `vf toggle` only when the state says it is needed.
    /// </summary>
    private static readonly TimeSpan ChainCheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a session may spend before feature 18 has run. The measured
    /// startup on this machine is about twelve seconds (ReShade + NGX + RenoDX
    /// and Feeder's own 60-frame delay), so two and a half times that is a time
    /// out rather than a guess at slowness.
    /// </summary>
    private static readonly TimeSpan VerificationDeadline = TimeSpan.FromSeconds(30);

    private readonly Image _image;
    private readonly TextBlock _badge;
    private readonly DispatcherQueue _dispatcher;
    private readonly FrameGrabber _grab;
    private readonly Func<string, string?> _readProperty;
    private readonly Func<string[], bool> _command;
    private readonly Func<int, int, bool>? _attachHdr;
    private readonly Func<byte[], int, int, bool>? _presentHdr;
    private readonly Action? _hideHdr;
    private bool _hdr;
    private bool _comparisonHidden;
    private int _hdrInputLogCounter;
    private bool _hdrLastInputBlack;

    /// <summary>Per start: Stop closes it, so a new start needs a new one.</summary>
    private FrameMailbox _mailbox = new();

    private CancellationTokenSource? _cancellation;
    private Task? _captureLoop;
    private Task? _processLoop;
    private WriteableBitmap? _bitmap;
    private int _bitmapWidth;
    private int _bitmapHeight;
    private Dlss5HostSession? _session;
    private string _folder = string.Empty;
    private string _backendLabel = string.Empty;
    private int _framesPerSecond = 24;

    /// <summary>
    /// The size the picture is processed at: the source video fitted inside the
    /// processing cap. A 4:3 source keeps its aspect, a 4K one comes down to
    /// 1080p, a 720p one is left alone.
    /// </summary>
    private int _targetWidth;
    private int _targetHeight;

    /// <summary>The video's own size, for deciding whether the output is being upscaled.</summary>
    private int _videoWidth;
    private int _videoHeight;

    /// <summary>
    /// Which of the player's own filters this session switched off, so exactly
    /// those are switched back. A filter the user had already turned off is
    /// never toggled on.
    /// </summary>
    private bool _relievedVsr;
    private bool _relievedHdr;

    /// <summary>
    /// Only one chain change at a time: a stop can overlap a start (the switch is
    /// a two-state control), and the restore of the old session must land before
    /// the relief of the new one instead of after it.
    /// </summary>
    private readonly object _chainGate = new();

    /// <summary>
    /// The session that currently owns the video-chain change (its cancellation
    /// token). A restore is only allowed to run for the owner: a newer start may
    /// already have relieved the chain again, and the old session's restore would
    /// then put the player's filters back under it.
    /// </summary>
    private object? _chainOwner;

    /// <summary>When the chain was last re-checked, in Stopwatch ticks.</summary>
    private long _nextChainCheckTicks;

    /// <summary>True once the chain has been relieved: until then, grabs are not counted as failures.</summary>
    private volatile bool _pipelineReady;

    /// <summary>
    /// Bumped on every start, stop and failure. A loop may still be inside a
    /// blocking capture or a blocking host read when a newer start supersedes it;
    /// this is what keeps the old loop from presenting a frame or publishing a
    /// verdict for a session the user already replaced.
    /// </summary>
    private int _generation;

    /// <summary>Whether a validated frame plus the host's own evidence was published.</summary>
    private int _verified;

    /// <summary>
    /// 1 once the enhanced picture may cover mpv. It stays 0 while the host is
    /// compiling its effect chain and while any third-party startup UI can be
    /// part of the returned frame; the mpv picture remains visible instead.
    /// </summary>
    private int _displayGate;

    /// <summary>When the first ENGAGED evidence was observed, in Stopwatch ticks.</summary>
    private long _verifiedAtTicks;

    /// <summary>The frame captured before this tick is stale and is not shown.</summary>
    private long _gateOpenedAtTicks;

    /// <summary>
    /// When this display cycle began: session start, then restarted each time
    /// the host runtime is recreated for a new frame size. The overlay ceiling
    /// is measured from here, not from the session start.
    /// </summary>
    private long _gateStartedAtTicks;

    /// <summary>Last frame shape for which the host runtime was verified.</summary>
    private int _sessionFrameWidth;
    private int _sessionFrameHeight;

    /// <summary>True while fresh feature-18 evidence for the new runtime is awaited.</summary>
    private bool _reloadPending;

    /// <summary>Runtime epoch that produced the last accepted verification.</summary>
    private int _verifiedRuntimeEpoch = -1;

    /// <summary>1 after the first frame was shown, so the success notice fires once.</summary>
    private int _displayStarted;

    /// <summary>The last evidence read, for the badge and the log.</summary>
    private Dlss5HostEvidence _evidence = Dlss5HostEvidence.Empty;

    private long _startedAtTicks;

    /// <summary>One line, not one per 100 ms, while nothing is playing.</summary>
    private bool _captureIdleLogged;

    /// <summary>Counts one-second windows, so the rate line appears once every five.</summary>
    private int _rateWindows;

    /// <summary>The bytes the UI thread is drawing, guarded against the next frame.</summary>
    private readonly object _presentGate = new();
    private byte[] _presentPixels = Array.Empty<byte>();
    private byte[] _presentSnapshot = Array.Empty<byte>();
    private int _presentWidth;
    private int _presentHeight;
    private int _presentPending;
    private int _presentQueueGeneration;
    private long _presentSerial;
    private readonly Func<(int Width, int Height)>? _getHdrTargetSize;
    private byte[]? _hdrScaledPixels;

    internal Dlss5PreviewController(
        Image image,
        TextBlock badge,
        DispatcherQueue dispatcher,
        FrameGrabber grab,
        Func<string, string?> readProperty,
        Func<string[], bool> command,
        Func<int, int, bool>? attachHdr = null,
        Func<byte[], int, int, bool>? presentHdr = null,
        Action? hideHdr = null,
        Func<(int Width, int Height)>? getHdrTargetSize = null)
    {
        _image = image ?? throw new ArgumentNullException(nameof(image));
        _badge = badge ?? throw new ArgumentNullException(nameof(badge));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _grab = grab ?? throw new ArgumentNullException(nameof(grab));
        _readProperty = readProperty ?? throw new ArgumentNullException(nameof(readProperty));
        _command = command ?? throw new ArgumentNullException(nameof(command));
        _attachHdr = attachHdr;
        _presentHdr = presentHdr;
        _hideHdr = hideHdr;
        _getHdrTargetSize = getHdrTargetSize;
        Dlss5PreviewHub.Changed += OnHubChangedForComparison;
    }

    private void OnHubChangedForComparison()
    {
        if (Dlss5PreviewHub.ShowOriginal)
        {
            Hide();
        }
    }

    /// <summary>Raised on the UI thread when the enhancement stops by itself.</summary>
    internal event Action<Dlss5Verification>? Failed;

    /// <summary>
    /// Raised once per session when the first enhanced frame is actually shown,
    /// not when the host merely reports verification. The success notice belongs
    /// to the moment the picture changes.
    /// </summary>
    internal event Action? DisplayBegan;

    internal bool IsRunning => _processLoop is { IsCompleted: false };

    /// <summary>True once the first enhanced frame has actually been presented.</summary>
    internal bool DisplayStarted => Volatile.Read(ref _displayStarted) != 0;

    /// <summary>Frames per second the loop actually achieved, or 0 while stopped.</summary>
    internal double MeasuredRate { get; private set; }

    /// <summary>Last measured time the host spent presenting one frame, in milliseconds.</summary>
    internal double LastPresentMilliseconds { get; private set; }

    /// <summary>The size frames are processed at, for the log line that reports it.</summary>
    internal (int Width, int Height) ProcessingSize => (_targetWidth, _targetHeight);

    /// <summary>
    /// Starts the loop. <paramref name="backendLabel"/> is the caller's already
    /// decided description of what answers (the card's probe says so), so the
    /// badge cannot drift from the probe.
    /// </summary>
    internal void Start(string folder, int framesPerSecond, string backendLabel)
    {
        var target = folder ?? string.Empty;
        _backendLabel = backendLabel ?? string.Empty;
        _framesPerSecond = Dlss5BridgeSupport.ClampFrameRate(framesPerSecond);

        if (IsRunning && string.Equals(_folder, target, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        StopCore();
        _mailbox = new FrameMailbox();
        _folder = target;
        var outputParams = Read("video-out-params");
        if (Dlss5FramePipeline.OutputIsHlg(outputParams))
        {
            AppContext.AppLogger.Warn("DLSS 5 HDR output is HLG; the HDR preview accepts PQ only");
            Dlss5PreviewHub.PublishVerification(Dlss5Verification.Failed(
                Dlss5FailureKind.Unknown, null,
                "HLG output is not supported; the HDR preview requires PQ"));
            return;
        }
        _hdr = Dlss5FramePipeline.OutputIsPq(outputParams);
        Volatile.Write(ref _verified, 0);
        Volatile.Write(ref _displayGate, 0);
        Interlocked.Exchange(ref _verifiedAtTicks, 0);
        Interlocked.Exchange(ref _gateOpenedAtTicks, 0);
        Interlocked.Exchange(ref _displayStarted, 0);
        _evidence = Dlss5HostEvidence.Empty;
        Interlocked.Exchange(ref _startedAtTicks, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _gateStartedAtTicks, Stopwatch.GetTimestamp());
        _sessionFrameWidth = 0;
        _sessionFrameHeight = 0;
        _reloadPending = false;
        _verifiedRuntimeEpoch = -1;
        Interlocked.Exchange(ref _presentPending, 0);
        Volatile.Write(ref _presentQueueGeneration, 0);
        ResolveProcessingSize();
        if (_hdr && (_attachHdr is null || !_attachHdr(_targetWidth, _targetHeight)))
        {
            Dlss5PreviewHub.PublishVerification(Dlss5Verification.Failed(
                Dlss5FailureKind.Unknown, null, "the HDR overlay swap chain could not be created"));
            return;
        }

        var generation = Interlocked.Increment(ref _generation);
        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        var token = cancellation.Token;

        // The chain change lands before the loops start, and it is the only place
        // it happens: Start runs on the UI thread and the two commands return as
        // soon as mpv has queued them, so this does not park the window.
        lock (_chainGate)
        {
            RelieveVideoChain();
            _chainOwner = cancellation;
            _pipelineReady = true;
        }

        _captureLoop = Task.Run(() => CaptureLoopAsync(generation, token), token);
        _processLoop = Task.Run(() => ProcessLoopAsync(generation, target, token), token);
    }

    internal void Stop()
    {
        Interlocked.Increment(ref _generation);
        StopCore();
    }

    /// <summary>Explicit Apply from the DLSS page: one controlled host restart, never during a drag.</summary>
    internal void Restart()
    {
        if (!IsRunning)
        {
            return;
        }
        var folder = _folder;
        var fps = _framesPerSecond;
        var backend = _backendLabel;
        Stop();
        Start(folder, fps, backend);
    }

    private void StopCore()
    {
        var cancellation = Interlocked.Exchange(ref _cancellation, null);
        if (cancellation is not null)
        {
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already finished; nothing to cancel.
            }
        }

        _captureLoop = null;
        _processLoop = null;
        _mailbox.Close();

        // The player's own chain comes back before anything else: the picture the
        // user is left looking at has to be the one their settings ask for, and a
        // failure path must not keep VSR/HDR off. Owner-scoped and thread-affine:
        // only this session's relief is undone, and only on the UI thread, because
        // a filter toggle reconfigures the video output and the player must not be
        // asked to do that from the frame loop at the same time as its own thread.
        // (Round 17 proved the failure-path crash was elsewhere: the AOT build's
        // disabled reflection JSON serializer in Dlss5BridgeSettings.Save.)
        _pipelineReady = false;
        Volatile.Write(ref _displayGate, 0);
        _reloadPending = false;
        _verifiedRuntimeEpoch = -1;
        Interlocked.Exchange(ref _presentPending, 0);
        Volatile.Write(ref _presentQueueGeneration, 0);
        _sessionFrameWidth = 0;
        _sessionFrameHeight = 0;
        RestoreChainFor(cancellation);

        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null)
        {
            // Disposing writes a quit line and waits for the process; doing it
            // here would put that wait on whichever thread called Stop, which is
            // the UI thread when the switch is turned off.
            _ = Task.Run(session.Dispose);
        }
        MeasuredRate = 0;
        Hide();
    }

    /// <summary>
    /// Decides the processing size from what mpv says the video is. There is
    /// deliberately no fallback to dwidth/dheight: an idle surface can keep
    /// reporting a size after its file is gone, and that stale size is what
    /// turned "no video" into a screenshot failure.
    /// </summary>
    private void ResolveProcessingSize()
    {
        var videoParams = Read("video-params");
        if (!Dlss5MediaGate.HasCurrentFrame(Read("path"), videoParams))
        {
            _videoWidth = 0;
            _videoHeight = 0;
            _targetWidth = 0;
            _targetHeight = 0;
            return;
        }

        var (width, height) = Dlss5FramePipeline.ParseVideoSize(videoParams);
        if (width <= 0 || height <= 0)
        {
            _videoWidth = 0;
            _videoHeight = 0;
            _targetWidth = 0;
            _targetHeight = 0;
            return;
        }

        _videoWidth = width;
        _videoHeight = height;

        var (fitWidth, fitHeight) = Dlss5FramePipeline.Fit(width, height);
        _targetWidth = fitWidth;
        _targetHeight = fitHeight;
    }

    private bool IsCurrent(int generation) => Volatile.Read(ref _generation) == generation;

    private TimeSpan Interval()
    {
        var rate = Math.Clamp(Volatile.Read(ref _framesPerSecond), Dlss5BridgeSupport.MinimumFrameRate,
                              Dlss5BridgeSupport.MaximumFrameRate);
        return TimeSpan.FromMilliseconds(1000.0 / rate);
    }

    /// <summary>
    /// Takes frames out of the player. Deliberately does no processing: it is the
    /// side that has to wait for mpv, and waiting here overlaps with the host.
    /// </summary>
    private async Task CaptureLoopAsync(int generation, CancellationToken token)
    {
        IBuffer? scratch = null;
        var failures = 0;
        while (!token.IsCancellationRequested && IsCurrent(generation))
        {
            var started = Stopwatch.StartNew();
            try
            {
                if (!_pipelineReady)
                {
                    // The chain change lands before the first grab: a frame taken
                    // while the player's own upscaler/HDR is still mounted is not
                    // a frame this loop can use, and counting it as a capture
                    // failure would end the session before it began.
                    await Delay(TimeSpan.FromMilliseconds(50), token).ConfigureAwait(false);
                    continue;
                }

                // The player's own filters are mounted on file-loaded, which is
                // later than Start for a launch that passes a file: without this
                // the first frames are 4K PQ and the session ends before the
                // one-second re-check can catch it.
                EnsureSdrChain(generation);

                var size = ProcessingSizeOf();
                if (size is null)
                {
                    if (!_captureIdleLogged)
                    {
                        _captureIdleLogged = true;
                        AppContext.AppLogger.Info("DLSS 5 loop: waiting for a video picture (video-params unavailable)");
                    }
                    // Nothing loaded, or audio only: a normal state of a player,
                    // not a failure. The overlay goes away and the loop idles.
                    Hide();
                    await Delay(TimeSpan.FromMilliseconds(100), token).ConfigureAwait(false);
                    continue;
                }

                var bytes = (long)size.Value.Width * size.Value.Height * 4;
                if (bytes <= 0 || bytes > int.MaxValue)
                {
                    await Delay(TimeSpan.FromMilliseconds(100), token).ConfigureAwait(false);
                    continue;
                }

                if (scratch is null || scratch.Capacity < bytes)
                {
                    scratch = new Windows.Storage.Streams.Buffer((uint)bytes);
                }

                if (!_grab(scratch, includeSubtitles: true, (uint)size.Value.Width, (uint)size.Value.Height, _hdr,
                           out var width, out var height, out var error)
                    || width == 0 || height == 0)
                {
                    if (++failures >= SoftFailureBudget)
                    {
                        Fail(generation, Dlss5BridgeSupport.FailureFrom(
                            string.IsNullOrEmpty(error) ? "mpv did not produce a screenshot" : error));
                        return;
                    }
                    await Delay(TimeSpan.FromMilliseconds(60), token).ConfigureAwait(false);
                    continue;
                }

                failures = 0;
                var length = (int)(width * height * 4);
                var frame = _mailbox.Rent(length);
                using (var source = scratch.AsStream())
                {
                    source.Position = 0;
                    var read = 0;
                    while (read < length)
                    {
                        var got = source.Read(frame, read, length - read);
                        if (got <= 0)
                        {
                            break;
                        }
                        read += got;
                    }
                    if (read != length)
                    {
                        _mailbox.Recycle(frame);
                        if (++failures >= SoftFailureBudget)
                        {
                            Fail(generation, Dlss5BridgeSupport.FailureFrom("the captured frame could not be read"));
                            return;
                        }
                        continue;
                    }
                }

                if (_hdr)
                {
                    var inputStats = Dlss5BridgeSupport.SampleR10(frame, (int)width, (int)height);
                    var inputBlack = inputStats.Max == 0;
                    if (_hdrInputLogCounter++ % 60 == 0 || inputBlack != _hdrLastInputBlack)
                    {
                        AppContext.AppLogger.Info(
                            "DLSS 5 HDR input: min={} max={} mean={} nonBlack={}/{}",
                            inputStats.Min, inputStats.Max,
                            inputStats.Mean.ToString("0.00", CultureInfo.InvariantCulture),
                            inputStats.NonBlack,
                            inputStats.Samples);
                    }
                    _hdrLastInputBlack = inputBlack;
                }

                _mailbox.Post(frame, (int)width, (int)height, Stopwatch.GetTimestamp());

                var remaining = Interval() - started.Elapsed;
                if (remaining > TimeSpan.Zero)
                {
                    await Delay(remaining, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (!IsCurrent(generation))
                {
                    return;
                }
                AppContext.AppLogger.Warn(ex, "DLSS 5 capture failed");
                if (++failures >= SoftFailureBudget)
                {
                    Fail(generation, Dlss5BridgeSupport.FailureFrom(ex.Message));
                    return;
                }
                await Delay(TimeSpan.FromMilliseconds(60), token).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Owns the host session and presents what it returns. One frame at a time,
    /// so a slow host costs frames rather than memory.
    /// </summary>
    private async Task ProcessLoopAsync(int generation, string folder, CancellationToken token)
    {
        if (!IsCurrent(generation))
        {
            return;
        }

        AppContext.AppLogger.Info("DLSS 5 loop: starting the host in {} at {}x{} (video {}x{})",
                                  folder, _targetWidth, _targetHeight, _videoWidth, _videoHeight);
        var session = Dlss5HostSession.Start(folder, TimeSpan.FromSeconds(40), _hdr, out var startError);
        if (session is null)
        {
            Fail(generation, Dlss5BridgeSupport.FailureFrom(startError));
            return;
        }

        Interlocked.Exchange(ref _session, session);
        if (!IsCurrent(generation))
        {
            // A newer start (or a stop) landed while the session was opening. Its
            // owner will not see this one, so it has to clean up after itself.
            _ = Task.Run(session.Dispose);
            return;
        }
        AppContext.AppLogger.Info("DLSS 5 host started on {} ({})", session.Ready.Adapter, folder);

        var consecutiveFailures = 0;
        var feature18Samples = 0;
        var windowStart = Stopwatch.StartNew();
        var presented = 0;
        var nextEvidenceAt = Stopwatch.GetTimestamp();
        var mediaWasAbsent = false;

        while (!token.IsCancellationRequested && IsCurrent(generation))
        {
            try
            {
                if (!_mailbox.Take(TimeSpan.FromMilliseconds(500), out var frame, out var width, out var height,
                                   out var capturedAt))
                {
                    if (!session.IsAlive)
                    {
                        Fail(generation, Dlss5BridgeSupport.FailureFrom("the host stopped answering"));
                        return;
                    }

                    if (!Dlss5MediaGate.HasCurrentFrame(Read("path"), Read("video-params")))
                    {
                        // A stop or a file switch is not a failed frame. The
                        // capture loop already idles; keep the host/session
                        // intact so a pause or a re-open does not turn into a
                        // false "feature 18 did not run" verdict.
                        mediaWasAbsent = true;
                        Hide();
                        continue;
                    }

                    if (mediaWasAbsent)
                    {
                        // The verification window belongs to the media that is
                        // actually loaded, not to the idle interval before it.
                        mediaWasAbsent = false;
                        Interlocked.Exchange(ref _startedAtTicks, Stopwatch.GetTimestamp());
                    }

                    if (!Verified && ElapsedSinceGateStart() > VerificationDeadline)
                    {
                        Fail(generation, Dlss5BridgeSupport.FailureFrom(
                            "feature 18 did not run in time (no evaluation was recorded)"));
                        return;
                    }
                    ReassertVideoChain(generation);
                    continue;
                }

                if (!session.IsAlive)
                {
                    _mailbox.Recycle(frame);
                    Fail(generation, Dlss5BridgeSupport.FailureFrom("the host stopped answering"));
                    return;
                }

                if (_sessionFrameWidth == 0 || _sessionFrameHeight == 0)
                {
                    _sessionFrameWidth = (int)width;
                    _sessionFrameHeight = (int)height;
                }
                else if (width != _sessionFrameWidth || height != _sessionFrameHeight)
                {
                    // The host recreates its own swap chain and ReShade runtime
                    // for the new size, drawing the 6.8.0 splash into its
                    // output again. Close the gate before this frame can cover
                    // mpv; the original picture stays live while the new
                    // runtime is verified from scratch.
                    BeginHostReload(generation, (int)width, (int)height, "frame size changed");
                    feature18Samples = 0;
                    nextEvidenceAt = 0;
                }

                if (!session.TryProcess(frame, width, height, TimeSpan.FromSeconds(10),
                                        out var output, out var result, out var error, _hdr))
                {
                    _mailbox.Recycle(frame);
                    if (++consecutiveFailures >= SoftFailureBudget)
                    {
                        Fail(generation, Dlss5BridgeSupport.FailureFrom(error));
                        return;
                    }
                    continue;
                }
                // The panel is about to be covered by something that has to be
                // the processed picture and not the frame that went in. Measuring
                // how many pixels the effect changed is what tells the two apart,
                // and it has to happen before the input buffer is recycled.
                var changedFraction = Dlss5BridgeSupport.ChangedFraction(frame, output, result.Width, result.Height);

                if (!Dlss5BridgeSupport.IsValidOutput(frame, output, result.Width, result.Height, out var outputFailure))
                {
                    _mailbox.Recycle(frame);
                    Fail(generation, Dlss5Verification.Failed(
                        outputFailure, null, "the host returned no usable frame"));
                    return;
                }

                // The input buffer goes back to the pool only after the check
                // that reads it: the capture thread would otherwise be free to
                // overwrite it mid-compare.
                _mailbox.Recycle(frame);
                consecutiveFailures = 0;
                LastPresentMilliseconds = result.PresentMs;

                var now = Stopwatch.GetTimestamp();
                if (now >= nextEvidenceAt)
                {
                    nextEvidenceAt = now + (long)(EvidenceInterval.TotalSeconds * Stopwatch.Frequency);
                    var snapshot = Dlss5HostEvidenceReader.ReadSnapshot(folder);
                    var evidence = snapshot.Evidence;
                    if (!evidence.Equals(_evidence))
                    {
                        _evidence = evidence;
                    }
                    var shapeMatches = evidence.DlaaReady
                                       && evidence.Width == _sessionFrameWidth
                                       && evidence.Height == _sessionFrameHeight;
                    var runtimeActive = shapeMatches
                                        && evidence.CanDisplay;
                    var reloadAcceptedNow = false;
                    if (_reloadPending)
                    {
                        // A runtime recreation's old log lines stay on disk.
                        // Only a newer runtime epoch with matching shape and
                        // live feature-18 activity can end the wait. A fresh
                        // runtime may not reprint the periodic inline-success
                        // line, so RuntimeActive is accepted together with the
                        // presenter's real final-backbuffer/black guard.
                        if (snapshot.RuntimeEpoch != _verifiedRuntimeEpoch
                            && runtimeActive)
                        {
                            _reloadPending = false;
                            feature18Samples = 0;
                            reloadAcceptedNow = true;
                        }
                        else
                        {
                            feature18Samples = 0;
                        }
                    }
                    else if (Volatile.Read(ref _displayGate) != 0)
                    {
                        // Host runtime reloaded without a captured frame-size
                        // change (or just after one): close the gate first;
                        // never leave the old verification covering the new
                        // ReShade startup banner.
                        if (!runtimeActive
                            || (!string.IsNullOrEmpty(evidence.NrState) && !evidence.IsEngaged)
                            || snapshot.RuntimeEpoch != _verifiedRuntimeEpoch)
                        {
                            BeginHostReload(generation, _sessionFrameWidth, _sessionFrameHeight,
                                            "host runtime epoch changed");
                            feature18Samples = 0;
                            nextEvidenceAt = 0;
                        }
                    }
                    var qualifies = (reloadAcceptedNow || _verifiedRuntimeEpoch >= 0)
                        ? evidence.CanDisplay
                        : evidence.Feature18Ran;
                    if (!_reloadPending && !Verified && shapeMatches && qualifies
                        && snapshot.RuntimeEpoch != _verifiedRuntimeEpoch
                        && ++feature18Samples >= 2)
                    {
                        // Two samples, not one: the verdict line for the first
                        // evaluated frame is written a few milliseconds after
                        // the evaluation. A single read can see the preceding
                        // NOT_ENGAGED verdict and publish it as this runtime's
                        // result; the next sample carries the settled state.
                        _verifiedRuntimeEpoch = snapshot.RuntimeEpoch;
                        Volatile.Write(ref _verified, 1);
                        if (Interlocked.Read(ref _verifiedAtTicks) == 0)
                        {
                            Interlocked.Exchange(ref _verifiedAtTicks, Stopwatch.GetTimestamp());
                        }
                        var detail = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}, pixels differ {1:0.0}%",
                            evidence.Describe(), changedFraction * 100.0);
                        AppContext.AppLogger.Info("DLSS 5 verified: {}", detail);
                        Dlss5PreviewHub.PublishVerification(Dlss5Verification.Verified(detail));
                    }
                }

                // The gate, not the verdict, decides when the panel may be
                // covered: ReShade's own splash and RenoDX's toast are part of
                // the returned picture while they are on screen.
                TryOpenDisplayGate(generation);
                if (Volatile.Read(ref _displayGate) != 0
                    && capturedAt >= Interlocked.Read(ref _gateOpenedAtTicks))
                {
                    Present(generation, output, result.Width, result.Height);
                    if (Interlocked.Exchange(ref _displayStarted, 1) == 0)
                    {
                        DisplayBegan?.Invoke();
                    }
                }

                presented++;
                var elapsed = windowStart.Elapsed;
                if (elapsed >= TimeSpan.FromSeconds(1))
                {
                    MeasuredRate = presented / elapsed.TotalSeconds;
                    presented = 0;
                    windowStart.Restart();
                    UpdateBadge(generation);
                    // Every fifth second, one line: a run that claims a rate has
                    // to leave the measurement somewhere a reader can check.
                    if (++_rateWindows % 5 == 0)
                    {
                        AppContext.AppLogger.Info(
                            "DLSS 5 rate {} fps, host present {} ms, frame {}/{}",
                            MeasuredRate.ToString("0.00", CultureInfo.InvariantCulture),
                            LastPresentMilliseconds.ToString("0.00", CultureInfo.InvariantCulture),
                            result.Width, result.Height);
                    }
                }

                ReassertVideoChain(generation);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (!IsCurrent(generation))
                {
                    return;
                }
                AppContext.AppLogger.Warn(ex, "DLSS 5 host frame failed");
                if (++consecutiveFailures >= SoftFailureBudget)
                {
                    Fail(generation, Dlss5BridgeSupport.FailureFrom(ex.Message));
                    return;
                }
            }
        }
    }

    /// <summary>
    /// The capture loop's own check, before it takes a frame: the player's filters
    /// are mounted on file-loaded, which happens after Start when the player is
    /// launched with a file. Without this the first frames are 4K in a PQ transfer
    /// function, the native side refuses them (correctly), and the session would
    /// end before the one-second re-check ran. Cheap: two property reads, and a
    /// toggle only when the state says a filter is on.
    /// </summary>
    private void EnsureSdrChain(int generation)
    {
        // Throttling lives in the re-check itself.
        ReassertVideoChain(generation);
    }

    /// <summary>
    /// Takes the player's own upscaler and RTX HDR out of the chain for this
    /// session. `vf toggle` flips the filter's own `enabled` flag and leaves it
    /// mounted with its parameters, so switching it back restores exactly what
    /// the user's settings produced — the same command, no re-derived arguments.
    ///
    /// <para>Why this is not cosmetic: while the enhancement runs, mpv's picture
    /// is covered by the processed one, so VSR's upscale and RTX HDR's remap are
    /// work whose result is discarded — and their output is what the screenshot
    /// carries. Without this the grab is 4x the pixels in a PQ transfer function,
    /// which is both the slow path and the wrong colour one.</para>
    /// </summary>
    private void RelieveVideoChain()
    {
        if (Dlss5FramePipeline.OutputIsHdr(Read("video-out-params")))
        {
            if (Command("vf", "toggle", Dlss5FramePipeline.HdrFilter))
            {
                _relievedHdr = true;
                AppContext.AppLogger.Info("DLSS 5 chain: took RTX HDR out of the video chain for this session");
            }
        }

        if (Dlss5FramePipeline.OutputIsUpscaled(ReadInt("dwidth"), _videoWidth))
        {
            if (Command("vf", "toggle", Dlss5FramePipeline.VsrFilter))
            {
                _relievedVsr = true;
                AppContext.AppLogger.Info("DLSS 5 chain: took the {0}x upscaler out of the video chain for this session",
                                          ReadInt("dwidth") / Math.Max(1, _videoWidth));
            }
        }
    }

    /// <summary>
    /// Puts back exactly the filters the owning session switched off. Runs on the
    /// UI thread and only while that session still owns the change, so a restore
    /// can never undo a newer session's relief or reconfigure the video output
    /// from two threads at once.
    /// </summary>
    private void RestoreChainFor(object? owner)
    {
        if (owner is null)
        {
            return;
        }
        if (!_dispatcher.HasThreadAccess)
        {
            _dispatcher.TryEnqueue(() => RestoreChainFor(owner));
            return;
        }
        lock (_chainGate)
        {
            if (!ReferenceEquals(_chainOwner, owner))
            {
                return;
            }
            _chainOwner = null;
            RestoreVideoChain();
        }
    }

    private void RestoreVideoChain()
    {
        if (_relievedHdr)
        {
            _relievedHdr = false;
            if (Command("vf", "toggle", Dlss5FramePipeline.HdrFilter))
            {
                AppContext.AppLogger.Info("DLSS 5 chain: put RTX HDR back");
            }
        }
        if (_relievedVsr)
        {
            _relievedVsr = false;
            if (Command("vf", "toggle", Dlss5FramePipeline.VsrFilter))
            {
                AppContext.AppLogger.Info("DLSS 5 chain: put the upscaler back");
            }
        }
    }

    /// <summary>
    /// Once a second, while running: a new file (or the settings window) can mount
    /// the player's own filters again, and a picture captured after that would be
    /// the wrong size and the wrong transfer function. Only a state that says
    /// "mounted and on" is toggled, so a filter the user turned off is left alone.
    /// </summary>
    private void ReassertVideoChain(int generation)
    {
        var now = Stopwatch.GetTimestamp();
        if (now < Interlocked.Read(ref _nextChainCheckTicks))
        {
            return;
        }
        Interlocked.Exchange(ref _nextChainCheckTicks, now + (long)(ChainCheckInterval.TotalSeconds * Stopwatch.Frequency));
        if (!IsCurrent(generation))
        {
            return;
        }
        if (!_dispatcher.HasThreadAccess)
        {
            // The toggle reconfigures the video output: it belongs to the UI
            // thread, not to the frame loop.
            _dispatcher.TryEnqueue(() => ReassertVideoChain(generation));
            return;
        }

        lock (_chainGate)
        {
            if (!_pipelineReady)
            {
                return;
            }
            if (Dlss5FramePipeline.OutputIsHdr(Read("video-out-params")))
            {
                if (Command("vf", "toggle", Dlss5FramePipeline.HdrFilter))
                {
                    _relievedHdr = true;
                    AppContext.AppLogger.Warn("DLSS 5 chain: RTX HDR came back; took it out again");
                }
            }
            if (Dlss5FramePipeline.OutputIsUpscaled(ReadInt("dwidth"), _videoWidth))
            {
                if (Command("vf", "toggle", Dlss5FramePipeline.VsrFilter))
                {
                    _relievedVsr = true;
                    AppContext.AppLogger.Warn("DLSS 5 chain: the upscaler came back; took it out again");
                }
            }
        }
    }

    private bool Command(params string[] args)
    {
        try
        {
            return _command(args);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "DLSS 5 chain: mpv refused a filter command");
            return false;
        }
    }

    private bool Verified => Volatile.Read(ref _verified) != 0;

    /// <summary>
    /// The host recreates its composition swap chain and ReShade runtime when
    /// the frame size changes. That second startup draws the same ReShade 6.8.0
    /// banner into the host output for a few seconds. Hide the overlay first and
    /// leave mpv's own live picture in place; keep the host session running and
    /// require fresh evidence from the new runtime before reopening.
    /// </summary>
    private void BeginHostReload(int generation, int width, int height, string reason)
    {
        if (!IsCurrent(generation))
        {
            return;
        }
        _sessionFrameWidth = width;
        _sessionFrameHeight = height;
        Interlocked.Exchange(ref _gateStartedAtTicks, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _verifiedAtTicks, 0);
        Interlocked.Exchange(ref _gateOpenedAtTicks, 0);
        Volatile.Write(ref _verified, 0);
        Volatile.Write(ref _displayGate, 0);
        _evidence = Dlss5HostEvidence.Empty;
        _reloadPending = true;
        AppContext.AppLogger.Info(
            "DLSS 5 display gate: host runtime reload for {0}x{1} ({2}); holding original while startup UI clears",
            width, height, reason);
        Dlss5PreviewHub.PublishVerification(Dlss5Verification.Pending);
        Hide();
    }

    /// <summary>
    /// Opens the display gate once all three facts hold: a real feature-18
    /// evaluation succeeded, RenoDX still reports ENGAGED, and both the
    /// ReShade splash ceiling and a quiet margin after verification have
    /// passed. Until then the player keeps showing mpv's own picture.
    ///
    /// <para>This is not cosmetic. ReShade draws its splash and RenoDX its
    /// toast into the same swap-chain buffer the host reads back, so a frame
    /// presented earlier carries third-party text inside the video rectangle.
    /// The configuration removes the toast (`UiDoNotDisturb=1`); the gate
    /// covers the splash, which ReShade 6.8 has no setting to hide.</para>
    /// </summary>
    private void TryOpenDisplayGate(int generation)
    {
        if (Volatile.Read(ref _displayGate) != 0 || !Verified || !IsCurrent(generation))
        {
            return;
        }

        var evidence = _evidence;
        var now = Stopwatch.GetTimestamp();
        var verifiedAt = Interlocked.Read(ref _verifiedAtTicks);
        if (verifiedAt == 0)
        {
            return;
        }
        var sinceVerified = TimeSpan.FromSeconds(
            (now - verifiedAt) / (double)Stopwatch.Frequency);
        if (!Dlss5DisplayGate.CanOpenAfterReload(
                Verified, evidence.CanDisplay, evidence.NrState, ElapsedSinceGateStart(), sinceVerified))
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _displayGate, 1, 0) != 0)
        {
            return;
        }
        Interlocked.Exchange(ref _gateOpenedAtTicks, now);
        AppContext.AppLogger.Info(
            "DLSS 5 display gate: third-party startup UI is gone; showing enhanced frames after {0:0.0}s",
            ElapsedSinceGateStart().TotalSeconds);
    }

    private TimeSpan ElapsedSinceGateStart()
    {
        var started = Interlocked.Read(ref _gateStartedAtTicks);
        return started == 0
            ? TimeSpan.Zero
            : TimeSpan.FromSeconds((Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency);
    }

    private TimeSpan ElapsedSinceStart()
    {
        var started = Interlocked.Read(ref _startedAtTicks);
        return started == 0
            ? TimeSpan.Zero
            : TimeSpan.FromSeconds((Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency);
    }

    /// <summary>
    /// The size to ask mpv for, re-derived per capture: a file change moves the
    /// video size, and a stale target would either crop the picture or hand the
    /// host a size it did not expect.
    /// </summary>
    private (int Width, int Height)? ProcessingSizeOf()
    {
        var videoParams = Read("video-params");
        if (!Dlss5MediaGate.HasCurrentFrame(Read("path"), videoParams))
        {
            return null;
        }

        var (width, height) = Dlss5FramePipeline.ParseVideoSize(videoParams);
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        if (width > 0 && height > 0 && (width != _videoWidth || height != _videoHeight))
        {
            _videoWidth = width;
            _videoHeight = height;
            var (fitWidth, fitHeight) = Dlss5FramePipeline.Fit(width, height);
            _targetWidth = fitWidth;
            _targetHeight = fitHeight;
        }

        return _targetWidth > 0 && _targetHeight > 0 ? (_targetWidth, _targetHeight) : null;
    }

    private int ReadInt(string name)
    {
        var text = Read(name);
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private string? Read(string name)
    {
        try
        {
            var value = _readProperty(name);
            return string.IsNullOrEmpty(value) ? null : value;
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "DLSS 5 property read failed");
            return null;
        }
    }

    private void Present(int generation, byte[] pixels, int width, int height)
    {
        // A maximized 4K-class panel is larger than the host's 1920x804 output.
        // Scale on this frame-loop thread before the UI handoff; doing the
        // per-pixel work in the dispatcher would freeze XAML and UIA.
        if (_hdr && _getHdrTargetSize is { } getTargetSize)
        {
            var target = getTargetSize();
            if (target.Width > 0 && target.Height > 0)
            {
                _hdrScaledPixels = Dlss5BridgeSupport.ScaleR10ForDisplay(
                    pixels, width, height, target.Width, target.Height, _hdrScaledPixels);
                pixels = _hdrScaledPixels;
                width = target.Width;
                height = target.Height;
            }
        }

        var needed = width * height * 4;
        if (needed <= 0 || pixels.Length < needed)
        {
            return;
        }

        lock (_presentGate)
        {
            if (_presentPixels.Length != needed)
            {
                _presentPixels = new byte[needed];
            }
            System.Buffer.BlockCopy(pixels, 0, _presentPixels, 0, needed);
            _presentWidth = width;
            _presentHeight = height;
            _presentSerial++;
        }

        // At most one display callback is pending. New frames replace the
        // latest buffer and older queued frames are skipped.
        if (Interlocked.Exchange(ref _presentPending, 1) != 0)
        {
            return;
        }
        Volatile.Write(ref _presentQueueGeneration, generation);
        if (!_dispatcher.TryEnqueue(() => DrainPresent(generation)))
        {
            Interlocked.Exchange(ref _presentPending, 0);
        }
    }

    private void DrainPresent(int generation)
    {
        long serial = 0;
        try
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            int width;
            int height;
            lock (_presentGate)
            {
                if (_presentPixels.Length == 0)
                {
                    return;
                }
                if (_presentSnapshot.Length != _presentPixels.Length)
                {
                    _presentSnapshot = new byte[_presentPixels.Length];
                }
                System.Buffer.BlockCopy(_presentPixels, 0, _presentSnapshot, 0, _presentPixels.Length);
                width = _presentWidth;
                height = _presentHeight;
                serial = _presentSerial;
            }

            if (Dlss5PreviewHub.ShowOriginal)
            {
                if (!_comparisonHidden)
                {
                    _comparisonHidden = true;
                    Hide();
                }
                return;
            }
            _comparisonHidden = false;

            // A queued frame from before a runtime reload / hide must not be
            // presented into the new runtime or after the comparison hid it.
            if (Volatile.Read(ref _displayGate) == 0)
            {
                return;
            }

            if (_hdr)
            {
                if (_presentHdr is null || !_presentHdr(_presentSnapshot, width, height))
                {
                    Fail(generation, Dlss5Verification.Failed(
                        Dlss5FailureKind.Unknown, null, "the HDR overlay frame could not be presented"));
                    return;
                }
                _badge.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
                return;
            }
            if (_bitmap is null || _bitmapWidth != width || _bitmapHeight != height)
            {
                _bitmap = new WriteableBitmap(width, height);
                _bitmapWidth = width;
                _bitmapHeight = height;
                _image.Source = _bitmap;
            }

            using (var stream = _bitmap.PixelBuffer.AsStream())
            {
                stream.Write(_presentSnapshot, 0, _presentSnapshot.Length);
            }
            _bitmap.Invalidate();
            _image.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            _badge.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
        }
        finally
        {
            if (Volatile.Read(ref _presentQueueGeneration) == generation)
            {
                Interlocked.Exchange(ref _presentPending, 0);
                bool newer;
                lock (_presentGate)
                {
                    newer = _presentSerial != serial;
                }
                if (newer && IsCurrent(generation) && !Dlss5PreviewHub.ShowOriginal
                    && Volatile.Read(ref _displayGate) != 0
                    && Interlocked.CompareExchange(ref _presentPending, 1, 0) == 0)
                {
                    Volatile.Write(ref _presentQueueGeneration, generation);
                    if (!_dispatcher.TryEnqueue(() => DrainPresent(generation)))
                    {
                        Interlocked.Exchange(ref _presentPending, 0);
                    }
                }
            }
        }
    }

    private void UpdateBadge(int generation)
    {
        var rate = Dlss5BridgeSupport.FormatRate(MeasuredRate);
        var text = string.Format(
            CultureInfo.CurrentCulture,
            AppContext.AppLang.SettingsDlss5PreviewBadge,
            _hdr ? $"{_backendLabel} · HDR" : _backendLabel,
            rate);
        _dispatcher.TryEnqueue(() =>
        {
            if (IsCurrent(generation))
            {
                _badge.Text = text;
            }
        });
    }

    private void Hide()
    {
        _dispatcher.TryEnqueue(() =>
        {
            _image.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            _badge.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            _hideHdr?.Invoke();
        });
    }

    /// <summary>
    /// Publishes the failure, restores mpv's own picture and lets the page turn
    /// the switch off. The generation bump is what keeps a queued Present from
    /// re-covering the video after the fallback.
    /// </summary>
    private void Fail(int generation, Dlss5Verification verification)
    {
        if (!IsCurrent(generation))
        {
            return;
        }

        Interlocked.Increment(ref _generation);
        AppContext.AppLogger.Warn("DLSS 5 enhancement stopped: {0} ({1})", verification.Failure, verification.Detail);
        Dlss5PreviewHub.PublishVerification(verification);
        StopCore();
        _dispatcher.TryEnqueue(() => Failed?.Invoke(verification));
    }


    private static Task Delay(TimeSpan delay, CancellationToken token) =>
        Task.Delay(delay < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : delay, token);

    public void Dispose()
    {
        Stop();
        Dlss5PreviewHub.Changed -= OnHubChangedForComparison;
        _bitmap = null;
    }

    /// <summary>
    /// Hands frames from the capture thread to the processing thread without a
    /// queue: one slot, replaced on arrival. The buffer that is replaced goes
    /// back to the pool instead of being collected, so a 1080p loop does not
    /// allocate 8 MB per frame.
    /// </summary>
    private sealed class FrameMailbox
    {
        private readonly object _gate = new();
        private byte[]? _ready;
        private int _width;
        private int _height;
        private byte[]? _spare;
        private bool _closed;
        private long _capturedAt;

        internal byte[] Rent(int bytes)
        {
            lock (_gate)
            {
                if (_spare is { } spare && spare.Length >= bytes)
                {
                    _spare = null;
                    return spare;
                }
            }
            return new byte[bytes];
        }

        internal void Recycle(byte[]? frame)
        {
            if (frame is null)
            {
                return;
            }
            lock (_gate)
            {
                _spare ??= frame;
            }
        }

        internal void Post(byte[] frame, int width, int height, long capturedAt)
        {
            lock (_gate)
            {
                if (_closed)
                {
                    return;
                }
                if (_ready is { } replaced && _spare is null)
                {
                    _spare = replaced;
                }
                _ready = frame;
                _width = width;
                _height = height;
                _capturedAt = capturedAt;
                Monitor.PulseAll(_gate);
            }
        }

        internal bool Take(TimeSpan timeout, out byte[] frame, out int width, out int height,
                           out long capturedAt)
        {
            frame = Array.Empty<byte>();
            width = 0;
            height = 0;
            capturedAt = 0;
            lock (_gate)
            {
                if (_ready is null && !_closed)
                {
                    Monitor.Wait(_gate, timeout);
                }
                if (_closed || _ready is null)
                {
                    return false;
                }
                frame = _ready;
                width = _width;
                height = _height;
                capturedAt = _capturedAt;
                _ready = null;
                return true;
            }
        }

        internal void Close()
        {
            lock (_gate)
            {
                _closed = true;
                _ready = null;
                Monitor.PulseAll(_gate);
            }
        }
    }
}

/// <summary>
/// One presented frame, in process: mpv's own readout, written into memory the
/// caller owns at the size the caller asked for. <c>destination</c> must hold at
/// least targetWidth*targetHeight*4 bytes; the returned width and height are what
/// actually landed there.
/// </summary>
internal delegate bool FrameGrabber(IBuffer destination, bool includeSubtitles,
                                    uint targetWidth, uint targetHeight, bool hdr,
                                    out uint width, out uint height, out string error);
