using Microsoft.UI.Xaml;
using mpv_winrt;
using NLog;
using System;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinRT.Interop;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Keeps one window's taskbar thumbnail toolbar in step with the player.
///
/// <para><b>One player, several windows.</b> The main window, the PiP window and
/// the audio mini window can each carry the same three buttons, because each of
/// them can carry a taskbar button and therefore a hover preview. They all drive
/// the same <see cref="mpv_winrt.MpvPlayer"/>, so a click in any of them is the
/// same command and their states cannot disagree: every instance reads the live
/// player rather than a copy of its state.</para>
///
/// <para><b>No SMTC.</b> This is the thumbnail toolbar only. It creates no media
/// session, sets no media properties and does not touch the <c>media-controls</c>
/// mpv option; the system media session and the media keys stay mpv's own
/// business, as they were.</para>
///
/// <para><b>What it reads.</b> <c>idle-active</c> for "is anything loaded" and
/// the playlist for "is there anywhere to skip to", both from the player, both
/// every time. A cached copy is how a stopped player goes on offering Play.</para>
/// </summary>
internal sealed class TaskbarThumbnailPresenter : IDisposable
{
    private static readonly Logger _logger = LogManager.GetLogger("App");

    /// <summary>Mid-grey marks for the light taskbar, white for the dark one.</summary>
    private static readonly (byte R, byte G, byte B) DarkMarks = (32, 32, 32);
    private static readonly (byte R, byte G, byte B) LightMarks = (255, 255, 255);

    private readonly Window _window;
    private readonly FrameworkElement? _themeRoot;
    private readonly TaskbarThumbnailBar _bar;
    private MpvPlayer? _player;
    private bool _disposed;

    internal TaskbarThumbnailPresenter(Window window, MpvPlayer player)
    {
        _window = window;
        _themeRoot = window.Content as FrameworkElement;
        _bar = new TaskbarThumbnailBar(new HWND(WindowNative.GetWindowHandle(window)), OnButtonClicked, OnTaskbarRecreated);

        if (_themeRoot is not null)
        {
            _themeRoot.ActualThemeChanged += ThemeRoot_ActualThemeChanged;
        }

        Attach(player);
    }

    /// <summary>True once the Shell accepted the three buttons for this window.</summary>
    internal bool IsOnTaskbar => _bar.IsOnTaskbar;

    /// <summary>
    /// Re-adds the toolbar after the window has been hidden and shown again.
    ///
    /// <para>A hidden window has no taskbar button, and the button owns the
    /// toolbar, so hiding this window discards it. The main window hides for the
    /// whole of picture-in-picture and the audio mini window hides whenever the
    /// user returns to the main window, which is why their owners call this from
    /// the show path - nothing notifies the window when its button comes back.</para>
    /// </summary>
    internal void Reattach()
    {
        _bar.Invalidate();
        Refresh();
    }

    internal void Attach(MpvPlayer player)
    {
        if (ReferenceEquals(_player, player))
        {
            Refresh();
            return;
        }

        Detach();
        _player = player;
        _player.PlaybackStateChanged += Player_PlaybackStateChanged;
        _player.PlaylistChanged += Player_PlaylistChanged;
        Refresh();
    }

    internal void Detach()
    {
        if (_player is null)
        {
            return;
        }

        _player.PlaybackStateChanged -= Player_PlaybackStateChanged;
        _player.PlaylistChanged -= Player_PlaylistChanged;
        _player = null;
    }

    /// <summary>
    /// Re-reads the player and publishes. Called on every player event, and by
    /// the owners after their own show/hide so a window that was hidden (PiP
    /// hands the video back and hides this one) gets its bar on the next show.
    ///
    /// <para><b>Always runs on the window's thread.</b> <c>MpvPlayer</c>'s events
    /// arrive on mpv's event thread, while the Shell's toolbar API belongs to the
    /// thread that owns the window. Measured: with the event dispatched straight
    /// through, a file that started playing produced no state line until the next
    /// UI-thread call happened to arrive (a click, 36 ms later in the installed
    /// log), which is the shape of "the buttons are one action behind".</para>
    /// </summary>
    internal void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        var queue = _window.DispatcherQueue;
        if (queue is not null && !queue.HasThreadAccess)
        {
            queue.TryEnqueue(RefreshOnWindowThread);
            return;
        }

        RefreshOnWindowThread();
    }

    private void RefreshOnWindowThread()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            var snapshot = ReadSnapshot(_player);
            var state = TaskbarThumbnailPolicy.For(snapshot);
            var lang = AppContext.AppLang;

            _bar.Apply(
                state,
                MarksForTheme(),
                // Existing vocabulary plus one word: "Previous"/"Next" are the
                // control bar's own labels, "Play" is the play button's, and
                // "Pause" is the action that button performs - not OsdPaused
                // ("Paused"), which describes a state and would label a button
                // with what already happened.
                (lang.PlaybackPrevious, lang.Play, lang.Pause, lang.PlaybackNext));

            if (state != _lastState)
            {
                // Info, and only on a real transition: this is the line a bug
                // report about "the taskbar buttons are wrong" needs, and it is a
                // handful of lines per session because the state changes when the
                // user does something, not when the player ticks.
                _logger.Info(
                    "taskbar: {Window} previous={Previous} playpause={PlayPause} next={Next} glyph={Glyph} onTaskbar={OnTaskbar} (idle={Idle} paused={Paused} items={Items})",
                    _window.GetType().Name,
                    state.PreviousEnabled,
                    state.PlayPauseEnabled,
                    state.NextEnabled,
                    state.ShowingPauseGlyph ? "pause" : "play",
                    _bar.IsOnTaskbar,
                    !snapshot.HasMedia,
                    snapshot.IsPaused,
                    snapshot.PlaylistItemCount);

                _lastState = state;
            }
        }
        catch (Exception ex)
        {
            // Never let this reach the caller: the caller is either a native
            // event callback (where an exception is a stowed crash with no stack)
            // or a layout pass.
            _logger.Warn(ex, "taskbar: refresh failed");
        }
    }

    /// <summary>
    /// The last state published to the Shell. Only used to decide whether this
    /// Refresh is a transition worth a log line; it is never read to answer what
    /// the player is doing.
    /// </summary>
    private TaskbarThumbnailButtonState? _lastState;

    private (byte R, byte G, byte B) MarksForTheme() =>
        _themeRoot?.ActualTheme == ElementTheme.Light ? DarkMarks : LightMarks;

    private static TaskbarThumbnailSnapshot ReadSnapshot(MpvPlayer? player)
    {
        if (player is null)
        {
            return TaskbarThumbnailSnapshot.Idle;
        }

        bool idle;
        int items;
        try
        {
            // The same property the app switches pages on. Absent (right after
            // initialisation) reads as "not idle", which is what the native
            // handler does with it too.
            idle = string.Equals(player.GetPropertyString("idle-active"), "yes", StringComparison.OrdinalIgnoreCase);
            items = player.GetPlaylist()?.Count ?? 0;
            return new TaskbarThumbnailSnapshot(!idle, player.IsPaused(), items);
        }
        catch (Exception ex)
        {
            // A player torn down mid-call: report idle rather than keeping a
            // Play button pointing at nothing.
            _logger.Warn(ex, "taskbar: could not read the player state");
            return TaskbarThumbnailSnapshot.Idle;
        }
    }

    private void OnButtonClicked(TaskbarThumbnailCommand command)
    {
        var player = _player;
        if (player is null)
        {
            return;
        }

        // Read, not cached: a click that raced a state change must be judged by
        // what the player is doing now, and a synthetic WM_COMMAND (which is how
        // the automation exercises this path) is judged by the same rule a real
        // one is.
        var state = TaskbarThumbnailPolicy.For(ReadSnapshot(player));
        if (!TaskbarThumbnailPolicy.ShouldExecute(state, command))
        {
            // The Shell does not send clicks for a disabled button; this is the
            // guard for the edge where the state changed between the press and
            // the message, and for a synthetic WM_COMMAND (which is how the
            // automation exercises this path).
            _logger.Info("taskbar: ignored {Command} - the button is disabled in this state", command);
            return;
        }

        switch (command)
        {
            case TaskbarThumbnailCommand.Previous:
                player.PlaylistPrevious();
                break;

            case TaskbarThumbnailCommand.Next:
                player.PlaylistNext();
                break;

            case TaskbarThumbnailCommand.PlayPause:
                player.TogglePlayPause();
                break;
        }

        // Logged after the call, so the line means "the player was asked", not
        // "a button was pressed".
        _logger.Info("taskbar: {Command} executed against the live player", command);

        // The player's own PlaybackStateChanged/PlaylistChanged follow; this call
        // only closes the gap between the command and the event for the
        // button that was just pressed.
        Refresh();
    }

    /// <summary>
    /// Called by the bar once Explorer has restarted and the old toolbar is gone.
    /// Re-publishes immediately, because the alternative is waiting for the next
    /// player event - and a paused player emits none, so the buttons would stay
    /// missing until the user happened to press something.
    /// </summary>
    private void OnTaskbarRecreated() => Refresh();

    private void Player_PlaybackStateChanged(PlaybackStateChangedEventArgs args) => Refresh();

    private void Player_PlaylistChanged() => Refresh();

    private void ThemeRoot_ActualThemeChanged(FrameworkElement sender, object args) => Refresh();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Detach();

        if (_themeRoot is not null)
        {
            _themeRoot.ActualThemeChanged -= ThemeRoot_ActualThemeChanged;
        }

        _bar.Dispose();
    }
}
