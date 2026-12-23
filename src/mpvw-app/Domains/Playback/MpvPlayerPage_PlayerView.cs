using Microsoft.UI.Xaml;
using mpv_winui.Domains.Dlss5;
using mpv_winui.Domains.Interpolation;
using mpv_winui.Infrastructure.Common.Utils;
using System;

namespace mpv_winui.Domains.Playback
{
    public record struct ViewSize(double Width, double Height, double WidthScale, double HidthScale);

    public sealed partial class MpvPlayerPage
    {
        private Action<ViewSize>? _sizeChangedAction;
        private bool _peekVideoRequested;
        private bool _peekVideoAttached;
        private bool _peekVideoSubscribed;
        private InterpolationController? _interpolation;

        internal void UpdatePeekVideoTarget(bool show, bool force = false)
        {
            _peekVideoRequested = show;
            if (!_isPlayerInitialized || AppContext.AppSetting.WindowPiP)
            {
                PlayerControl.SetPeekVideoLive(false);
                return;
            }
            var live = show && _playbackActive && !CurrentMediaIsAudio;
            var panel = PlayerControl.PeekVideoPanel;
            if (!_peekVideoSubscribed)
            {
                panel.SizeChanged += PeekVideo_SizeChanged;
                panel.CompositionScaleChanged += PeekVideo_CompositionScaleChanged;
                _peekVideoSubscribed = true;
            }
            PlayerControl.SetPeekVideoLive(live);
            if (!force && _peekVideoAttached == live) return;
            _peekVideoAttached = live;
            _mediaPlayer.AttachSwapChain(live ? panel : PlayerView);
            if (live) UpdatePeekVideoSize();
            else
            {
                UpdateMainViewSize();
                _mediaPlayer.UpdateSwapChainScale(PlayerView.CompositionScaleX, PlayerView.CompositionScaleY);
            }
        }

        private void PeekVideo_SizeChanged(object sender, SizeChangedEventArgs e) => UpdatePeekVideoSize();
        private void PeekVideo_CompositionScaleChanged(Microsoft.UI.Xaml.Controls.SwapChainPanel sender, object args) => UpdatePeekVideoSize();
        private void UpdatePeekVideoSize()
        {
            if (!_peekVideoAttached || AppContext.AppSetting.WindowPiP || !_isPlayerInitialized) return;
            var panel = PlayerControl.PeekVideoPanel;
            var width = (uint)Math.Max(1, Math.Ceiling(Math.Max(128, panel.ActualWidth) * panel.CompositionScaleX));
            var height = (uint)Math.Max(1, Math.Ceiling(Math.Max(72, panel.ActualHeight) * panel.CompositionScaleY));
            _mediaPlayer.UpdateSize(width, height);
            _mediaPlayer.UpdateSwapChainScale(panel.CompositionScaleX, panel.CompositionScaleY);
        }
        private void SetupPlayerView()
        {
            var size = new ViewSize(PlayerView.ActualWidth, PlayerView.ActualHeight, PlayerView.CompositionScaleX, PlayerView.CompositionScaleY);
            UpdatePlayerViewSize(size);
            _mediaPlayer.AttachSwapChain(PlayerView);

            // Throttle, not debounce: during a drag-resize the panel size
            // changes continuously and the composition swapchain must track it
            // in near-real-time. The old 100ms debounce restarted on every
            // change, so the video only caught up ~100ms after the pointer
            // stopped - which read as "the picture lags the window".
            _sizeChangedAction = DebounceUtil.Throttle<ViewSize>(UpdatePlayerViewSize, TimeSpan.FromMilliseconds(16));
            PlayerView.SizeChanged += PlayerView_SizeChanged;

            _lastCompositionScaleX = PlayerView.CompositionScaleX;
            _lastCompositionScaleY = PlayerView.CompositionScaleY;
            PlayerView.CompositionScaleChanged += PlayerView_CompositionScaleChanged;

            // The DLSS 5 bridge overlay: created here because this is where the
            // panel and the player both exist, and the hub's event is what the
            // settings window's switch acts through. The dispatcher is captured
            // here, on the UI thread, because the preview loop publishes its
            // verdict from a thread-pool thread.
            _dlss5Dispatcher = DispatcherQueue;
            Dlss5PreviewHub.Changed -= SyncDlss5Preview;
            Dlss5PreviewHub.Changed += SyncDlss5Preview;
            Dlss5PreviewHub.RestartRequested -= OnDlss5RestartRequested;
            Dlss5PreviewHub.RestartRequested += OnDlss5RestartRequested;
            SyncDlss5Preview();

            // The RIFE chain is driven by its own controller: the card owns the
            // switch, this page owns the player, and the controller is the only
            // place that knows how the two meet.
            if (_interpolation is null)
            {
                _interpolation = new InterpolationController(_mediaPlayer, DispatcherQueue);
                _interpolation.Start();
            }
        }

        private void TeardownPlayerView()
        {
            if (_peekVideoSubscribed)
            {
                PlayerControl.PeekVideoPanel.SizeChanged -= PeekVideo_SizeChanged;
                PlayerControl.PeekVideoPanel.CompositionScaleChanged -= PeekVideo_CompositionScaleChanged;
                _peekVideoSubscribed = false;
            }
            _sizeChangedAction = null;
            PlayerView.SizeChanged -= PlayerView_SizeChanged;
            PlayerView.CompositionScaleChanged -= PlayerView_CompositionScaleChanged;
            TeardownDlss5Preview();

            _interpolation?.Dispose();
            _interpolation = null;
        }

        // MpvPlayer_SwapChainChanged used to live here: it re-measured the panel
        // and re-attached the swap chain on VoConfigured. That event has not
        // been raised since c49b461 renamed the raise to m_swapChainChangedEvent,
        // so the handler could not run -- and the work it did is native now
        // (222be73: AttachSwapChain records the panel, CompletePendingSwapChainAttach
        // completes it on VIDEO_RECONFIG). Panel size is covered by
        // PlayerView_SizeChanged and PlayerView_CompositionScaleChanged above.
        // Re-wiring it to SwapChainChanged would attach the chain twice.

        private async void PlayerView_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_isPlayerInitialized)
            {
                return;
            }

            var size = new ViewSize(e.NewSize.Width, e.NewSize.Height, PlayerView.CompositionScaleX, PlayerView.CompositionScaleY);
            _sizeChangedAction?.Invoke(size);
        }

        private void UpdatePlayerViewSize(ViewSize size)
        {
            // Ceil, never floor: at fractional DPI (e.g. 175%) the logical
            // width * scale lands a fraction below the physical size (3839.99
            // vs 3840), and flooring leaves a 1px seam on the right edge of
            // fullscreen. The swap chain is clipped by the panel, so a 1px
            // overshoot is invisible while undershoot shows the background.
            var width = (uint)Math.Ceiling(size.Width * size.WidthScale);
            var height = (uint)Math.Ceiling(size.Height * size.HidthScale);
            if (width <= 0)
            {
                width = 1;
            }
            if (height <= 0)
            {
                height = 1;
            }

            // Publish the panel's physical size: the window aspect fit must
            // target the panel (menu row + control row take the rest of the
            // client), not the whole client.
            MainWindow.VideoPanelPhysicalWidth = width;
            MainWindow.VideoPanelPhysicalHeight = height;

            if (!_peekVideoAttached && !AppContext.AppSetting.WindowPiP)
                _mediaPlayer?.UpdateSize(width, height);

            // INFO only in the degenerate case, and that case is the point.
            //
            // `1x1` is what the two clamps above produce when the panel has no
            // measured size, and it is indistinguishable from "everything worked"
            // in every other log line. A player that loads a file and shows
            // nothing looks exactly like a player whose swap chain was sized to a
            // square millimetre, so the one time it happens has to say so.
            if (width <= 1 || height <= 1)
            {
                PlayChain.SurfaceLost(string.Format(
                    "video panel measured {0}x{1} physical (logical {2}x{3}, scale {4}x{5})",
                    width, height, size.Width, size.Height, size.WidthScale, size.HidthScale));
            }
        }

        private double _lastCompositionScaleX;
        private double _lastCompositionScaleY;
        private void PlayerView_CompositionScaleChanged(Microsoft.UI.Xaml.Controls.SwapChainPanel sender, object args)
        {
            if (_lastCompositionScaleX != sender.CompositionScaleX || _lastCompositionScaleY != sender.CompositionScaleY)
            {
                _lastCompositionScaleX = sender.CompositionScaleX;
                _lastCompositionScaleY = sender.CompositionScaleY;

                if (!_peekVideoAttached && !AppContext.AppSetting.WindowPiP)
                    _mediaPlayer?.UpdateSwapChainScale(sender.CompositionScaleX, sender.CompositionScaleY);

                var size = new ViewSize(sender.ActualWidth, sender.ActualHeight, sender.CompositionScaleX, sender.CompositionScaleY);
                _sizeChangedAction?.Invoke(size);
            }
        }
    }
}
