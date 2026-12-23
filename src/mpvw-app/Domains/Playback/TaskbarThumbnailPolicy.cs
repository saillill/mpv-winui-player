namespace mpv_winui.Domains.Playback;

/// <summary>
/// The three buttons a taskbar thumbnail toolbar carries, in the order they are
/// added (left to right, and that order is permanent - the Shell has no
/// reordering call).
///
/// <para>The numeric values are the button ids the Shell echoes back in
/// <c>WM_COMMAND</c>, so they are part of the wire contract, not an internal
/// enum ordering. Do not renumber.</para>
/// </summary>
public enum TaskbarThumbnailCommand
{
    Previous = 0,
    PlayPause = 1,
    Next = 2,
}

/// <summary>
/// What the player is doing, reduced to the three facts the thumbnail toolbar
/// can express. Read from the live player; there is no cached "last known"
/// state anywhere, because a cached state is precisely how a stopped player
/// keeps offering a Play button.
/// </summary>
public readonly record struct TaskbarThumbnailSnapshot(
    bool HasMedia,
    bool IsPaused,
    int PlaylistItemCount)
{
    /// <summary>No media loaded: mpv is idle, or has been stopped.</summary>
    public static TaskbarThumbnailSnapshot Idle { get; } = new(false, true, 0);
}

/// <summary>Enabled state and glyph for the three buttons.</summary>
public readonly record struct TaskbarThumbnailButtonState(
    bool PreviousEnabled,
    bool PlayPauseEnabled,
    bool NextEnabled,
    bool ShowingPauseGlyph)
{
    public bool IsEnabled(TaskbarThumbnailCommand command) => command switch
    {
        TaskbarThumbnailCommand.Previous => PreviousEnabled,
        TaskbarThumbnailCommand.PlayPause => PlayPauseEnabled,
        TaskbarThumbnailCommand.Next => NextEnabled,
        _ => false,
    };
}

/// <summary>
/// The rules the thumbnail toolbar follows. Pure, so the states a user can
/// reach - idle, a one-item queue, playing, paused - are asserted by tests
/// rather than by hovering the taskbar and looking.
///
/// <para><b>Deliberately not index-based.</b> Previous/Next are enabled
/// whenever the queue holds more than one item, even at the first or last
/// entry. mpv's <c>playlist-prev</c>/<c>playlist-next</c> treat the ends as
/// "stop advancing" rather than as an error, and the app's own control bar
/// draws the pair as available for the whole queue; a rule that disabled them
/// at the ends would disagree with the bar a few pixels away from it.</para>
///
/// <para><b>Nothing is hidden.</b> All three buttons always exist (the Shell
/// cannot add or remove a button after the toolbar is created); an unavailable
/// action is disabled, which is also what the reference player does when
/// nothing is loaded.</para>
/// </summary>
public static class TaskbarThumbnailPolicy
{
    public static TaskbarThumbnailButtonState For(TaskbarThumbnailSnapshot snapshot)
    {
        if (!snapshot.HasMedia)
        {
            // Idle or stopped. The player has nothing to play, pause or skip,
            // so all three are present and greyed - not removed, and not left
            // active so a click can be swallowed by a no-op.
            return new TaskbarThumbnailButtonState(
                PreviousEnabled: false,
                PlayPauseEnabled: false,
                NextEnabled: false,
                ShowingPauseGlyph: false);
        }

        var moreThanOne = snapshot.PlaylistItemCount > 1;

        return new TaskbarThumbnailButtonState(
            PreviousEnabled: moreThanOne,
            PlayPauseEnabled: true,
            NextEnabled: moreThanOne,
            ShowingPauseGlyph: !snapshot.IsPaused);
    }

    /// <summary>
    /// The command a <c>WM_COMMAND</c> from the thumbnail toolbar asks for, or
    /// null when the message is not one of ours. The Shell sends
    /// <c>HIWORD(wParam) == THBN_CLICKED</c> and <c>LOWORD(wParam) == id</c>.
    /// </summary>
    public static TaskbarThumbnailCommand? FromButtonId(uint buttonId) => buttonId switch
    {
        0 => TaskbarThumbnailCommand.Previous,
        1 => TaskbarThumbnailCommand.PlayPause,
        2 => TaskbarThumbnailCommand.Next,
        _ => null,
    };

    /// <summary>
    /// Whether a click on <paramref name="command"/> should reach the player in
    /// this state. The Shell does not send clicks for a disabled button, but the
    /// guard is stated once here so a synthetic <c>WM_COMMAND</c> (which is how
    /// the automation proves the click path) is judged by the same rule as a real
    /// one.
    /// </summary>
    public static bool ShouldExecute(TaskbarThumbnailButtonState state, TaskbarThumbnailCommand command) =>
        state.IsEnabled(command);
}
