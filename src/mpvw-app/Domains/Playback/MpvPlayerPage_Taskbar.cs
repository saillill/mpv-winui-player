using Microsoft.UI.Xaml;
using NLog;
using System;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// Taskbar thumbnail toolbars for every window of this player.
    ///
    /// <para><b>Which windows.</b> The main window, the picture-in-picture window
    /// and the audio mini window each get one, because each of them can carry a
    /// taskbar button and therefore a hover preview. Nothing else in the app does:
    /// the settings page, the menu editor, the mpv.conf editor and the dialogs are
    /// not playback surfaces and get no taskbar entry from this. The windows keep
    /// their existing show/hide rules - the main window still hides for the
    /// duration of PiP, the mini window still hands back to the main window - and
    /// this follows them rather than changing them.</para>
    ///
    /// <para><b>One player.</b> All three read the same <c>MpvPlayer</c>, so a
    /// click in any of them is the same command and no window can hold a stale
    /// play/pause mark relative to another. The queue is mpv's own: previous and
    /// next are <c>playlist-prev</c> / <c>playlist-next</c> on the live playlist,
    /// the same calls the app's control bar makes.</para>
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        private static readonly Logger _taskbarLogger = LogManager.GetLogger("App");

        private TaskbarThumbnailPresenter? _mainTaskbarThumbnails;
        private TaskbarThumbnailPresenter? _pipTaskbarThumbnails;
        private TaskbarThumbnailPresenter? _audioMiniTaskbarThumbnails;

        /// <summary>
        /// Creates the main window's toolbar. Called once player initialisation has
        /// succeeded, from the same place the page hands its player to the shell.
        /// </summary>
        private void SetupTaskbarThumbnails()
        {
            if (App.Window is not MainWindow mainWindow || !_isPlayerInitialized)
            {
                return;
            }

            _mainTaskbarThumbnails ??= CreateTaskbarPresenter(mainWindow);
        }

        /// <summary>
        /// Re-adds the main window's toolbar after it was shown again. A hidden
        /// window has no taskbar button, and the button owns the toolbar, so the
        /// PiP round trip discards it.
        /// </summary>
        private void ReattachMainTaskbarThumbnails() => _mainTaskbarThumbnails?.Reattach();

        /// <summary>Creates or re-adds the PiP window's toolbar; called on entry.</summary>
        private void UpdatePiPTaskbarThumbnails()
        {
            if (_pipWindow is not { } pipWindow)
            {
                return;
            }

            if (_pipTaskbarThumbnails is null)
            {
                _pipTaskbarThumbnails = CreateTaskbarPresenter(pipWindow);
            }
            else
            {
                _pipTaskbarThumbnails.Reattach();
            }
        }

        /// <summary>Releases the PiP window's toolbar before its window is closed.</summary>
        private void DisposePiPTaskbarThumbnails()
        {
            _pipTaskbarThumbnails?.Dispose();
            _pipTaskbarThumbnails = null;
        }

        /// <summary>Creates or re-adds the audio mini window's toolbar; called when it is shown.</summary>
        private void UpdateAudioMiniTaskbarThumbnails()
        {
            if (_audioMiniWindow is not { } mini)
            {
                return;
            }

            if (_audioMiniTaskbarThumbnails is null)
            {
                _audioMiniTaskbarThumbnails = CreateTaskbarPresenter(mini);
            }
            else
            {
                _audioMiniTaskbarThumbnails.Reattach();
            }
        }

        /// <summary>Releases the mini window's toolbar when the window itself is disposed.</summary>
        private void DisposeAudioMiniTaskbarThumbnails()
        {
            _audioMiniTaskbarThumbnails?.Dispose();
            _audioMiniTaskbarThumbnails = null;
        }

        private TaskbarThumbnailPresenter? CreateTaskbarPresenter(Window window)
        {
            try
            {
                return new TaskbarThumbnailPresenter(window, _mediaPlayer);
            }
            catch (Exception ex)
            {
                // An accessory: a machine where the Shell refuses the toolbar must
                // still play video. Reported rather than swallowed, or the
                // failure is a feature that does not work with nothing in the log.
                _taskbarLogger.Warn(ex, "taskbar: could not create the thumbnail toolbar for {Window}", window.GetType().Name);
                return null;
            }
        }

        private void DisposeTaskbarThumbnails()
        {
            _mainTaskbarThumbnails?.Dispose();
            _mainTaskbarThumbnails = null;
            _pipTaskbarThumbnails?.Dispose();
            _pipTaskbarThumbnails = null;
            DisposeAudioMiniTaskbarThumbnails();
        }
    }
}
