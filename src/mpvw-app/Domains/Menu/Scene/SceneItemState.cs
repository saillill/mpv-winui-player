namespace mpv_winui.Domains.Playback;

/// <summary>
/// How one planned entry renders on a particular surface, given what that
/// surface is pointing at. The planner decides what the scene file says; the
/// surface decides what this target allows.
///
/// <para><b>Why this is its own file.</b> It is a pure value with no WinUI in it,
/// and it is the one type every one of the four surfaces returns from its state
/// callback. Living in the page's partial class meant the test suite could not
/// reach it — and the defect that motivated the move was exactly a value
/// question: <see cref="Shown"/> built the struct with <c>new()</c>, which for a
/// record struct runs the implicit parameterless constructor, zeroes every
/// field, and ignores the positional defaults. Every entry of all four scene
/// menus came out <c>Enabled = false</c>.</para>
/// </summary>
/// <param name="Hidden">Leave the entry out entirely — e.g. the song-actions
/// submenu on a card that is not a song.</param>
/// <param name="Enabled">False greys it out. Distinct from hidden on purpose: a
/// queue's "move up" on the first row is shown but dead, which is how the user
/// learns the command exists and this row is the wrong place for it.</param>
/// <param name="Checked">Set for component switches currently in the processing
/// chain.</param>
/// <param name="Reason">Why it is disabled or what is unavailable, for the
/// tooltip. Null when there is nothing to say.</param>
public readonly record struct SceneItemState(
    bool Hidden = false,
    bool Enabled = true,
    bool Checked = false,
    string? Reason = null)
{
    /// <summary>
    /// The ordinary "draw it, enabled, unticked" state.
    ///
    /// <para><b>Written out, never <c>new()</c>.</b> See the type's remarks: a
    /// record struct's implicit parameterless constructor does not apply the
    /// positional defaults, so <c>new()</c> here means <c>Enabled = false</c>.
    /// A test asserts the three factory states so this cannot come back.</para>
    /// </summary>
    public static SceneItemState Shown => new(Enabled: true);

    public static SceneItemState Disabled(string? reason = null) =>
        new(Enabled: false, Reason: reason);

    public static SceneItemState Hide => new(Hidden: true);
}
