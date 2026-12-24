using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// Quick-control panel lifecycle (open / language refresh). The section
    /// builders live in the QuickControlPanel.* partials; this file only
    /// wires the host and composes the tab shell.
    /// </summary>
    public sealed partial class PlayerControl
    {
        internal bool QuickPanelOpen => _controlPanelPopup is not null;
        private readonly PlaybackEnhancements _effects = new();
        internal void EndPanelFile()
        {
            // Drop the compare hold before the panel unloads: a new file must
            // never receive the previous file's saved filter chain.
            _controlPanelPanel?.ForgetCompareForFileChange();
            _effects.EndFile(_mediaPlayer);
        }
        private Popup? _controlPanelPopup;
        private QuickControlPanel? _controlPanelPanel;
        private Border? _controlPanelShell;
        private Border? _quickDismiss;
        private XamlRoot? _controlPanelRoot;
        private double _controlPanelX;
        private double _controlPanelY;
        internal Func<ControlDescriptor<double>>? SongLyricOffsetField { get; set; }

        internal Action? BeforeQuickPanelOpen { get; set; }
        // The PlayerControl host spans the entire viewport in fullscreen.
        // Reserve only the bottom gradient, including while the bar auto-hides.
        internal double QueueBottomInset => _overlayMode && double.IsFinite(ControlPanelGradient.Height)
            ? ControlPanelGradient.Height : 0;
        private bool _panelMoved;
        private const double PanelWidth = 348;
        private const double DialogPadding = 12;
        private const double DialogMargin = 8;
        // The page content gets one fixed height for every category. The
        // surrounding dialog adds padding/border; 506 measures to the ~540
        // outer height the compact panel was reviewed at. A short window still
        // shrinks this, with the page scroll taking the difference.
        private const double PanelPreferredContentHeight = 506;
        // Preserve a full effect row plus the fixed chrome when space is tight.
        private const double PanelMinContentHeight = 194;
        private const double PanelChromeAllowance = 2 * DialogPadding + 2;
        private const double PopupGap = 8;

        private void RefreshOpenControlPanel()
        {
            if (_controlPanelPanel is { } panel)
            {
                BuildControlPanel(panel);
            }
        }

        /// <summary>Opens the quick panel on one existing page, or selects it
        /// when the panel is already open. The caller passes the same localized
        /// caption the page builder uses; no page is added for the menu item.</summary>
        internal void OpenQuickPanelPage(string caption)
        {
            // Filters and enhancements live only in the video panel. Opening
            // the audio panel instead would leave the user on an unrelated tab.
            if (_audioOnly)
            {
                return;
            }

            if (_controlPanelPopup is null)
            {
                ToggleQuickPanel();
            }

            _controlPanelPanel?.SelectPage(caption);
        }

        /// <summary>Opens the quick-control popup, or closes it when already open.</summary>
        internal void ToggleQuickPanel()
        {
            if (_controlPanelPopup is not null)
            {
                DismissQuickControls();
                return;
            }
            if (XamlRoot is not { } root) return;
            BeforeQuickPanelOpen?.Invoke();
            _panelMoved = false;
            var panel = new QuickControlPanel { IsTabStop = true };
            var shell = new Border
            {
                Child = panel,
                Padding = new Thickness(DialogPadding),
                CornerRadius = new CornerRadius(10),
                Shadow = new Microsoft.UI.Xaml.Media.ThemeShadow(),
                BorderThickness = new Thickness(1),
                Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AcrylicInAppFillColorDefaultBrush"],
                BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            };
            // WinUI keeps the light-dismiss layer created at open time. Own the
            // hit surface so changing pin state never tears down a live page.
            var dismiss = new Border
            {
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
            };
            dismiss.PointerPressed += (_, args) =>
            {
                args.Handled = true;
                DismissQuickControls();
            };
            var surface = new Canvas();
            surface.Children.Add(dismiss);
            surface.Children.Add(shell);
            var popup = new Popup
            {
                XamlRoot = root,
                ShouldConstrainToRootBounds = true,
                Child = surface,
                IsLightDismissEnabled = false,
            };
            AutomationProperties.SetAutomationId(shell, "PlaybackControlDialog");

            BuildControlPanel(panel);
            _controlPanelPopup = popup;
            _controlPanelPanel = panel;
            _quickDismiss = dismiss;
            _controlPanelShell = shell;
            _controlPanelRoot = root;
            panel.DragMoved += (dx, dy) =>
            {
                _panelMoved = true;
                _controlPanelX += dx;
                _controlPanelY += dy;
                PositionQuickPanel(root);
            };
            panel.ResetPositionRequested += () =>
            {
                _panelMoved = false;
                PositionQuickPanel(root);
            };
            panel.PinChanged += pinned => dismiss.Visibility = pinned ? Visibility.Collapsed : Visibility.Visible;
            popup.Closed += (_, _) =>
            {
                if (_controlPanelPopup == popup) DismissQuickControls();
            };
            PositionQuickPanel(root);
            root.Changed += OnControlPanelRootChanged;
            root.Content.KeyDown += QuickRootKeyDown;
            popup.IsOpen = true;
            panel.Focus(FocusState.Programmatic);
        }

        private void OnLanguageChanged()
        {
            if (_controlPanelPopup is not null)
            {
                RefreshOpenControlPanel();
            }
        }

        private void ControlPanelButton_Click(object sender, RoutedEventArgs e) => ToggleQuickPanel();

        internal void DismissQuickControls() => CloseQuickPanel(restoreFocus: true);

        internal void CloseQuickPanel(bool restoreFocus)
        {
            var popup = _controlPanelPopup;
            if (popup is null) return;
            if (_controlPanelRoot is { } root)
            {
                root.Changed -= OnControlPanelRootChanged;
                root.Content.KeyDown -= QuickRootKeyDown;
            }
            _controlPanelPopup = null;
            _controlPanelPanel = null;
            _controlPanelShell = null;
            _quickDismiss = null;
            _controlPanelRoot = null;
            popup.IsOpen = false;
            if (restoreFocus && IsPlaylistPanelFocusEntryUsable(ControlPanelButton))
                ControlPanelButton.Focus(FocusState.Programmatic);
            else if (restoreFocus && IsPlaylistPanelFocusEntryUsable(MoreButton))
                MoreButton.Focus(FocusState.Programmatic);
        }

        private void QuickRootKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
        {
            if (args.Key != Windows.System.VirtualKey.Escape || !QuickPanelOpen) return;
            DismissQuickControls();
            args.Handled = true;
        }

        private void OnControlPanelRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) =>
            PositionQuickPanel(sender);

        private void PositionQuickPanel(XamlRoot root)
        {
            if (_controlPanelPanel is not { } panel || _controlPanelPopup?.Child is not Canvas surface
                || _controlPanelShell is not { } shell || _quickDismiss is not { } dismiss) return;
            // Keep the title and the window buttons in separate hit areas.
            var top = _fullScreenActive ? DialogMargin : 36;
            var usable = root.Size.Height - PanelChromeAllowance - DialogMargin - top;
            var inset = Math.Min(_overlayMode ? QueueBottomInset : ActualHeight, Math.Max(0, usable - PanelMinContentHeight));
            panel.Height = Math.Clamp(usable - inset, 0, PanelPreferredContentHeight);
            panel.Width = Math.Clamp(root.Size.Width - PanelChromeAllowance - 2 * DialogMargin, 0, PanelWidth);
            var right = Math.Max(DialogMargin, root.Size.Width - panel.Width - PanelChromeAllowance - DialogMargin);
            var bottom = Math.Max(top, root.Size.Height - panel.Height - PanelChromeAllowance - DialogMargin - inset);
            _controlPanelX = _panelMoved ? Math.Clamp(_controlPanelX, DialogMargin, right) : right;
            _controlPanelY = _panelMoved ? Math.Clamp(_controlPanelY, top, bottom) : bottom;
            surface.Width = dismiss.Width = root.Size.Width;
            surface.Height = root.Size.Height;
            Canvas.SetTop(dismiss, top - DialogMargin);
            dismiss.Height = Math.Max(0, surface.Height - inset - top + DialogMargin);
            Canvas.SetLeft(shell, _controlPanelX);
            Canvas.SetTop(shell, _controlPanelY);
        }

        /// <summary>Shows the track selector above its anchor.</summary>
        private void OpenTrackSelector(FrameworkElement anchor)
        {
            TrackSelectionPopup.PlacementTarget = anchor;
            TrackSelectionPopup.DesiredPlacement = PlacementFor(anchor, TrackSelectorWidth);
            TrackSelectionPopup.HorizontalOffset = 0;
            TrackSelectionPopup.VerticalOffset = -PopupGap;
            TrackSelectionPopup.IsOpen = true;
        }

        /// <summary>Size cap of the track selector, matching its XAML MaxWidth.</summary>
        private const double TrackSelectorWidth = 560;

        /// <summary>
        /// Picks the horizontal placement that keeps a popup on the display.
        ///
        /// <c>Top</c> centres the popup on its button, which is the house style.
        /// But these popups are deliberately <b>not</b> constrained to the window
        /// (that is the whole point of ShouldConstrainToRootBounds), so nothing
        /// pulls one back when centring it would run it off the edge of the
        /// screen -- the framework only constrains what it owns. When the centred
        /// box would not fit, the popup's edge is aligned to the button's edge
        /// instead: still directly above the button, just not centred on it.
        /// That is a bend, not a fallback -- it keeps every pixel on screen.
        ///
        /// The work area is read from the window's own DisplayArea, so a
        /// multi-monitor setup with different sizes is handled per window, and
        /// the taskbar is excluded because WorkArea is not Bounds.
        /// </summary>
        private static PopupPlacementMode PlacementFor(FrameworkElement anchor, double popupWidth)
        {
            if (anchor.XamlRoot?.Content is not UIElement root)
            {
                return PopupPlacementMode.Top;
            }
            if (App.Window?.AppWindow is not { } appWindow)
            {
                return PopupPlacementMode.Top;
            }

            // Physical pixels in, device-independent pixels out: the layout works
            // in DIPs and the display is described in raw pixels.
            var scale = anchor.XamlRoot.RasterizationScale;
            if (scale <= 0)
            {
                scale = 1;
            }

            var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest);
            if (area is null)
            {
                return PopupPlacementMode.Top;
            }

            // The usable strip, expressed relative to the window's own origin so
            // it can be compared with a point measured inside the XamlRoot.
            var work = area.WorkArea;
            var usableLeft = (work.X - appWindow.Position.X) / scale;
            var usableRight = (work.X + work.Width - appWindow.Position.X) / scale;

            var anchorLeft = anchor
                .TransformToVisual(root)
                .TransformPoint(new Windows.Foundation.Point(0, 0)).X;
            var centred = anchorLeft + ((anchor.ActualWidth - popupWidth) / 2);

            if (centred < usableLeft)
            {
                return PopupPlacementMode.TopEdgeAlignedLeft;
            }
            if (centred + popupWidth > usableRight)
            {
                return PopupPlacementMode.TopEdgeAlignedRight;
            }
            return PopupPlacementMode.Top;
        }

        private void BuildControlPanel(QuickControlPanel panel)
        {
            panel.MediaPlayer = _mediaPlayer;
            panel.Effects = _effects;
            var lang = AppContext.AppLang;

            // The shell owns the header, tab strip, one scroll area and footer.
            // This method only names the pages and hands the same design system
            // to both media modes; no page gets its own scroller or close row.
            var pages = new List<QuickControlPanelPage>();
            if (_audioOnly)
            {
                pages.Add(new(lang.SettingsCategoryPlayback, "\uF608", panel.BuildMusicPlay));
                pages.Add(new(lang.PanelQuality, "\uEB30", panel.BuildMusicQuality));
                pages.Add(new(lang.PanelEqualizer, "\uF407", panel.BuildMusicEqualizer));
                if (SongLyricOffsetField is { } lyricOffset)
                {
                    pages.Add(new(lang.PanelLyrics, "\uF6EC", root => QuickControlPanel.BuildLyricsOffset(root, lyricOffset())));
                }

                var audioTracks = _mediaPlayer?.GetAudioTracks() ?? [];
                if (ControlBarButtonPolicy.ShowsAudioTrackEntry(
                    ControlBarMediaKind.Audio,
                    audioTracks.Count))
                {
                    pages.Add(new(lang.ControlBarIconTracks, "\uE8D6", root => panel.BuildMusicTracks(root, audioTracks)));
                }
            }
            else
            {
                pages.Add(new(lang.SettingsCategoryVideo, "\uF84D", panel.BuildVideo));
                pages.Add(new(lang.QuickEffects, "\uE7FC", panel.BuildEnhancement));
                pages.Add(new(lang.ShortcutSectionFilters, "\uE71C", panel.BuildFilters));
                pages.Add(new(lang.SettingsCategoryAudio, "\uF472", panel.BuildAudio));
                pages.Add(new(lang.SettingsCategorySubtitles, "\uEBCD", panel.BuildSubtitles));
            }

            panel.PlaybackDefaultsRequested -= OnPanelPlaybackDefaultsRequested;
            panel.PlaybackDefaultsRequested += OnPanelPlaybackDefaultsRequested;
            panel.CloseRequested -= DismissQuickControls;
            panel.CloseRequested += DismissQuickControls;
            panel.Dlss5SettingsRequested -= OnPanelDlss5SettingsRequested;
            panel.Dlss5SettingsRequested += OnPanelDlss5SettingsRequested;
            panel.FilterShadersSettingsRequested -= OnPanelFilterShadersRequested;
            panel.FilterShadersSettingsRequested += OnPanelFilterShadersRequested;
            panel.SetPages(pages);
        }

        private void OnPanelPlaybackDefaultsRequested()
        {
            DismissQuickControls();
            (App.Window as MainWindow)?.OpenSettingWindow(showPlaybackDefaults: true);
        }

        private void OnPanelDlss5SettingsRequested()
        {
            DismissQuickControls();
            (App.Window as MainWindow)?.OpenSettingWindow(showDlss5Detail: true);
        }

        private void OnPanelFilterShadersRequested()
        {
            DismissQuickControls();
            (App.Window as MainWindow)?.OpenSettingWindow(showFilterShaders: true);
        }

    }
}
