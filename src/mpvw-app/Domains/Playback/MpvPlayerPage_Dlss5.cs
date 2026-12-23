using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Settings;
using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage.Streams;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// The page's half of the DLSS 5 host: it owns the overlay, the host process
    /// and the frame pump for as long as the player exists.
    ///
    /// <para>**Why the page owns it.** The frames come from this player and the
    /// picture goes onto this panel. A controller held anywhere else would outlive
    /// the window it draws into, and the swap chain it covers is re-created on
    /// every page load.</para>
    ///
    /// <para>**Why it starts from the hub rather than from the switch.** The
    /// switch is in the settings window, which may be the only window open. The
    /// hub's change event lets that switch act on a player that already exists,
    /// and letting the loop idle while no file is loaded means the player needs
    /// no additional hook on every load/stop path: the loop checks the same
    /// property the rest of the app does.</para>
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        private Dlss5PreviewController? _dlss5Preview;

        /// <summary>
        /// The page's dispatcher, captured on the UI thread. The hub raises
        /// Changed from whichever thread produced the value, and a background
        /// thread must not read <c>Page.DispatcherQueue</c> to get back here.
        /// </summary>
        private Microsoft.UI.Dispatching.DispatcherQueue? _dlss5Dispatcher;

        /// <summary>
        /// The last DLSS 5 message this page put in the playback InfoBar. The
        /// hub can publish the same state several times (a settings repaint, a
        /// probe landing, the loop's verdict); a state change is the only thing
        /// that should produce a new message, or the user gets the same sentence
        /// every few seconds.
        /// </summary>
        private Dlss5Notice _dlss5Notice;

        private enum Dlss5Notice
        {
            None,
            Starting,
            Verified,
            Failed,
        }

        /// <summary>
        /// A test override: starts the enhancement without the card's button.
        ///
        /// <para>**Why it exists, and why it is an environment variable.** The
        /// card's switch lives in another window and clicking it is a human act;
        /// a run that has to prove the installed player really processes video
        /// needs to get past that click without pretending the click happened.
        /// It is off unless `MPVW_DLSS5_AUTOSTART=1` is set before launch, it
        /// still runs the same probe and the same verification, and it is the
        /// same kind of override `MPVW_DLSS5_HOST_DIR` already provides for where
        /// the payload lives.</para>
        /// </summary>
        private void TryAutoStartDlss5()
        {
            if (_dlss5AutoStartAttempted)
            {
                return;
            }
            _dlss5AutoStartAttempted = true;
            if (Environment.GetEnvironmentVariable("MPVW_DLSS5_AUTOSTART") is not "1")
            {
                return;
            }

            _ = Task.Run(() =>
            {
                var probe = Dlss5HostFolder.Probe(Dlss5PreviewHub.Settings.RuntimeFolder, TimeSpan.FromSeconds(20));
                Dlss5PreviewHub.PublishProbe(probe);
                if (Dlss5BridgeSupport.CanPreview(probe))
                {
                    AppContext.AppLogger.Info("DLSS 5 autostart: probe says the host is usable, starting");
                    _dlss5Dispatcher?.TryEnqueue(() =>
                    {
                        if (!Dlss5PreviewHub.TryBeginPreview(out var blocked))
                        {
                            AppContext.AppLogger.Warn("DLSS 5 autostart refused before host: {0}", blocked.Block);
                        }
                    });
                }
                else
                {
                    AppContext.AppLogger.Warn("DLSS 5 autostart refused: {0}", probe.NgxDetail);
                }
            });
        }

        private static bool _dlss5AutoStartAttempted;

        /// <summary>Starts, stops or reconfigures the enhancement to match the hub.</summary>
        private void SyncDlss5Preview()
        {
            if (!_isPlayerInitialized)
            {
                return;
            }

            TryAutoStartDlss5();

            // The hub raises Changed from whichever thread produced the value:
            // the card's work runs on the UI thread, the loop's verdict does not.
            // Everything below touches page fields and the controller, so the UI
            // thread is the only place it may run.
            if (_dlss5Dispatcher is { HasThreadAccess: false })
            {
                _dlss5Dispatcher.TryEnqueue(SyncDlss5Preview);
                return;
            }

            var probe = Dlss5PreviewHub.Probe;
            var verification = Dlss5PreviewHub.Verification;
            AppContext.AppLogger.Info(
                "DLSS 5 sync: enabled={} canPreview={} state={} backend={} folder={}",
                Dlss5PreviewHub.Enabled, Dlss5BridgeSupport.CanPreview(probe), verification.State,
                Dlss5BridgeSupport.BackendOf(probe), Dlss5HostFolder.Resolve(Dlss5PreviewHub.Settings.RuntimeFolder));
            NotifyDlss5State(verification);

            var wanted = Dlss5PreviewHub.Enabled
                && Dlss5BridgeSupport.CanPreview(probe)
                // A failed verdict is not a reason to start again: the user's
                // next click is the retry, and restarting here would turn the
                // card's own repaint into a duplicate attempt.
                && !verification.IsFailed;
            if (!wanted)
            {
                _dlss5Preview?.Stop();
                return;
            }

            var settings = Dlss5PreviewHub.Settings;
            var backend = Dlss5PreviewHub.DescribeBackend(Dlss5BridgeSupport.BackendOf(probe));

            _dlss5Preview ??= new Dlss5PreviewController(
                Dlss5PreviewImage,
                Dlss5PreviewBadgeText,
                DispatcherQueue,
                GrabPicture,
                ReadMpvPropertyOrNull,
                RunMpvCommand,
                AttachDlss5HdrPreview,
                PresentDlss5HdrFrame,
                HideDlss5HdrPreview,
                GetDlss5HdrTargetSize);

            _dlss5Preview.Failed -= OnDlss5PreviewFailed;
            _dlss5Preview.Failed += OnDlss5PreviewFailed;
            _dlss5Preview.DisplayBegan -= OnDlss5DisplayStarted;
            _dlss5Preview.DisplayBegan += OnDlss5DisplayStarted;
            _dlss5Preview.Start(Dlss5HostFolder.Resolve(settings.RuntimeFolder), settings.FramesPerSecond, backend);
        }

        /// <summary>
        /// Publishes DLSS 5's own transitions through the playback page's single
        /// InfoBar. Start and success are informational and close themselves;
        /// a failure is a warning that stays until the user dismisses it.
        ///
        /// <para>This is the page's existing notification service, not a new
        /// dialog: the same bar already reports a save failure, a refused drop
        /// and a web-media failure. It is non-modal, so a verification running
        /// beside the picture never blocks playback.</para>
        /// </summary>
        private void NotifyDlss5State(Dlss5Verification verification)
        {
            if (_tornDown)
            {
                return;
            }
            var lang = AppContext.AppLang;
            if (Dlss5PreviewHub.Enabled && verification.State == Dlss5VerificationState.InProgress)
            {
                if (_dlss5Notice == Dlss5Notice.Starting)
                {
                    return;
                }
                _dlss5Notice = Dlss5Notice.Starting;
                ShowTransientPlaybackInfoBar(
                    InfoBarSeverity.Informational,
                    lang.ShellDlss5Name,
                    lang.SettingsDlss5VerificationPending,
                    // The gate waits for feature 18 and the end of ReShade's
                    // splash (about 9-12 s on this machine), so the notice has
                    // to outlive the old 6 s and still close itself.
                    TimeSpan.FromSeconds(20));
            }
            else if (Dlss5PreviewHub.Enabled && verification.IsVerified)
            {
                if (_dlss5Preview is not { DisplayStarted: true })
                {
                    // Verification is evidence, not the moment the picture
                    // changes. The success sentence waits for the display
                    // gate, or it would announce a picture nobody can see.
                    return;
                }
                if (_dlss5Notice == Dlss5Notice.Verified)
                {
                    return;
                }
                _dlss5Notice = Dlss5Notice.Verified;
                // Success is deliberately informational, not a green sentence:
                // it says what happened and then leaves the picture alone.
                ShowTransientPlaybackInfoBar(
                    InfoBarSeverity.Informational,
                    lang.ShellDlss5Name,
                    lang.SettingsDlss5VerificationVerified,
                    TimeSpan.FromSeconds(4));
            }
            else if (!Dlss5PreviewHub.Enabled && verification.IsFailed)
            {
                if (_dlss5Notice == Dlss5Notice.Failed)
                {
                    return;
                }
                _dlss5Notice = Dlss5Notice.Failed;
                // The popup carries a translated reason, not the host's raw
                // detail: result codes, feature numbers and DLL paths stay in
                // the log and the settings diagnostics.
                var reason = SettingsPage.DescribeDlss5Failure(verification);
                ShowPlaybackInfoBar(
                    InfoBarSeverity.Warning,
                    lang.ShellDlss5Name,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        lang.SettingsDlss5VerificationFailed,
                        reason));
            }
            else if (!Dlss5PreviewHub.Enabled && !verification.IsFailed)
            {
                // A manual stop, a new file or a fresh visit resets the memory:
                // the next attempt has to say "starting" again.
                _dlss5Notice = Dlss5Notice.None;
            }
        }

        /// <summary>
        /// The SDR writeable bitmap is not allowed to receive a PQ frame. This
        /// panel gets a dedicated R10G10B10A2 / PQ composition swap chain, and
        /// the host's 10-bit bytes are uploaded without a tonemap.
        /// </summary>
        private bool AttachDlss5HdrPreview(int width, int height)
        {
            if (_mediaPlayer is null || width <= 0 || height <= 0)
            {
                return false;
            }
            Dlss5PreviewImage.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            HookHdrTargetSize();
            RefreshHdrTargetSize();
            var attached = _mediaPlayer.AttachDlss5HdrPreview(Dlss5PreviewHdrPanel, (uint)width, (uint)height);
            if (!attached)
            {
                Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            }
            else
            {
                AppContext.AppLogger.Info("DLSS 5 HDR preview: attached native swap chain {}x{}", width, height);
            }
            return attached;
        }

        /// <summary>
        /// Uploads one native HDR10 frame. The buffer is reused at its current
        /// size so a 1080p loop does not create a 8 MB object per frame.
        /// </summary>
        private bool PresentDlss5HdrFrame(byte[] pixels, int width, int height)
        {
            if (_mediaPlayer is null || pixels.Length != width * height * 4)
            {
                return false;
            }
            if (Dlss5PreviewHub.ShowOriginal)
            {
                Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                return true;
            }
            var outputStats = Dlss5BridgeSupport.SampleR10(pixels, width, height);
            if (_hdrOutputLogCounter++ % 60 == 0)
            {
                AppContext.AppLogger.Info(
                    "DLSS 5 HDR output: min={} max={} mean={} nonBlack={}/{}",
                    outputStats.Min, outputStats.Max,
                    outputStats.Mean.ToString("0.00", CultureInfo.InvariantCulture),
                    outputStats.NonBlack, outputStats.Samples);
            }
            if (outputStats.Max == 0)
            {
                // A zero buffer is not a picture. Keep mpv's own frame visible
                // rather than covering it with a black rectangle; a real black
                // scene simply stays black and the session continues.
                Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                AppContext.AppLogger.Warn("DLSS 5 HDR output is a zero buffer; holding the original picture");
                return true;
            }
            var epoch = Interlocked.Read(ref _hdrPresentEpoch);
            var bytes = (uint)pixels.Length;
            if (_hdrFrameBuffer is null || _hdrFrameBuffer.Capacity < bytes)
            {
                _hdrFrameBuffer = new Windows.Storage.Streams.Buffer(bytes);
            }
            using (var stream = _hdrFrameBuffer.AsStream())
            {
                stream.Position = 0;
                stream.Write(pixels, 0, pixels.Length);
            }
            if (Dlss5PreviewHub.ShowOriginal || Interlocked.Read(ref _hdrPresentEpoch) != epoch)
            {
                Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                return true;
            }
            // StopCore() enqueues a Hide(), including on the Start that just
            // attached this surface. Reassert visibility for every enhanced
            // frame; the original/enhanced comparison ends by Present resuming.
            Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
            var presented = _mediaPlayer.PresentDlss5HdrFrame(_hdrFrameBuffer, (uint)width, (uint)height);
            if (!presented)
            {
                // The native final-backbuffer guard (or a transient target
                // failure) refused to present. Keep mpv's picture visible and
                // retry on a later frame instead of failing the host session.
                Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
                if (_hdrNativeHeldLogCounter++ % 60 == 0)
                {
                    AppContext.AppLogger.Warn(
                        "DLSS 5 HDR native present held; keeping the original picture (retry on next frame)");
                }
                return true;
            }
            if (!_hdrPresentLogged)
            {
                _hdrPresentLogged = true;
                AppContext.AppLogger.Info("DLSS 5 HDR preview: first frame presented {}x{}", width, height);
            }
            return presented;
        }

        private void HideDlss5HdrPreview()
        {
            Interlocked.Increment(ref _hdrPresentEpoch);
            Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        }

        private Windows.Storage.Streams.Buffer? _hdrFrameBuffer;
        private bool _hdrPresentLogged;
        private int _hdrOutputLogCounter;
        private long _hdrPresentEpoch;
        private int _hdrNativeHeldLogCounter;
        private bool _hdrTargetHooked;
        private int _hdrTargetWidth;
        private int _hdrTargetHeight;

        private void HookHdrTargetSize()
        {
            if (_hdrTargetHooked)
            {
                return;
            }
            _hdrTargetHooked = true;
            Dlss5PreviewHdrPanel.SizeChanged += (_, _) => RefreshHdrTargetSize();
            Dlss5PreviewHdrPanel.CompositionScaleChanged += (_, _) => RefreshHdrTargetSize();
        }

        private void RefreshHdrTargetSize()
        {
            if (!DispatcherQueue.HasThreadAccess)
            {
                return;
            }
            var width = Dlss5PreviewHdrPanel.ActualWidth * Dlss5PreviewHdrPanel.CompositionScaleX;
            var height = Dlss5PreviewHdrPanel.ActualHeight * Dlss5PreviewHdrPanel.CompositionScaleY;
            if (double.IsFinite(width) && double.IsFinite(height) && width > 0 && height > 0)
            {
                Interlocked.Exchange(ref _hdrTargetWidth,
                    Math.Max(1, (int)Math.Round(width, MidpointRounding.AwayFromZero)));
                Interlocked.Exchange(ref _hdrTargetHeight,
                    Math.Max(1, (int)Math.Round(height, MidpointRounding.AwayFromZero)));
            }
        }

        private (int Width, int Height) GetDlss5HdrTargetSize() =>
            (Volatile.Read(ref _hdrTargetWidth), Volatile.Read(ref _hdrTargetHeight));

        /// <summary>
        /// One presented frame from mpv, in process, at the size the controller
        /// asks for. The buffer is the caller's, so a 1080p loop does not allocate
        /// a frame per pass (or a 4K one); the native side scales what mpv gives it
        /// down to that size and reports the size it landed at.
        /// </summary>
        private bool GrabPicture(IBuffer destination, bool includeSubtitles,
                                 uint targetWidth, uint targetHeight, bool hdr,
                                 out uint width, out uint height, out string error)
        {
            try
            {
                return hdr
                    ? _mediaPlayer.TryGrabHdrPicture(destination, includeSubtitles, targetWidth, targetHeight,
                                                     out width, out height, out error)
                    : _mediaPlayer.TryGrabPicture(destination, includeSubtitles, targetWidth, targetHeight,
                                                  out width, out height, out error);
            }
            catch (Exception ex)
            {
                width = 0;
                height = 0;
                error = ex.Message;
                AppContext.AppLogger.Warn(ex, "DLSS 5 frame grab threw");
                return false;
            }
        }

        /// <summary>
        /// One mpv command, for the controller's own video-chain handling (it
        /// takes the player's upscaler and RTX HDR out for the session and puts
        /// them back). Tolerant by construction: a player that is going away is
        /// not a reason to throw out of a background loop.
        /// </summary>
        private bool RunMpvCommand(string[] args)
        {
            try
            {
                _mediaPlayer.Command(args);
                return true;
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn(ex, "DLSS 5 could not run {0}", string.Join(' ', args));
                return false;
            }
        }

        /// <summary>
        /// The controller raises this from its process loop when the first
        /// enhanced frame covers the panel. Hop back to the page's dispatcher
        /// before touching the InfoBar, then let the normal state machine
        /// publish the success sentence once.
        /// </summary>
        private void OnDlss5DisplayStarted()
        {
            // The controller raises this from its process loop. A page that is
            // not loaded has no dispatcher yet; dropping the event is correct
            // because the next Start will run its own gate and notice.
            if (_dlss5Dispatcher is not { } dispatcher)
            {
                return;
            }
            if (!dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(() => NotifyDlss5State(Dlss5PreviewHub.Verification));
                return;
            }
            NotifyDlss5State(Dlss5PreviewHub.Verification);
        }

        /// <summary>
        /// An enhancement that stopped itself turns the switch off, so the card and
        /// the overlay cannot disagree: the card would otherwise keep saying "on"
        /// while nothing is being drawn.
        /// </summary>
        private void OnDlss5PreviewFailed(Dlss5Verification verification)
        {
            AppContext.AppLogger.Warn("DLSS 5 enhancement fell back to mpv's own picture: {0}", verification.Detail);
            Dlss5PreviewHub.Enabled = false;
            _dlss5Preview?.Stop();
            // The hub's Changed event normally reaches SyncDlss5Preview, but the
            // failure is the one message the user must not miss: publish it here
            // too, and the notice state makes the second call a no-op.
            if (_dlss5Dispatcher is { HasThreadAccess: false } dispatcher)
            {
                dispatcher.TryEnqueue(() => NotifyDlss5State(verification));
            }
            else
            {
                NotifyDlss5State(verification);
            }
        }

        /// <summary>The property read the controller is given, tolerant by construction.</summary>
        private string? ReadMpvPropertyOrNull(string name)
        {
            try
            {
                return _mediaPlayer.TryGetPropertyString(name, out var value) ? value : null;
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn(ex, "DLSS 5 could not read {0}", name);
                return null;
            }
        }

        /// <summary>
        /// The media gate's player-side read. It uses the path rather than
        /// idle-active (which flickers around pause), the current video output
        /// params rather than a stale width/height, and the selected video
        /// track list rather than "a video-params object exists".
        /// </summary>
        private Dlss5MediaDecision ProbeDlss5Media()
        {
            try
            {
                if (_mediaPlayer is null)
                {
                    return Dlss5MediaDecision.Blocked(Dlss5MediaBlock.PlayerMissing);
                }

                var path = _mediaPlayer.GetCurrentPath();
                var videoParams = ReadMpvPropertyOrNull("video-params");
                var albumArt = ReadBoolProperty("current-tracks/video/albumart");
                var image = ReadBoolProperty("current-tracks/video/image");
                var tracks = _mediaPlayer.GetVideoTracks()
                    .Select(track => new Dlss5MediaTrack(
                        track.Selected, track.Codec, track.DemuxW, track.DemuxH, track.DemuxFps))
                    .ToList();

                return Dlss5MediaGate.Evaluate(
                    new Dlss5MediaFacts(path, videoParams, albumArt, image, tracks));
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn(ex, "DLSS 5 media probe failed");
                return Dlss5MediaDecision.Blocked(Dlss5MediaBlock.ProbeFailed);
            }
        }

        private bool? ReadBoolProperty(string name)
        {
            var value = ReadMpvPropertyOrNull(name);
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return value.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value == "1";
        }

        private void TeardownDlss5Preview()
        {
            Dlss5PreviewHub.Changed -= SyncDlss5Preview;
            Dlss5PreviewHub.RestartRequested -= OnDlss5RestartRequested;
            if (_dlss5Preview is { } preview)
            {
                preview.DisplayBegan -= OnDlss5DisplayStarted;
                preview.Failed -= OnDlss5PreviewFailed;
                preview.Dispose();
            }
            _dlss5Preview = null;
        }

        private void OnDlss5RestartRequested()
        {
            if (_dlss5Dispatcher is { HasThreadAccess: false } dispatcher)
            {
                dispatcher.TryEnqueue(OnDlss5RestartRequested);
                return;
            }
            _dlss5Preview?.Restart();
        }
    }
}
