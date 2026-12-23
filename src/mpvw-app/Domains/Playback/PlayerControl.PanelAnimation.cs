using Microsoft.UI.Xaml;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using mpv_winrt;
using mpv_winui.Infrastructure.Common.View;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Domains.Settings.Controls;
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using Windows.Foundation;
using Windows.UI;
namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// Overlay mode plus the gradient panel show/hide animation state machine.
    /// </summary>
    public sealed partial class PlayerControl
    {
            public bool IsVisible()
            {
                return _controlPanelIsVisible;
            }
    
            public void ShowControlPanel()
            {
                _hideDelayTimer.Stop();
                if (_overlayMode)
                {
                    // A hidden bar, an in-flight conceal, or a mismatched tree
                    // (visible flag set while the grid is collapsed) all need a
                    // real reveal. Never restart a reveal that is already showing.
                    var needsReveal = !_controlPanelIsVisible
                        || _panelAnimation.IsHiding
                        || ControlPanelGrid.Visibility != Visibility.Visible;
                    if (needsReveal && !_panelAnimation.IsShowing)
                    {
                        StartPanelAnimation(true);
                        OnPanelVisibleChanged?.Invoke(false);
                    }
                    return;
                }
    
                // Windowed playback is opaque chrome and never auto-hides. If an
                // interrupted overlay transition left the flag or the tree in a
                // different state, repair both rather than accepting the flag.
                var needsWindowedReveal = !_controlPanelIsVisible
                    || _panelAnimation.IsHiding
                    || ControlPanelGrid.Visibility != Visibility.Visible;
                if (needsWindowedReveal && !_panelAnimation.IsShowing)
                {
                    StopPanelAnimations();
                    ControlPanelGradient.Visibility = Visibility.Visible;
                    ControlPanelGrid.Visibility = Visibility.Visible;
                    _controlPanelIsVisible = true;
                    StartPanelAnimation(true);
                }
    
                OnPanelVisibleChanged?.Invoke(false);
            }
    
            public void HideControlPanel()
            {
                if (!_overlayMode)
                {
                    // Overlay mode is the only mode that hides the bar.
                    //
                    // Outside it the bar is part of the page, not something floating
                    // over the picture: it has its own surface and the video is laid
                    // out around it. Hiding it on a click deleted a piece of the
                    // window's chrome - reported as the status bar vanishing when the
                    // user clicks, when that should happen only while the bar has been
                    // switched to transparent by its function key. An opaque bar stays.
                    return;
                }

                if (IsBarPopupOpen())
                {
                    // Pointer events over a flyout or popup land in its own tree,
                    // not on RootGrid. Retracting underneath an open surface
                    // would close the thing the user is still using.
                    return;
                }

                // Debounce: a transient exit (pointer on the mask edge) must not
                // start and restart the retract animation repeatedly.
                _hideDelayTimer.Tick -= HideDelayTimer_Tick;
                _hideDelayTimer.Tick += HideDelayTimer_Tick;
                _hideDelayTimer.Start();
            }

    
            public void SetOverlayMode(bool overlay)
            {
                if (_overlayMode == overlay)
                {
                    return;
                }
                _overlayMode = overlay;
                _hideDelayTimer.Stop();
                _overlayIdleTimer.Stop();
                // Leaving/entering overlay changes who owns visibility. Retire
                // the old generation synchronously so a late conceal cannot
                // collapse the windowed bar (or a PiP host) after this point.
                StopPanelAnimations();
    
                if (overlay)
                {
                    _lastOverlayActivity = new(double.NaN, double.NaN);
                    // Fullscreen mask: the gradient shell extends above the bar so
                    // the video fades into the controls, matching the mpv-lazy /
                    // ModernX bottom fade (120px, ~90% black at the base).
                    ControlPanelGradient.Height = 120;
                    // PiP-style overlay: no solid panel box, only the gradient
                    // fade. The dark element theme keeps glyphs white so they
                    // stay readable on the gradient without a visible border.
                    ControlPanelGrid.Background = null;
                    ControlPanelGrid.RequestedTheme = ElementTheme.Dark;
                    ApplyBarBackground();
                    ControlPanelGradient.Opacity = 1;
                    ControlPanelGradient.Visibility = Visibility.Visible;
                    ApplyTransportRestOpacity();
                    TranslateVertical.Y = 0;
                    ControlPanelGrid.Visibility = Visibility.Visible;
                    _controlPanelIsVisible = true;
                    ShowControlPanel();
                    RestartOverlayIdleTimer();
                }
                else
                {
                    _lastOverlayActivity = new(double.NaN, double.NaN);
                    // Windowed mode: the shell hugs the bar content (Auto) so no
                    // extra background strip remains between the video and the
                    // controls.
                    ControlPanelGradient.Height = double.NaN;
                    ApplyBarBackground();
                    ControlPanelGradient.Opacity = 1;
                    ControlPanelGradient.Visibility = Visibility.Visible;
                    ControlPanelGrid.Background = null;
                    ControlPanelGrid.RequestedTheme = ElementTheme.Default;
                    ApplyTransportRestOpacity();
                    TranslateVertical.Y = 0;
                    ControlPanelGrid.Visibility = Visibility.Visible;
                    _controlPanelIsVisible = true;
                    ShowControlPanel();
                }
            }
    
            /// <summary>
            /// Activity-based overlay bar: any pointer movement over the player
            /// (video, mask or bar) expands the bar and restarts the idle timer;
            /// when the mouse stops moving, the bar retracts.
            /// </summary>
            private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
            {
                if (!_overlayMode)
                {
                    return;
                }
    
                NotifyOverlayPointerActivity(e.GetCurrentPoint(RootGrid).Position);
            }
    
            /// <summary>Called on pointer activity from the video area as well.</summary>
            public void NotifyOverlayPointerActivity(Point position)
            {
                if (!_overlayMode)
                {
                    return;
                }
    
                // While the bar is up, ignore sub-threshold jitter: it used to
                // restart the idle timer repeatedly, so the bar stayed visible for
                // many seconds after the mouse actually stopped moving. Once the
                // bar is hiding or down, the first movement in either direction
                // is a wake gesture and must not be swallowed by that threshold.
                var asleep = !_controlPanelIsVisible
                    || _panelAnimation.IsHiding
                    || ControlPanelGrid.Visibility != Visibility.Visible;
                if (!asleep
                    && !double.IsNaN(_lastOverlayActivity.X)
                    && Math.Abs(position.X - _lastOverlayActivity.X) < OverlayMoveThreshold
                    && Math.Abs(position.Y - _lastOverlayActivity.Y) < OverlayMoveThreshold)
                {
                    return;
                }
    
                _lastOverlayActivity = position;
                ShowControlPanel();
                RestartOverlayIdleTimer();
            }
    
            private void RestartOverlayIdleTimer()
            {
                _overlayIdleTimer.Stop();
                if (!_barProfile.Options.AutoHide) return;
                _overlayIdleTimer.Interval = TimeSpan.FromMilliseconds(_barProfile.Options.DelayMs);
                _overlayIdleTimer.Start();
            }

            private bool IsBarPopupOpen()
            {
                return _volumeFlyoutOpen
                    || _controlPanelPopup is not null
                    || TrackSelectionPopup.IsOpen
                    || PlaybackRateFlyout.IsOpen
                    || EqualizerFlyout.IsOpen
                    || DelayFlyout.IsOpen
                    || ZoomSelectionFlyout.IsOpen
                    || MoreFlyout.IsOpen;
            }
    
            private void OverlayIdleTimer_Tick(object? sender, object e)
            {
                _overlayIdleTimer.Stop();
                if (_overlayMode && _barProfile.Options.AutoHide && (_controlPanelIsVisible || _panelAnimation.IsAnimating))
                {
                    if (IsBarPopupOpen())
                    {
                        // The idle wait restarts when the surface closes or the
                        // pointer returns; it must not expire behind the popup.
                        RestartOverlayIdleTimer();
                        return;
                    }

                    StartPanelAnimation(false);
                    OnPanelVisibleChanged?.Invoke(true);
                }
            }
    
            private void HideDelayTimer_Tick(object? sender, object e)
            {
                _hideDelayTimer.Stop();
                if (_overlayMode && _barProfile.Options.AutoHide && (_controlPanelIsVisible || _panelAnimation.IsAnimating))
                {
                    if (IsBarPopupOpen())
                    {
                        RestartOverlayIdleTimer();
                        return;
                    }

                    StartPanelAnimation(false);
                    OnPanelVisibleChanged?.Invoke(true);
                }
            }
    
            // While a slider owns focus its arrow keys are the slider's own input;
            // the keyboard hook (input-forwarding partial) checks UiFocusInSlider to
            // avoid forwarding them to mpv as well (double seek).
    
    }
}
