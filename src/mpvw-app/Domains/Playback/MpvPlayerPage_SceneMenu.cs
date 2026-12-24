using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Menu.MpvMenu;
using mpv_winui.Domains.Menu.Scene;
using mpv_winui.Infrastructure.Common.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    /// <summary>
    /// The four scene menus: plan from configuration, fill a flyout, dispatch
    /// the actions it names, and place the two live blocks.
    ///
    /// <para><b>What this replaced.</b> Each surface built its own list in its
    /// own file — the playback picture in
    /// <c>MpvPlayerPage_MpvMenu.cs</c>, the cards as a <see cref="MenuFlyout"/>
    /// in <c>MpvPlayerPage.xaml</c>, the music page in
    /// <c>MpvPlayerPage.SongLyrics.cs</c>, the queue in
    /// <c>MpvPlayerPage_Playlist.cs</c>. Nothing could be reordered, hidden or
    /// added, and the four disagreed about how a clicked target was captured.
    /// The lists now come from <see cref="SceneMenuStore"/>; only the part that
    /// needs a surface's own state stays on that surface.</para>
    ///
    /// <para><b>Action ids are namespaced per surface</b> (<c>library-*</c>,
    /// <c>queue-*</c>, <c>song-*</c>) because those need a target — the clicked
    /// card, the clicked playlist row, the playing song — and the menu bar's
    /// registry has no way to carry one. The player view's ids are the menu
    /// bar's own (<c>open</c>, <c>quit</c>, …), since those need no target and
    /// the same caption should run the same handler in both places.</para>
    /// </summary>
    public sealed partial class MpvPlayerPage
    {
        private readonly Dictionary<string, Func<SceneMenuNode, Task>> _sceneActions =
            new(StringComparer.Ordinal);

        /// <summary>
        /// The action ids the scene configuration may name, across all four
        /// scenes.
        ///
        /// <para>Static because the whitelist must not depend on which surface
        /// is currently open: the planner drops an unknown action, and a scene
        /// validated only against "what is registered right now" would drop a
        /// queue entry while the music page is showing. One list, asserted by a
        /// test against the four registrations below.</para>
        /// </summary>
        internal static IReadOnlySet<string> AllSceneActionIds { get; } = BuildSceneActionIdWhitelist();

        private static IReadOnlySet<string> BuildSceneActionIdWhitelist()
        {
            var ids = new HashSet<string>(
                PlayerViewSceneActionIds.Concat(LibrarySceneActionIds).Concat(QueueSceneActionIds),
                StringComparer.Ordinal);
            ids.UnionWith(SongSceneActionIds);
            return ids;
        }

        /// <summary>Live component state, through the same runtime the settings
        /// window's component center drives.</summary>
        private readonly SceneComponentSwitches _sceneComponents = new();

        /// <summary>
        /// The component layer's answer as of the last read, keyed by catalog id.
        ///
        /// <para>A snapshot rather than a per-node await because the fill runs
        /// synchronously inside <see cref="MenuFlyout.ShowAt(FrameworkElement)"/>:
        /// an await there would open an empty menu and fill it a frame later. It
        /// is re-read whenever a switch is clicked, which is the only moment the
        /// chain can change from this menu.</para>
        /// </summary>
        private FrameworkElement? _sceneMenuAnchor;
        private MenuFlyout? _sceneMenuFlyout;

        private IReadOnlyDictionary<string, SceneComponentState> _sceneComponentStates =
            new Dictionary<string, SceneComponentState>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Why the last component read failed, or null when it answered.</summary>
        private string? _sceneComponentError;

        /// <summary>
        /// Set once a menu has reported the read failure, and cleared per open,
        /// so a scene with four switches says why it cannot show them once
        /// rather than four times.
        /// </summary>
        private bool _sceneComponentErrorShown;

        private bool _sceneComponentReadInFlight;

        /// <summary>
        /// Reads the component layer once the page is alive, so the first
        /// right-click does not race the first read.
        ///
        /// <para>Called from the page's load path, where a failure to read is a
        /// logging matter, not a user-facing one: no menu is open, and the
        /// switches that would have shown the failure are not on screen. The
        /// user-facing report belongs to the open path and to the click path,
        /// which both call <see cref="ReadSceneComponentStates"/>.</para>
        /// </summary>
        private void PrimeSceneComponentStates() =>
            ReadSceneComponentStatesAsync().FireAndForget(ex =>
                _logger.Warn(ex, "scene menu could not prime component states"));

        // ------------------------------------------------------------- labels

        /// <summary>
        /// Resolves a scene entry's caption through AppLang, the same way the
        /// menu bar does, so the scene file names properties instead of
        /// carrying nine languages of text. Null for an unknown key, which drops
        /// the entry: a menu captioned "MusicLyricSearch" is worse than a menu
        /// that is missing one line.
        ///
        /// <para>Typed access rather than <c>Assembly.GetType</c>: the string
        /// form is invisible to the trimmer and the AOT analyzer said so. This
        /// is the same lookup <c>MenuBarBuilder.ResolveAppLang</c> does.</para>
        /// </summary>
        private static string? SceneLabel(string key) =>
            typeof(mpv_winui.Lexicon.Language.AppLang)
                .GetProperty(key, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)?
                .GetValue(AppContext.AppLang) as string;

        // -------------------------------------------------------------- plan

        /// <summary>
        /// Plans one scene from the configuration.
        ///
        /// <para>Separate from drawing so the same plan can be inspected without
        /// opening a menu — the installed-app verification walks it — and so the
        /// rules stay assertable without a window.</para>
        /// </summary>
        private IReadOnlyList<SceneMenuNode> PlanScene(SceneKind scene)
        {
            var items = SceneMenuStore.Instance.Load(scene);

            // Validated against the static whitelist, not against what this
            // moment happens to have registered: a queue entry must not be
            // dropped because the card menu was the last thing built.
            return SceneMenuPlanner.Plan(items, SceneLabel, AllSceneActionIds.Contains,
                (id, reason) => _logger.Warn(
                    "scene menu entry dropped, scene={0}, id={1}, reason={2}",
                    SceneKindNames.ToWire(scene), id, reason));
        }

        // -------------------------------------------------------------- show

        /// <summary>
        /// The one entry point all four surfaces call.
        ///
        /// <para>Clears and re-registers the action table first. The table is
        /// per-open rather than per-page because most of its handlers close over
        /// a clicked target — the card, the row, the playing song — and a table
        /// left over from a previous open would run the previous target's
        /// action on the current menu.</para>
        ///
        /// <para>Rebuilds the flyout every time rather than caching one: the
        /// entries depend on live state (which file is playing, which components
        /// are in the chain), and a menu built once would describe the moment
        /// the window opened.</para>
        /// </summary>
        private void ShowSceneMenu(
            SceneKind scene,
            MenuFlyout flyout,
            FrameworkElement anchor,
            Windows.Foundation.Point? position,
            Action registerActions,
            Func<SceneMenuNode, SceneItemState> state)
        {
            _sceneActions.Clear();
            registerActions();
            _sceneComponentErrorShown = false;
            _sceneMenuAnchor = anchor;
            _sceneMenuFlyout = flyout;

            // Kick the component read before filling so the first open after
            // start-up has a chance of already knowing; the fills below use
            // whatever the snapshot holds. Priming happens on Loaded, so this is
            // normally a no-op refresh of an answer we already have.
            ReadSceneComponentStates();

            // "Edit this menu" is appended by the page, not written in the scene
            // file: it is the one entry that must exist in every scene, and a
            // user who deleted it from the file would have no way back to the
            // editor. It also means the editor is reachable from the surface it
            // edits, which is the reason this whole change exists.
            fill();
            if (position is { } point)
            {
                flyout.ShowAt(anchor,
                    new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = point });
            }
            else
            {
                flyout.ShowAt(anchor);
            }

            void fill()
            {
                flyout.Items.Clear();
                var plan = PlanScene(scene);
                var appOwned = MpvMenuLocalizer.CollectOwnedCommands(plan);
                FillSceneItems(scene, flyout, flyout.Items, plan, state, appOwned);

                // A11: the edit tail is opt-in. With the default off, no
                // divider is left behind either; the advanced entry lives in
                // Settings > Shortcuts & actions > Menu management.
                if (!AppContext.AppSetting.ShowSceneMenuEditEntry)
                {
                    return;
                }

                if (flyout.Items.Count > 0)
                {
                    flyout.Items.Add(new MenuFlyoutSeparator());
                }

                var edit = new MenuFlyoutItem
                {
                    Text = string.Format(AppContext.AppLang.SceneEditThisMenu, SceneKindLabel(scene)),
                };
                AutomationProperties.SetName(edit, edit.Text);
                ToolTipService.SetToolTip(edit, SceneMenuStore.Instance.HasUserOverride(scene)
                    ? AppContext.AppLang.SceneStatusCustomized
                    : AppContext.AppLang.SceneStatusDefault);
                edit.Click += (_, _) => ShowSceneMenuEditorWindow(scene);
                flyout.Items.Add(edit);
            }

            _openScene = new OpenScene(scene, target => fill());
        }

        /// <summary>Scene name for the "edit this menu" caption.</summary>
        private static string SceneKindLabel(SceneKind scene)
        {
            var lang = AppContext.AppLang;
            return scene switch
            {
                SceneKind.PlayerView => lang.ScenePlayerView,
                SceneKind.LibraryCard => lang.SceneLibraryCard,
                SceneKind.MusicPage => lang.SceneMusicPage,
                SceneKind.Queue => lang.SceneQueue,
                _ => SceneKindNames.ToWire(scene),
            };
        }

        /// <summary>
        /// The scene whose menu is on screen, or null.
        ///
        /// <para>Kept so a component switch can rebuild the menu it is in: the
        /// flyout has no idea which of the four scenes it belongs to, and the
        /// same switch can appear in more than one. Cleared on close, which is
        /// also what stops a stale target being reused — the card menu outlives
        /// the card it points at, so "which entry was this for" has to die with
        /// the menu.</para>
        /// </summary>
        private OpenScene? _openScene;

        private sealed record OpenScene(SceneKind Scene, Action<MenuFlyout> Fill);

        private void SceneFlyout_Closed(object? sender, object e) => _openScene = null;

        // -------------------------------------------------------------- fill

        /// <summary>
        /// Fills <paramref name="target"/> from a plan.
        ///
        /// <para><paramref name="state"/> is asked per node, so the surface can
        /// hide or disable what this target cannot do. A hidden entry takes its
        /// neighbouring separator with it, for the reason the planner does: a
        /// divider with nothing on one side is the visible trace of an entry
        /// that exists in the file and did not render.</para>
        /// </summary>
        private void FillSceneItems(
            SceneKind scene,
            MenuFlyout flyout,
            IList<MenuFlyoutItemBase> target,
            IReadOnlyList<SceneMenuNode> nodes,
            Func<SceneMenuNode, SceneItemState> state,
            IReadOnlySet<string>? appOwned = null)
        {
            var pendingSeparator = false;

            foreach (var node in nodes)
            {
                if (node.Kind == SceneNodeKind.Separator)
                {
                    if (target.Count > 0)
                    {
                        pendingSeparator = true;
                    }
                    continue;
                }

                if (node.Kind == SceneNodeKind.Dynamic)
                {
                    var added = FillDynamicBlock(scene, target, node.Block, appOwned);
                    if (added == 0)
                    {
                        // Nothing to place (no disc, no script menu): drop the
                        // divider that was queued for it.
                        pendingSeparator = false;
                        continue;
                    }

                    if (pendingSeparator)
                    {
                        target.Insert(target.Count - added, new MenuFlyoutSeparator());
                        pendingSeparator = false;
                    }
                    continue;
                }

                if (node.Kind == SceneNodeKind.ComponentSwitch)
                {
                    // Handled before the surface is asked, deliberately: no
                    // surface can answer "is this shader switched on", and the
                    // surface callbacks return SceneItemState.Shown for anything
                    // they do not recognise. Asking them is how every switch in
                    // all four menus came out enabled, unticked and clickable
                    // regardless of the component layer.
                    var (kind, switchState) = SceneComponentSwitchState.Plan(
                        FindSceneComponent(node), _sceneComponentError,
                        AppContext.AppLang.ComponentsChainHelp);

                    if (kind != SceneComponentSwitchState.Render.Switch)
                    {
                        if (kind == SceneComponentSwitchState.Render.Unavailable)
                        {
                            // Say it once per menu, not once per switch: the
                            // reason is the same for all of them, and a column of
                            // identical dead rows is noise.
                            if (!_sceneComponentErrorShown)
                            {
                                _sceneComponentErrorShown = true;
                                if (pendingSeparator)
                                {
                                    target.Add(new MenuFlyoutSeparator());
                                    pendingSeparator = false;
                                }
                                target.Add(UnavailableComponentEntry(switchState.Reason!));
                            }
                        }
                        else
                        {
                            // Configured, but the layer lists no such switchable
                            // component (uninstalled, or no longer a shader). The
                            // entry stays in the file; leave a trace so its
                            // absence here is explainable.
                            _logger.Warn(
                                "scene menu switch dropped, component not switchable, id={0}",
                                node.ComponentId);
                        }
                        continue;
                    }

                    if (pendingSeparator)
                    {
                        target.Add(new MenuFlyoutSeparator());
                        pendingSeparator = false;
                    }
                    target.Add(BuildComponentSwitch(flyout, node, switchState));
                    continue;
                }

                var nodeState = state(node);
                if (nodeState.Hidden)
                {
                    continue;
                }

                if (node.Kind == SceneNodeKind.Submenu)
                {
                    var sub = new MenuFlyoutSubItem { Text = node.Text, IsEnabled = nodeState.Enabled };
                    AutomationProperties.SetName(sub, node.Text);
                    if (!nodeState.Enabled && !string.IsNullOrEmpty(nodeState.Reason))
                    {
                        ToolTipService.SetToolTip(sub, nodeState.Reason);
                        AutomationProperties.SetHelpText(sub, nodeState.Reason);
                    }
                    ApplySceneIcon(sub, node);
                    FillSceneItems(scene, flyout, sub.Items, node.Children, state, appOwned);
                    if (sub.Items.Count == 0)
                    {
                        // Every child was suppressed: drop the submenu and any
                        // separator queued in front of it.
                        pendingSeparator = false;
                        continue;
                    }

                    if (pendingSeparator)
                    {
                        target.Add(new MenuFlyoutSeparator());
                        pendingSeparator = false;
                    }
                    target.Add(sub);
                    continue;
                }

                if (pendingSeparator)
                {
                    target.Add(new MenuFlyoutSeparator());
                    pendingSeparator = false;
                }

                var item = new MenuFlyoutItem
                {
                    Text = node.Text,
                    IsEnabled = nodeState.Enabled,
                };
                ApplySceneIcon(item, node);
                if (!string.IsNullOrEmpty(nodeState.Reason))
                {
                    ToolTipService.SetToolTip(item, nodeState.Reason);
                    AutomationProperties.SetHelpText(item, nodeState.Reason);
                }
                AutomationProperties.SetName(item, node.Text);

                var captured = node;
                item.Click += (_, _) => RunSceneAction(captured);
                target.Add(item);
            }
        }

        private static void ApplySceneIcon(MenuFlyoutItemBase item, SceneMenuNode node)        {
            if (string.IsNullOrWhiteSpace(node.Icon))
            {
                return;
            }

            var icon = new FontIcon { Glyph = node.Icon };
            switch (item)
            {
                case MenuFlyoutItem leaf:
                    leaf.Icon = icon;
                    break;
                case MenuFlyoutSubItem sub:
                    sub.Icon = icon;
                    break;
            }
        }

        /// <summary>
        /// One component switch. A <see cref="ToggleMenuFlyoutItem"/> so the
        /// tick is a state the shell draws, and its <c>IsChecked</c> is the
        /// saved preference — the same value the click writes. See
        /// <see cref="SceneComponentSwitchState"/> for why it is not the live
        /// chain state, and for how "switched on but not running" is said
        /// instead of drawn.
        /// </summary>
        private MenuFlyoutItemBase BuildComponentSwitch(
            MenuFlyout flyout,
            SceneMenuNode node,
            SceneItemState state)
        {
            var item = new ToggleMenuFlyoutItem
            {
                Text = node.Text,
                IsChecked = state.Checked,
                IsEnabled = state.Enabled,
            };

            if (!string.IsNullOrEmpty(state.Reason))
            {
                ToolTipService.SetToolTip(item, state.Reason);
                AutomationProperties.SetHelpText(item, state.Reason);
            }

            AutomationProperties.SetName(item, node.Text);

            var captured = node;
            item.Click += async (_, _) => await ToggleSceneComponentAsync(flyout, captured);
            return item;
        }

        // ------------------------------------------------------ component state

        /// <summary>
        /// Re-reads the component layer into <see cref="_sceneComponentStates"/>.
        ///
        /// <para><b>Why a snapshot and not a per-node await.</b> The fill runs
        /// synchronously inside <see cref="MenuFlyout"/>'s show call; awaiting
        /// there would show an empty menu and fill it a frame later. The read
        /// happens on the page's load and after every switch click, which are
        /// the only moments the chain changes from this page.</para>
        ///
        /// <para><b>Why it does not await its own completion for the caller.</b>
        /// It is called from the open path, which cannot wait. The call is
        /// serialised so a burst of right-clicks does not stack reads, and the
        /// answer is applied on the UI thread on arrival.</para>
        /// </summary>
        private void ReadSceneComponentStates()
        {
            if (_sceneComponentReadInFlight)
            {
                return;
            }

            _sceneComponentReadInFlight = true;
            _ = ReadSceneComponentStatesAsync();
        }

        private async Task ReadSceneComponentStatesAsync()
        {
            try
            {
                var (rows, error) = await _sceneComponents.TryGetInstalledAsync();
                var map = new Dictionary<string, SceneComponentState>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in rows)
                {
                    map[row.Id] = row;
                }

                _sceneComponentStates = map;
                _sceneComponentError = error;
            }
            finally
            {
                _sceneComponentReadInFlight = false;
            }
        }

        /// <summary>
        /// The one row that stands in for every switch when the component layer
        /// could not be read. Dead, with the layer's own message: a menu that
        /// silently omitted the switches would be indistinguishable from one
        /// whose file never had them.
        /// </summary>
        private static MenuFlyoutItem UnavailableComponentEntry(string reason)
        {
            var item = new MenuFlyoutItem
            {
                Text = AppContext.AppLang.SceneInstalledComponents,
                IsEnabled = false,
            };
            AutomationProperties.SetName(item, item.Text);
            ToolTipService.SetToolTip(item, reason);
            AutomationProperties.SetHelpText(item, reason);
            return item;
        }

        /// <summary>
        /// The component a switch node names, as the layer reported it.
        ///
        /// <para>Null means "the layer does not list it", which the fill path
        /// treats as either hidden (a completed read) or an error row (a failed
        /// read). That is why the first read is primed on load: before it
        /// completes, a switch would look uninstalled, which is a different
        /// fact.</para>
        /// </summary>
        private SceneComponentState? FindSceneComponent(SceneMenuNode node) =>
            node.ComponentId is { Length: > 0 } id
                && _sceneComponentStates.TryGetValue(id, out var state)
                    ? state
                    : null;

        // ---------------------------------------------------------- dispatch

        /// <summary>
        /// Runs what a scene entry says to run. Same shape as the menu bar's
        /// click path: an action goes to the registry, a command goes to mpv, and
        /// an entry with neither is reported as the failure it is.
        /// </summary>
        private async void RunSceneAction(SceneMenuNode node)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(node.Action))
                {
                    if (_sceneActions.TryGetValue(node.Action, out var handler))
                    {
                        await handler(node);
                    }
                    else
                    {
                        OnException(new InvalidOperationException(
                            $"Unknown scene action: {node.Action}"));
                    }
                    return;
                }

                if (!string.IsNullOrWhiteSpace(node.MpvCommand))
                {
                    // The advanced escape hatch, kept from the existing editor:
                    // whatever the user typed goes to mpv unchanged.
                    await _mediaPlayer.RunCommandAsync(node.MpvCommand);
                    return;
                }

                OnException(new InvalidOperationException(
                    $"Scene menu item '{node.Id}' has no action or command."));
            }
            catch (Exception ex)
            {
                OnException(ex);
            }
        }

        // ---------------------------------------------------------- switches

        /// <summary>
        /// Flips one component through the shared runtime, then rebuilds the open
        /// flyout from the new truth.
        ///
        /// <para>The rebuild re-plans the whole scene instead of flipping the one
        /// item in place: the chain transaction can reorder, refuse or roll back,
        /// and a menu showing what we hoped rather than what happened is exactly
        /// the defect this entry exists to avoid. It re-reads the component layer
        /// first for the same reason — after a refusal or a rollback the saved
        /// preference is not what we asked for.</para>
        ///
        /// <para><b>The write is <c>Enabled</c>, and the tick is <c>Enabled</c></b>
        /// — the same value, so a control cannot say one thing and write another.
        /// <c>Active</c> (is it in the live chain) is a separate question and is
        /// reported, not toggled: with mpv on a software backend it is false
        /// while the preference is perfectly on, and no click in this menu can
        /// change that.</para>
        /// </summary>
        private async Task ToggleSceneComponentAsync(MenuFlyout flyout, SceneMenuNode node)
        {
            var componentId = node.ComponentId;
            if (string.IsNullOrEmpty(componentId))
            {
                return;
            }

            try
            {
                // Ask the layer now rather than trusting the snapshot: the menu
                // can be open while a component finishes installing, or while a
                // second window's switch changes the same component.
                await ReadSceneComponentStatesAsync();

                if (_sceneComponentError is { } readError)
                {
                    // The layer could not answer this time. Saying so beats both
                    // "not installed" (false) and a write attempted on a state we
                    // do not have.
                    OnException(new InvalidOperationException(readError));
                    return;
                }

                var state = FindSceneComponent(node);
                if (state is null)
                {
                    OnException(new InvalidOperationException(
                        AppContext.AppLang.ComponentsNotInstalled));
                    return;
                }

                if (!state.CanToggle)
                {
                    // Refuse before writing, with the component layer's own
                    // reason. "glsl-shaders is managed by a manual mpv.conf
                    // entry. Change it in the configuration first." is
                    // actionable; a failed write is not.
                    OnException(new InvalidOperationException(
                        state.UnavailableReason ?? AppContext.AppLang.ComponentsUnavailable));
                    return;
                }

                await _sceneComponents.SetEnabledAsync(componentId, !state.Enabled);
            }
            catch (Exception ex)
            {
                // ChangePreferenceAsync has already rolled the chain back, and
                // its message is localized and specific. Show it unchanged.
                OnException(ex);
            }

            // Re-read before refilling so the rebuilt menu shows the outcome
            // (including a rollback), not the intent.
            try
            {
                await ReadSceneComponentStatesAsync();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "scene menu could not re-read component states after a switch");
            }

            _openScene?.Fill(flyout);
        }
    }
}
