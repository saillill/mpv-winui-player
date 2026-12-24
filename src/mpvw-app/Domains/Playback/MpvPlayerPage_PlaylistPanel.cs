using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using mpv_winui.Infrastructure.Motion;
using System;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private bool _playlistPanelOpen;
        private Control? _playlistPanelTrigger;
        private UIElement? _queueKeyRoot;

        /// <summary>Owns the auto-close of a transient playback message.</summary>
        private DispatcherTimer? _playbackInfoBarTimer;

        /// <summary>Bumped on every message, so an old timer cannot close a newer one.</summary>
        private int _playbackInfoBarGeneration;

        internal void TogglePlaylistPanel(Control? trigger = null)
        {
            if (_playlistPanelOpen)
            {
                ClosePlaylistPanel();
                return;
            }

            PlayerControl.CloseQuickPanel(restoreFocus: false);
            ApplyPlaylistPanelStrings();
            _playlistPanelOpen = true;
            _playlistPanelTrigger = trigger;
            // Fullscreen transitions can move focus from the list to shell chrome.
            _queueKeyRoot = ContentHost.XamlRoot.Content;
            _queueKeyRoot.KeyDown += PlaylistPanel_KeyDown;
            if (App.Window is MainWindow window) window.QueueSpaceChanged += RefreshQueueMode;
            RefreshQueueMode();
            PlaylistPanelSurface.Visibility = Visibility.Visible;
            MotionBehaviors.SettleFrom(PlaylistPanelSurface, (float)PlaylistPanelSurface.Width);
            RefreshQueueChrome();
            _lastPanelItemId = -1;
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, SelectCurrentPlayListItem);
            PlaylistPanelCloseButton.Focus(FocusState.Programmatic);
        }

        private void PlaylistHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_playlistPanelOpen)
            {
                ArrangePlaylistPanel(e.NewSize.Width);
            }
        }

        private void QueueDismissLayer_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            e.Handled = true;
            ClosePlaylistPanel();
        }

        private void QueueModeButton_Click(object sender, RoutedEventArgs e)
        {
            var preferWide = !AppContext.AppSetting.WidenForQueue;
            AppContext.AppSetting.WidenForQueue = preferWide;
            RefreshQueueMode();
            QueueModeButton.Focus(FocusState.Programmatic);
        }

        private void RefreshQueueMode()
        {
            if (!_playlistPanelOpen || ContentHost.XamlRoot is not { } root) return;
            if (App.Window is MainWindow window)
            {
                var dip = (double)Application.Current.Resources["MpvPlaylistPanelWidth"];
                window.SetQueueWidth(AppContext.AppSetting.WidenForQueue
                    ? (int)Math.Round(dip * root.RasterizationScale) : 0);
            }
            ArrangePlaylistPanel(ContentHost.ActualWidth);
        }

        private void ArrangePlaylistPanel(double availableWidth)
        {
            var panelWidth = (double)Application.Current.Resources["MpvPlaylistPanelWidth"];
            var extra = App.Window is MainWindow window
                && window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored }
                ? window.QueueExtraPixels : 0;
            var wide = extra > 0 && AppContext.AppSetting.WidenForQueue;
            var inset = Math.Min(PlayerControl.QueueBottomInset, Math.Max(0, ContentHost.ActualHeight - 64));
            var height = ContentHost.ActualHeight - inset;
            var compact = height < 128;
            var spanMenu = height < 64 && MenuRow.ActualHeight > 0;
            var gap = wide ? 0 : compact ? 6 : 12;
            var column = wide ? extra / ContentHost.XamlRoot.RasterizationScale : 0;
            if (QueueColumn.Width.Value != column)
            {
                QueueColumn.Width = new GridLength(column);
                if (App.Window is MainWindow host) host.SetQueueColumn(column);
            }
            PlaylistPanelSurface.Width = wide ? column
                : Math.Min(panelWidth, Math.Max(0, availableWidth - 2 * gap));
            PlaylistPanelSurface.Margin = new Thickness(0, gap, gap, gap + inset);

            // At the height floor put the actions beside the rows. The card
            // can use the menu strip but never takes height from the image.
            Grid.SetRow(PlaylistPanelSurface, spanMenu ? 0 : 1);
            Grid.SetRowSpan(PlaylistPanelSurface, spanMenu ? 2 : 1);
            Grid.SetColumn(QueueHeader, compact ? 1 : 0);
            Grid.SetRowSpan(QueueHeader, compact ? 2 : 1);
            QueueHeader.Width = compact ? 88 : double.NaN;
            QueueHeader.Padding = new Thickness(compact ? 0 : 16, 0, 8, 0);
            PlaylistPanelTitle.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            PlaylistPanelCard.CornerRadius = new CornerRadius(wide ? 0 : 10);
            PlaylistPanelCard.Translation = new System.Numerics.Vector3(0, 0, wide ? 0 : 24);
            QueueDismissLayer.Margin = new Thickness(0, 0, 0, inset);
            QueueDismissLayer.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
            UpdateQueueModeLabel(wide);
        }

        private void UpdateQueueModeLabel(bool wide)
        {
            var lang = AppContext.AppLang;
            var preferred = AppContext.AppSetting.WidenForQueue;
            var label = preferred ? lang.QueueFloat : lang.QueueWiden;
            QueueModeIcon.Glyph = preferred ? "\uE89E" : "\uE89F";
            AutomationProperties.SetName(QueueModeButton, label);
            ToolTipService.SetToolTip(QueueModeButton, preferred && !wide ? lang.QueueNoRoom + "\n" + label : label);
        }

        private void PlaylistPanel_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                ClosePlaylistPanel();
            }
        }

        private void PlaylistPanelCloseButton_Click(object sender, RoutedEventArgs e) =>
            ClosePlaylistPanel();

        private void ClosePlaylistPanel(bool restoreFocus = true)
        {
            var trigger = _playlistPanelTrigger;
            _playlistPanelTrigger = null;
            if (_queueKeyRoot is not null) _queueKeyRoot.KeyDown -= PlaylistPanel_KeyDown;
            _queueKeyRoot = null;
            _playlistPanelOpen = false;
            PlaylistPanelSurface.Visibility = Visibility.Collapsed;
            QueueColumn.Width = new GridLength(0);
            QueueDismissLayer.Visibility = Visibility.Collapsed;
            if (App.Window is MainWindow window)
            {
                window.QueueSpaceChanged -= RefreshQueueMode;
                window.SetQueueColumn(0);
                window.RestoreQueueWidth();
            }
            if (restoreFocus && PlayerControl.QueueBottomInset > 0) PlayerControl.ShowControlPanel();
            PlayerControl.RestorePlaylistPanelFocus(trigger, restoreFocus);
        }

        /// <summary>
        /// One playback-level message, replacing whatever was showing.
        ///
        /// One InfoBar instance in the page rather than one per kind of message:
        /// these are all "something you just did did not fully work", they never
        /// need answering, and the newest is the only one worth reading. The
        /// caller supplies severity, title and body so the wording stays at the
        /// call site that knows what happened.
        /// </summary>
        private void ShowPlaybackInfoBar(InfoBarSeverity severity, string title, string message)
        {
            _playbackInfoBarGeneration++;
            _playbackInfoBarTimer?.Stop();
            _playbackInfoBarTimer = null;

            PlaybackInfoBar.Severity = severity;

            PlaybackInfoBar.Title = title;

            PlaybackInfoBar.Message = message;

            PlaybackInfoBar.IsOpen = true;
        }

        /// <summary>
        /// The same bar, for a message that is only true for a moment: "DLSS 5
        /// is starting", "the first frame verified". It closes itself after
        /// <paramref name="duration"/>, and the generation token is what keeps a
        /// later failure from being closed by an earlier success's timer.
        /// </summary>
        private void ShowTransientPlaybackInfoBar(
            InfoBarSeverity severity, string title, string message, TimeSpan duration)
        {
            ShowPlaybackInfoBar(severity, title, message);
            var generation = _playbackInfoBarGeneration;
            var timer = new DispatcherTimer { Interval = duration };
            _playbackInfoBarTimer = timer;
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (ReferenceEquals(_playbackInfoBarTimer, timer)
                    && generation == _playbackInfoBarGeneration)
                {
                    PlaybackInfoBar.IsOpen = false;
                    _playbackInfoBarTimer = null;
                }
            };
            timer.Start();
        }

        private void ToggleMediaStatistics() =>
            _ = _mediaPlayer.CommandArgsAsync(["script-binding", "stats/display-stats-toggle"]);

        private void UpdatePlaybackTools(bool playing) =>
            PlayerControl.ShowVideoTools = playing && !_musicPageVisible;

        /// <summary>
        /// The panel's own strings. Called from ApplyLocalizedStrings so a
        /// language change reaches it like every other label.
        /// </summary>
        private void ApplyPlaylistPanelStrings()
        {
            var lang = AppContext.AppLang;

            PlaylistPanelTitle.Text = lang.ShellNavQueue;
            UpdateQueueModeLabel(Grid.GetColumn(PlaylistPanelSurface) == 1);

            ToolTipService.SetToolTip(PlaylistPanelCloseButton, lang.Close);

            AutomationProperties.SetName(PlaylistPanelCloseButton, lang.Close);

            AutomationProperties.SetName(PlaylistPanelView, lang.ShellNavQueue);
        }

        private void QueueRow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is not Grid row || row.FindName("QueueRowDuration") is not TextBlock duration)
            {
                return;
            }

            var narrow = e.NewSize.Width < (double)Application.Current.Resources["MpvPlaylistPanelWidth"];
            Grid.SetRow(duration, narrow ? 1 : 0);
            Grid.SetColumn(duration, narrow ? 1 : 2);
        }

        private void PlaylistPanelView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is PlaylistItem { } item)
            {
                PlayQueueItem(item);
            }
        }

        private void PlaylistPanelView_ContextRequested(UIElement sender, ContextRequestedEventArgs args) =>
            // Same menu, same implementation as the queue section's rows: the two
            // views are two windows onto one list, so an action must not exist in
            // one and not the other.
            ShowPlaylistContextMenu(PlaylistPanelView, args);
    }
}
