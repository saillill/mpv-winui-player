namespace mpv_winui.Domains.Menu.Scene;

/// <summary>One component a scene menu can switch, with its real state.</summary>
/// <param name="Id">Catalog id.</param>
/// <param name="Name">Display name from the catalog.</param>
/// <param name="Installed">Whether the payload is present and verified.</param>
/// <param name="Enabled">The saved preference — what the switch shows when it
/// is on.</param>
/// <param name="Active">Whether it is actually in the live glsl-shaders chain
/// right now. Differs from <paramref name="Enabled"/> when mpv is not on a
/// GPU backend, when the file that is playing does not trigger the shader, or
/// when the chain could not be written.</param>
/// <param name="UnavailableReason">Why it cannot run here (backend, platform,
/// a hand-managed glsl-shaders line). Null when it can.</param>
/// <remarks>
/// <para><b>Its own file.</b> It is a pure value — no WinUI, no AppContext — and
/// it is what the menu's state mapping is a function of, so the mapping can be
/// asserted without a window. It used to sit beside
/// <see cref="SceneComponentSwitches"/>, whose class reaches through
/// <c>AppContext</c> into the live mpv chain and therefore cannot be compiled
/// by the test project.</para>
/// </remarks>
public sealed record SceneComponentState(
    string Id,
    string Name,
    bool Installed,
    bool Enabled,
    bool Active,
    string? UnavailableReason)
{
    /// <summary>What a menu item should show, and whether the user can change it.</summary>
    public bool CanToggle => Installed && UnavailableReason is null;
}
