using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using mpv_winui.Domains.Playback.Audio;
using mpv_winui.Domains.SettingsModel;
using System;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private AudioMiniWindow? _audioMiniWindow;

        private void SetupPlayControl()
        {
            UpdatePlayControlStyle();

            PlayerControl.MediaPlayer = _mediaPlayer;
            PlayerControl.ScreenshotMenu = CreateScreenshotMenu;
            PlayerControl.ToggleMediaStatistics = ToggleMediaStatistics;
            PlayerControl.BeforeQuickPanelOpen = () =>
            {
                if (_playlistPanelOpen) ClosePlaylistPanel(restoreFocus: false);
            };
            PlayerControl.SongLyricOffsetField = CreateMusicLyricOffsetField;
            PlayerControl.AudioMiniRequested -= PlayerControl_AudioMiniRequested;
            PlayerControl.AudioMiniRequested += PlayerControl_AudioMiniRequested;
            PlayerControl.MusicQueueRequested -= PlayerControl_MusicQueueRequested;
            PlayerControl.MusicQueueRequested += PlayerControl_MusicQueueRequested;
            PlayerControl.MusicLyricsChanged -= PlayerControl_MusicLyricsChanged;
            PlayerControl.MusicLyricsChanged += PlayerControl_MusicLyricsChanged;
            PlayerView.PointerPressed += PlayerView_PointerPressed2;
            PlayerView.PointerMoved += PlayerView_PointerMovedOverlayActivity;
        }

        private void CleanupPlayControl()
        {
            PlayerControl.AudioMiniRequested -= PlayerControl_AudioMiniRequested;
            PlayerControl.MusicQueueRequested -= PlayerControl_MusicQueueRequested;
            PlayerControl.MusicLyricsChanged -= PlayerControl_MusicLyricsChanged;
            CloseAudioMini();
            PlayerView.PointerPressed -= PlayerView_PointerPressed2;
            PlayerView.PointerMoved -= PlayerView_PointerMovedOverlayActivity;
            PlayerControl.ShowVideoTools = false;
            PlayerControl.ScreenshotMenu = null;
            PlayerControl.ToggleMediaStatistics = null;
            PlayerControl.MediaPlayer = null;
            PlayerControl.BeforeQuickPanelOpen = null;
            if (_playlistPanelOpen) ClosePlaylistPanel(restoreFocus: false);
            PlayerControl.SongLyricOffsetField = null;
        }

        private void PlayerControl_MusicQueueRequested(object? sender, EventArgs e) =>
            TogglePlaylistPanel(sender as Microsoft.UI.Xaml.Controls.Control);

        private void PlayerControl_MusicLyricsChanged(object? sender, bool visible) =>
            MusicLyricsColumn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        private void PlayerControl_AudioMiniRequested(object? sender, EventArgs e)
        {
            if (!_musicPageVisible || _mediaPlayer is not { } player || App.Window is not { } owner)
            {
                return;
            }

            if (_audioMiniWindow is null)
            {
                _audioMiniWindow = new AudioMiniWindow(owner, ReadMiniLyrics);
                _audioMiniWindow.ReturnedToMain += AudioMiniWindow_ReturnedToMain;
            }

            if (_audioMiniWindow.IsMiniVisible)
            {
                _audioMiniWindow.HideForMain();
                return;
            }

            RefreshAudioMiniHeader(CurrentArtwork);
            _audioMiniWindow.ShowMini(player);

            // The mini window has its own taskbar button, so it gets its own
            // hover preview - the same three buttons on the same player.
            UpdateAudioMiniTaskbarThumbnails();

            PlayerControl.SetAudioMiniOpen(true);
        }

        private void AudioMiniWindow_ReturnedToMain(object? sender, EventArgs e) =>
            PlayerControl.SetAudioMiniOpen(false);

        private void RefreshAudioMiniHeader(ImageSource? cover = null) =>
            _audioMiniWindow?.SetSong(MusicTitle.Text, MusicArtist.Text, cover);

        private MiniLyricFrame ReadMiniLyrics(double position)
        {
            if (_lyricSeconds.Length == 0)
            {
                return new(_lyricRevision, -1, -1, null, null);
            }

            var time = SongLyricTiming.LyricTime(position, _musicLyricOffset);
            var hit = LyricIndex.FindLastAtOrBefore(_lyricSeconds, time);
            var current = NextSingableIndex(hit);
            var next = hit < 0 ? NextSingableIndex(0) : current >= 0 ? NextSingableIndex(current + 1) : -1;
            return new(
                _lyricRevision,
                current,
                next,
                current >= 0 ? _lyrics[current].Text : null,
                next >= 0 ? _lyrics[next].Text : null);
        }

        private void CloseAudioMini()
        {
            if (_audioMiniWindow is null)
            {
                return;
            }

            _audioMiniWindow.ReturnedToMain -= AudioMiniWindow_ReturnedToMain;
            DisposeAudioMiniTaskbarThumbnails();
            _audioMiniWindow.CloseForTeardown();
            _audioMiniWindow = null;
            PlayerControl?.SetAudioMiniOpen(false);
        }

        private void PlayerView_PointerPressed2(object sender, PointerRoutedEventArgs e)
        {
            var kind = e.GetCurrentPoint(PlayerView).Properties.PointerUpdateKind;
            HandlePlayControl(kind);
        }

        /// <summary>
        /// The video panel sits beside the overlay shell in the window's layout,
        /// so pointer moves over the picture do not bubble through
        /// PlayerControl.RootGrid. Forward them explicitly; the shell ignores
        /// this outside overlay mode and applies the wake threshold itself.
        /// </summary>
        private void PlayerView_PointerMovedOverlayActivity(object sender, PointerRoutedEventArgs e)
        {
            if (PlayerControl is { } bar)
            {
                bar.NotifyOverlayPointerActivity(e.GetCurrentPoint(bar).Position);
            }
        }

        private void HandlePlayControl(PointerUpdateKind kind)
        {
            if (_discMenuActive && kind != PointerUpdateKind.MiddleButtonPressed)
            {
                return;
            }

            if (kind != PointerUpdateKind.LeftButtonPressed && kind != PointerUpdateKind.MiddleButtonPressed)
            {
                return;
            }

            TogglePlayerControl();
        }

        public void TogglePlayerControl()
        {
            PlayerControl.ToggleControlPanel();
        }

        /// <summary>
        /// Applies the saved skin at startup.
        ///
        /// The assignment lives on PlayerControl.ApplyPlayerStyle, which the
        /// setting-change event also calls; this exists for the one caller that
        /// runs before any setting can change. Keeping two copies of the switch is
        /// how the two paths would drift apart.
        /// </summary>
        public void UpdatePlayControlStyle() => PlayerControl?.ApplyPlayerStyle();
    }
}
