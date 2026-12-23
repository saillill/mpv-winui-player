namespace mpv_winui.Domains.Playback;

/// <summary>
/// The two control-bar entries that can open the playlist panel. None also
/// covers callers that supplied no recognized opener.
/// </summary>
internal enum PlaylistPanelFocusEntry
{
    None,
    MusicQueueButton,
    MoreButton,
}

/// <summary>
/// Chooses which entry receives focus when the playlist panel closes.
///
/// <para>Width changes can move the queue entry between the directly visible
/// MusicQueueButton and its overflow counterpart behind MoreButton. The entry
/// that opened the panel wins while it is still usable; otherwise its visible,
/// usable counterpart gets focus. If neither can take focus, no entry is chosen
/// so closing the panel does not steal focus elsewhere.</para>
/// </summary>
internal static class PlaylistPanelFocusPolicy
{
    /// <summary>The other entry that can open the same panel.</summary>
    public static PlaylistPanelFocusEntry Counterpart(PlaylistPanelFocusEntry entry) => entry switch
    {
        PlaylistPanelFocusEntry.MoreButton => PlaylistPanelFocusEntry.MusicQueueButton,
        PlaylistPanelFocusEntry.MusicQueueButton => PlaylistPanelFocusEntry.MoreButton,
        _ => PlaylistPanelFocusEntry.None,
    };

    public static PlaylistPanelFocusEntry Resolve(
        bool restoreFocus,
        PlaylistPanelFocusEntry original,
        bool originalUsable,
        bool counterpartUsable)
    {
        if (!restoreFocus || original == PlaylistPanelFocusEntry.None)
        {
            return PlaylistPanelFocusEntry.None;
        }

        if (originalUsable)
        {
            return original;
        }

        var counterpart = Counterpart(original);
        return counterpartUsable ? counterpart : PlaylistPanelFocusEntry.None;
    }
}

/// <summary>Use physical pixels throughout, including on monitors left of the primary one.</summary>
internal static class QueueWindowLayout
{
    internal static bool CanExtend(int x, int width, int extra, int workX, int workWidth) =>
        x >= workX && width > 0 && extra > 0 && workWidth > 0 &&
        (long)x + width + extra <= (long)workX + workWidth;

    // Always budget against the underlying video window. Reapplying a layout
    // after our own Resize must neither borrow twice nor oscillate at the edge.
    internal static int ResolveExtra(int x, int width, int borrowed, int requested, int workX, int workWidth) =>
        CanExtend(x, width - borrowed, requested, workX, workWidth) ? requested : 0;
}
