using System;
using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using mpv_winui.Domains.Playback;
using mpv_winrt;

namespace mpv_winui.Domains.Interpolation;

/// <summary>
/// Keeps the live <c>vf</c> chain in step with the card's switch.
///
/// <para><b>Why polling rather than only the file-loaded event.</b> Three
/// separate things can change the chain after a file loads: the app's own
/// <c>@vsr</c>/<c>@hdr</c> scripts, an <c>auto_profiles</c> reload, and the user
/// detaching filters in the quick panel. A one-shot handler would be right for
/// the first load and silently wrong for every later one. The poll is 500 ms,
/// reads only string properties, and does nothing while the filter is mounted
/// and the switch is on.</para>
///
/// <para><b>Why <c>vf pre</c>.</b> Stage 4A5 measured what happens when RIFE is
/// appended after the app's RTX Video filters: the graph receives 3840x2160
/// x2bgr10 instead of the 1080p source, re-initialises on every format change
/// and drops below real time. Inserting at the front keeps the graph on the
/// source frames and leaves every other filter in place.</para>
///
/// <para>Nothing here writes mpv.conf, changes a user-owned option, or pauses
/// playback. Removing the filter removes only <c>@mpvw-rife</c>.</para>
/// </summary>
internal sealed class InterpolationController : IDisposable
{
    private const string LogPrefix = "interp:";

    private readonly MpvPlayer _player;
    private readonly DispatcherQueue _dispatcher;
    private readonly object _gate = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private bool? _coreSupports;
    private string _lastPath = string.Empty;
    private string _failedPath = string.Empty;
    private int _attempts;
    private double _lastLogAt;
    private double _lastLogPosition;
    private long? _lastDropCount;
    private double _lastRemoveAt;
    private double _lastDisabledLogAt;
    private double _attachAt;
    private bool _runtimeLogged;
    private bool _mountFailureLogged;
    private bool _disposed;

    internal InterpolationController(MpvPlayer player, DispatcherQueue dispatcher)
    {
        _player = player;
        _dispatcher = dispatcher;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += OnTimerTick;
        InterpolationHub.Changed += OnHubChanged;
    }

    internal void Start()
    {
        _timer.Start();
        Tick();
    }

    private void OnHubChanged()
    {
        _dispatcher.TryEnqueue(() =>
        {
            lock (_gate)
            {
                // A deliberate change is also the retry the user asked for after
                // a failed attach; do not make them restart the application.
                _failedPath = string.Empty;
                _attempts = 0;
            }

            Tick();
        });
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                TickCore();
            }
            catch (Exception ex)
            {
                Log($"tick failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    private void TickCore()
    {
        var vf = Read("vf");
        var filters = Read("filters");
        var outputFps = ReadDouble("estimated-vf-fps");
        var sourceFps = ReadDouble("container-fps");
        var mounted = InterpolationSupport.FilterIsActive(vf, filters, outputFps, sourceFps);
        var enabled = InterpolationHub.PlaybackEnabled;

        if (!enabled)
        {
            if (mounted)
            {
                Remove();
            }

            var nowOff = _clock.Elapsed.TotalSeconds;
            if (nowOff - _lastDisabledLogAt >= 30)
            {
                _lastDisabledLogAt = nowOff;
                Log(string.Format(CultureInfo.InvariantCulture,
                    "state=disabled evf={0} dropsTotal={1} pos={2} vfLen={3}",
                    Read("estimated-vf-fps") ?? "?",
                    ReadLong("frame-drop-count")?.ToString(CultureInfo.InvariantCulture) ?? "?",
                    ReadDouble("time-pos")?.ToString("0.###", CultureInfo.InvariantCulture) ?? "?",
                    (vf ?? string.Empty).Length));
            }

            return;
        }

        var path = Read("path") ?? string.Empty;
        if (!string.Equals(path, _lastPath, StringComparison.Ordinal))
        {
            _lastPath = path;
            _attempts = 0;
            _failedPath = string.Empty;
            _lastLogAt = 0;
            _lastLogPosition = 0;
            _lastDropCount = null;
            _attachAt = 0;
            _mountFailureLogged = false;
            InterpolationHub.LastFailure = null;
            InterpolationHub.LastFailurePath = null;
            Log($"file changed: {(path.Length == 0 ? "<none>" : path)}");
        }

        if (mounted)
        {
            _attempts = 0;
            _attachAt = 0;
            LogStatus(vf ?? string.Empty, filters ?? string.Empty, path);
            return;
        }

        // The label is written as soon as `vf pre` accepts the filter, but the
        // TensorRT engine takes seconds to build and mpv lists the filter only
        // once the graph produced a frame. Treat the label as "mounting", not
        // as failure: re-adding here was what made three attaches race and then
        // give up before the first engine finished compiling.
        if (InterpolationSupport.IsMounted(vf))
        {
            var nowMount = _clock.Elapsed.TotalSeconds;
            if (_attachAt == 0)
            {
                _attachAt = nowMount;
            }

            if (nowMount - _attachAt > 40 && !_mountFailureLogged)
            {
                _mountFailureLogged = true;
                InterpolationHub.LastFailure = "no vapoursynth filter appeared within 40 s";
                InterpolationHub.LastFailurePath = path;
                Log("filter label is present but no vapoursynth filter appeared within 40 s");
            }

            return;
        }

        _attachAt = 0;
        _mountFailureLogged = false;

        if (string.IsNullOrEmpty(path) || string.Equals(path, _failedPath, StringComparison.Ordinal))
        {
            return;
        }

        var timePos = ReadDouble("time-pos");
        var eof = string.Equals(Read("eof-reached"), "yes", StringComparison.OrdinalIgnoreCase);
        var idle = string.Equals(Read("idle-active"), "yes", StringComparison.OrdinalIgnoreCase);
        if (eof || idle || timePos is null || timePos < 0.6)
        {
            // Mounting into an EOF/idle chain is the stage 4A5 "return EOF"
            // latch: the script never gets a frame and the filter forwards EOF
            // forever. Wait for frames to flow.
            return;
        }

        if (!CoreSupports())
        {
            if (_attempts == 0)
            {
                Log("current core has no vapoursynth filter; RIFE cannot mount (select the 0.42.0 core and restart)");
            }

            _attempts = int.MaxValue;
            return;
        }

        var runtime = InterpolationHub.Runtime;
        if (!runtime.Ready)
        {
            if (_attempts == 0)
            {
                Log($"runtime not ready: {runtime.Issue ?? "unknown"} ({runtime.Detail})");
            }

            _attempts = int.MaxValue;
            return;
        }

        if (!InterpolationRuntime.IsConfigured)
        {
            if (_attempts == 0)
            {
                Log("runtime was not configured at startup; restart the application to use the selected folder");
            }

            _attempts = int.MaxValue;
            return;
        }

        if (_attempts >= 3)
        {
            _failedPath = path;
            InterpolationHub.LastFailure = "three attach attempts failed";
            InterpolationHub.LastFailurePath = path;
            Log("giving up after 3 attach attempts for this file; toggle the switch to retry");
            return;
        }

        try
        {
            var vpy = InterpolationRuntime.VpyPath(runtime);
            var filter = InterpolationSupport.BuildFilter(vpy);
            if (!_runtimeLogged)
            {
                _runtimeLogged = true;
                Log($"runtime ready: {runtime.Manifest?.Name ?? runtime.Folder} " +
                    $"core={InterpolationHub.ActualCorePath ?? "<unknown>"}");
            }

            _player.Command("vf", "pre", filter);
            _attempts++;
            _attachAt = _clock.Elapsed.TotalSeconds;
            _mountFailureLogged = false;
            InterpolationHub.LastFailure = null;
            InterpolationHub.LastFailurePath = null;
            Log($"attach requested (attempt {_attempts}): {filter}");
        }
        catch (Exception ex)
        {
            _attempts++;
            Log($"attach failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private bool CoreSupports()
    {
        if (_coreSupports is { } known)
        {
            return known;
        }

        _coreSupports = InterpolationSupport.CoreSupportsVapourSynth(Read("option-info/vf"));
        return _coreSupports.Value;
    }

    private void Remove()
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (now - _lastRemoveAt >= 2)
        {
            _player.Command("vf", "remove", "@" + InterpolationSupport.FilterLabel);
            _player.Command("vf", "remove", InterpolationSupport.FilterLabel);
            _lastRemoveAt = now;
            Log("detach requested");
        }
    }

    private void RestoreRuntime()
    {
        InterpolationRuntime.Restore();
    }

    private void LogStatus(string vf, string filters, string path)
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (_lastLogAt > 0 && now - _lastLogAt < 10)
        {
            return;
        }

        var position = ReadDouble("time-pos");
        var evf = Read("estimated-vf-fps");
        var drops = ReadLong("frame-drop-count");
        var window = _lastLogAt > 0 ? now - _lastLogAt : 0;
        var speed = window > 0 && position is not null && _lastLogAt > 0
            && position.Value >= _lastLogPosition
            ? (position.Value - _lastLogPosition) / window
            : (double?)null;
        var dropDelta = drops is not null && _lastDropCount is not null
            ? drops.Value - _lastDropCount.Value
            : (long?)null;

        _lastLogAt = now;
        _lastLogPosition = position ?? 0;
        _lastDropCount = drops;

        Log(string.Format(CultureInfo.InvariantCulture,
            "state=mounted evf={0} speed={1} dropsTotal={2} dropDelta={3} pos={4} " +
            "filtersHasVs={5} vfLen={6} path={7}",
            evf ?? "?",
            speed is null ? "?" : speed.Value.ToString("0.###", CultureInfo.InvariantCulture),
            drops?.ToString(CultureInfo.InvariantCulture) ?? "?",
            dropDelta?.ToString(CultureInfo.InvariantCulture) ?? "?",
            position?.ToString("0.###", CultureInfo.InvariantCulture) ?? "?",
            filters.Contains("vapoursynth", StringComparison.OrdinalIgnoreCase),
            vf.Length,
            path.Length == 0 ? "<none>" : path));
    }

    private string? Read(string name)
    {
        try
        {
            return _player.GetPropertyString(name);
        }
        catch
        {
            return null;
        }
    }

    private double? ReadDouble(string name) =>
        double.TryParse(Read(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private long? ReadLong(string name) =>
        long.TryParse(Read(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static void Log(string message) =>
        AppContext.AppLogger.Info(LogPrefix + " " + message);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            InterpolationHub.Changed -= OnHubChanged;
            Log("controller disposed");
            try
            {
                if (InterpolationSupport.IsMounted(Read("vf")))
                {
                    _player.Command("vf", "remove", "@" + InterpolationSupport.FilterLabel);
                    Log("detached on teardown");
                }
            }
            catch
            {
                // The player may already be destroyed; teardown must not throw.
            }

            RestoreRuntime();
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
            RestoreRuntime();
        }
    }

    private void OnTimerTick(object? sender, object e) => Tick();
}
