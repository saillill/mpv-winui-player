using mpv_winui.Domains.Components;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Menu.Scene;

/// <summary>
/// The scene menus' view of the component layer.
///
/// <para><b>Why this exists at all.</b> R02 asks for shader/component switches
/// in the menus, and R03 says the list should be the real installed components
/// rather than a hand-maintained copy. The state therefore comes from
/// <see cref="ComponentRuntime"/>, which is the same object the settings
/// window's component center drives; a switch in a menu and a switch in the
/// component center are the same switch, which is the only arrangement where
/// "the menu shows the true state" can be true after a restart.</para>
///
/// <para><b>Failures are reported, never swallowed.</b> <c>ChangePreferenceAsync</c>
/// runs the verified chain transaction and throws when it refuses — most
/// importantly when the user owns <c>glsl-shaders</c> in mpv.conf, where
/// rewriting would silently overwrite a hand-written line. Those exceptions
/// carry the same localized messages the component center shows, so the menu
/// surfaces <c>ex.Message</c> as-is rather than inventing its own wording.
/// The read side does the same through <see cref="TryGetInstalledAsync"/>: a
/// layer that cannot answer is reported rather than rendered as "nothing is
/// installed", because those two look identical in a menu and only one of them
/// is true.</para>
/// </summary>
public sealed class SceneComponentSwitches
{
    private static readonly Logger _logger = LogManager.GetLogger(nameof(SceneComponentSwitches));

    private readonly Func<ComponentRuntime?> _runtime;

    /// <summary>The app's runtime. Component state is process-wide, so this is
    /// the only construction used in production.</summary>
    public SceneComponentSwitches()
        : this(() => AppContext.Components)
    {
    }

    /// <param name="runtime">Supplies the runtime, or null when none is usable
    /// (the tests' seam, and the state the app is in before the player is
    /// ready).</param>
    public SceneComponentSwitches(Func<ComponentRuntime?> runtime)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
    }

    /// <summary>
    /// Installed components that can be put in a scene, in processing-chain
    /// order. Only installed ones: a switch for something that is not on disk
    /// would fail on the first click, and installing belongs in the component
    /// center, not in a right-click menu.
    /// </summary>
    public async Task<IReadOnlyList<SceneComponentState>> GetInstalledAsync() =>
        (await TryGetInstalledAsync()).Rows;

    /// <summary>
    /// The same list, with the reason it is empty when the layer could not
    /// answer.
    ///
    /// <para><b>Why the error is returned rather than only logged.</b> An empty
    /// list means "nothing is installed", which is a true and useful answer; a
    /// failed read also produces an empty list, and a menu showing that as
    /// "nothing installed" would be inventing a fact. The editor's feature
    /// picker can ignore the difference — an entry it cannot offer now is not an
    /// error there — but a scene that already contains a switch must not lose it
    /// silently, so the surfaces get the reason and say it.</para>
    /// </summary>
    public async Task<(IReadOnlyList<SceneComponentState> Rows, string? Error)> TryGetInstalledAsync()
    {
        if (_runtime() is not { } runtime)
        {
            return ([], AppContext.AppLang.ComponentsNeedsPlayer);
        }

        try
        {
            var rows = await runtime.GetRowsAsync();
            var result = new List<SceneComponentState>();
            foreach (var row in rows)
            {
                if (!ComponentAdapters.IsShader(row.Definition))
                {
                    continue;
                }

                // A shader the catalog knows but that is not installed has
                // nothing to switch; it is listed by the component center.
                if (row.Inspection.Status != ComponentInstallStatus.Installed)
                {
                    continue;
                }

                result.Add(new SceneComponentState(
                    Id: row.Definition.Id,
                    Name: string.IsNullOrWhiteSpace(row.Definition.Name)
                        ? row.Definition.Id
                        : row.Definition.Name,
                    Installed: true,
                    Enabled: row.Preference.Enabled,
                    Active: runtime.IsActive(row.Definition.Id),
                    UnavailableReason: runtime.UnavailableReason(row.Definition)));
            }

            return (result, null);
        }
        catch (Exception ex)
        {
            // A component layer that cannot answer must not take the page down;
            // the menu reports the failure instead of offering dead switches.
            _logger.Warn(ex, "scene menu could not read component states");
            return ([], ex.Message);
        }
    }

    /// <summary>One component's current state, or null when it is not installed.</summary>
    public async Task<SceneComponentState?> GetAsync(string componentId)
    {
        var all = await GetInstalledAsync();
        return all.FirstOrDefault(
            state => string.Equals(state.Id, componentId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Flips one component, through the same transaction the component center
    /// uses. Throws with the component layer's own message when it refuses.
    /// </summary>
    public async Task SetEnabledAsync(string componentId, bool enabled)
    {
        if (_runtime() is not { } runtime)
        {
            throw new InvalidOperationException(AppContext.AppLang.ComponentsNeedsPlayer);
        }

        await runtime.ChangePreferenceAsync(componentId, preference => preference.Enabled = enabled);
    }
}
