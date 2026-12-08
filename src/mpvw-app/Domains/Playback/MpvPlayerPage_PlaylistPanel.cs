using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using mpv_winui.Infrastructure.Motion;
using System;
using System.IO;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private bool _playlistPanelOpen;
        private Control? _playlistPanelTrigger;

        internal void TogglePlaylistPanel(Control? trigger = null)
        {
            if (_playlistPanelOpen)
            {
                ClosePlaylistPanel();
                return;
            }

            _playlistPanelOpen = true;
            _playlistPanelTrigger = trigger;
            ArrangePlaylistPanel(ContentHost.ActualWidth);
            PlaylistPanelSurface.Visibility = Visibility.Visible;
            MotionBehaviors.SettleFrom(PlaylistPanelSurface, (float)PlaylistPanelSurface.Width);
            PlaylistPanelCloseButton.Focus(FocusState.Programmatic);
        }

        private void PlaylistHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_playlistPanelOpen)
            {
                ArrangePlaylistPanel(e.NewSize.Width);
            }
        }

        private void ArrangePlaylistPanel(double availableWidth)
        {
            var panelWidth = (double)Application.Current.Resources["MpvPlaylistPanelWidth"];
            var dock = availableWidth >= (double)Application.Current.Resources["MpvPlaylistDockThreshold"];
            Grid.SetColumn(PlaylistPanelSurface, dock ? 1 : 0);
            PlaylistPanelSurface.Width = Math.Min(panelWidth, Math.Max(0, availableWidth));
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
            _playlistPanelOpen = false;
            PlaylistPanelSurface.Visibility = Visibility.Collapsed;
            if (restoreFocus)
            {
                _playlistPanelTrigger?.Focus(FocusState.Programmatic);
            }
            _playlistPanelTrigger = null;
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
            PlaybackInfoBar.Severity = severity;

            PlaybackInfoBar.Title = title;

            PlaybackInfoBar.Message = message;

            PlaybackInfoBar.IsOpen = true;
        }

        private MenuFlyoutSubItem CreateScreenshotMenu()
        {
            var lang = AppContext.AppLang;
            var menu = new MenuFlyoutSubItem { Text = lang.FileScreenshot };

            void Add(string text, string mode)
            {
                var item = new MenuFlyoutItem { Text = text };
                item.Click += (_, _) => TakeScreenshot(mode);
                menu.Items.Add(item);
            }

            Add(lang.ScreenshotWithSubtitles, "subtitles");
            Add(lang.ScreenshotWithoutSubtitles, "video");
            menu.Items.Add(new MenuFlyoutSeparator());
            Add(lang.ScreenshotWindow, "window");
            Add(lang.ScreenshotVideoFrame, "video-window");
            return menu;
        }

        /// <summary>
        /// Issues the screenshot and reports where it landed.
        ///
        /// The path is read back from mpv rather than guessed: screenshot-directory
        /// and screenshot-template are user settings, and a template can contain
        /// %-expansions, so only mpv knows the filename. It is appended to
        /// recently-used so the newest screenshot is the one reported.
        /// </summary>
        private async void TakeScreenshot(string mode)
        {
            var lang = AppContext.AppLang;

            try
            {
                // The app names the file, mpv writes it.
                //
                // Reading the path back is not possible: the native player has no
                // generic property getter, and even if it had one, the template
                // expands %-sequences that only mpv can resolve. Naming the file
                // here makes the destination knowable without guessing, which is
                // what the "show where it was saved" request needs.
                var directory = AppContext.AppSetting.ScreenshotDirectory;

                if (string.IsNullOrWhiteSpace(directory))
                {
                    directory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                        "Screenshots");
                }

                Directory.CreateDirectory(directory);

                var fileName = $"MPV-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.TickCount64 % 100000}.png";

                var path = Path.Combine(directory, fileName);

                await _mediaPlayer.CommandArgsAsync(["screenshot-to-file", path, mode]);

                ShowPlaybackInfoBar(
                    InfoBarSeverity.Success,
                    lang.ScreenshotSucceededTitle,
                    string.Format(lang.ScreenshotSucceededDetail, path));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "screenshot failed, mode={}", mode);

                ShowPlaybackInfoBar(
                    InfoBarSeverity.Error,
                    lang.ScreenshotFailedTitle,
                    lang.ScreenshotFailedDetail);
            }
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
