using mpv_winui.Domains.Playback;

namespace mpv_winui.Domains.Menu.Scene;

/// <summary>
/// What a scene menu's component switch renders for one component.
///
/// <para><b>Why this is a separate, pure function.</b> The switch is the one menu
/// entry whose state is not the surface's own: a card knows whether its file
/// exists, a queue row knows its index, but "is this shader switched on" is
/// answered by the component layer. The four surfaces therefore cannot answer
/// it, and before this existed none of them did — every switch rendered
/// <see cref="SceneItemState.Shown"/>, so the tick never matched anything and a
/// switch whose component was not installed stayed clickable.</para>
///
/// <para><b>The tick follows the preference, because the click writes it.</b>
/// Clicking a switch runs the same chain transaction the component center runs,
/// and that transaction's only user-visible input is
/// <see cref="SceneComponentState.Enabled"/>. Ticking
/// <see cref="SceneComponentState.Active"/> instead made the tick disagree with
/// the click: with mpv on a software backend, or with a file that does not
/// trigger the shader, the preference is on and the shader is not in the live
/// chain, so the entry rendered unticked and the click turned the preference
/// <em>off</em>. A control whose drawn state and written state are different
/// answers is a defect, not a nuance.</para>
///
/// <para><b>And <see cref="SceneComponentState.Active"/> keeps its real
/// meaning.</b> It is not discarded, it is moved to where it is true: an enabled
/// switch that is not in the live chain carries
/// <c>notRunningHint</c> (the component layer's own "whether a shader runs
/// depends on the media, scaling ratio and rendering backend" wording) as its
/// tooltip. So the menu never claims that enabling makes it run — it says the
/// preference is on and that running is a separate question.</para>
///
/// <para><b>Not installed is not a state; it is absent.</b> A switch naming a
/// component the layer does not list is dropped, not greyed: there is nothing to
/// switch, its wording would have to be "not installed" — which the component
/// center already says — and the editor is where a configured entry is found
/// again. An <em>installed</em> component that cannot run here is a different
/// case and stays visible but dead, carrying the layer's own reason
/// (<c>glsl-shaders</c> held by a hand-written mpv.conf line, wrong backend,
/// wrong platform), because that reason is the user's instruction for fixing
/// it.</para>
/// </summary>
public static class SceneComponentSwitchState
{
    /// <summary>
    /// The rendered state for <paramref name="component"/>: hidden when the
    /// layer does not list it, disabled with the layer's own reason when it is
    /// listed but cannot run here, otherwise a live switch ticked from the saved
    /// preference.
    /// </summary>
    /// <param name="component">The live state, or null when the component layer
    /// does not list it (not installed, or not a shader).</param>
    /// <param name="notRunningHint">Shown when the preference is on but the
    /// component is not in the live processing chain. The caller passes the
    /// component layer's localized chain wording; null omits the hint.</param>
    public static SceneItemState For(SceneComponentState? component, string? notRunningHint = null)
    {
        if (component is null)
        {
            // Nothing to switch: see the type's remarks.
            return SceneItemState.Hide;
        }

        if (component.UnavailableReason is { } reason)
        {
            return SceneItemState.Disabled(reason);
        }

        if (!component.CanToggle)
        {
            // Installed but not toggleable, with no reason to show: still dead,
            // so the click cannot land on a transaction that would refuse it.
            return SceneItemState.Disabled();
        }

        return new SceneItemState(
            Enabled: true,
            Checked: component.Enabled,
            Reason: component is { Enabled: true, Active: false } ? notRunningHint : null);
    }

    /// <summary>What the fill path should put on screen for one switch node.</summary>
    public enum Render
    {
        /// <summary>Draw nothing. The entry stays in the file.</summary>
        Hide,

        /// <summary>Draw a live, tickable switch.</summary>
        Switch,

        /// <summary>Draw one dead row carrying a reason, in place of the
        /// switches that cannot be read.</summary>
        Unavailable,
    }

    /// <summary>
    /// The whole decision for one switch node: draw it, drop it, or say why it
    /// cannot be drawn.
    ///
    /// <para><b>Why this is a function and not three branches in the page.</b>
    /// The distinction that matters is between "the layer answered and does not
    /// have this component" and "the layer did not answer". Both leave the lookup
    /// empty, and rendering them the same way tells the user something false:
    /// the first is a fact about their machine, the second is a failure. Only
    /// the caller knows which happened, so it is passed in; the mapping from
    /// those two inputs to what the user sees is stated here and asserted
    /// without a window.</para>
    /// </summary>
    /// <param name="component">The layer's row, or null when it lists no such
    /// switchable component.</param>
    /// <param name="readError">Why the layer could not be read, or null when it
    /// answered.</param>
    /// <param name="notRunningHint">See <see cref="For"/>.</param>
    public static (Render Kind, SceneItemState State) Plan(
        SceneComponentState? component,
        string? readError,
        string? notRunningHint = null)
    {
        if (component is not null)
        {
            return (Render.Switch, For(component, notRunningHint));
        }

        // No row and no error: the layer answered, and the answer is that this
        // component is not installed or not a switch. Nothing to draw. A read
        // that failed is a different answer and must not become either of the
        // other two: hiding it claims the user never configured the entry, and
        // drawing it claims the component exists.
        return readError is null
            ? (Render.Hide, SceneItemState.Hide)
            : (Render.Unavailable, SceneItemState.Disabled(readError));
    }
}
