using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Menu.Scene;

/// <summary>What one planned scene entry renders as.</summary>
public enum SceneNodeKind
{
    Separator,
    Submenu,
    Command,
    ComponentSwitch,

    /// <summary>A live block built at open time; see <see cref="SceneMenuNode.Block"/>.</summary>
    Dynamic,
}

/// <summary>The live blocks a scene can place. See <see cref="SceneMenuItem.Dynamic"/>.</summary>
public static class SceneDynamicBlocks
{
    /// <summary>mpv's script-published menu (<c>menu-data</c>).</summary>
    public const string MpvMenu = "mpv-menu";

    /// <summary>Blu-ray title and chapter sections, while a disc is playing.</summary>
    public const string DiscMenu = "disc-menu";

    /// <summary>Live values for the player view's stateful entries. These are
    /// markers in the scene file, not fixed captions: the page reads the
    /// current truth each time the flyout opens.</summary>
    public const string PlayerSpeed = "player-speed";
    public const string PlayerChapters = "player-chapters";
    public const string PlayerRepeatMode = "player-repeat-mode";
    public const string PlayerAbLoop = "player-ab-loop";
    public const string PlayerVideoTracks = "player-video-tracks";
    public const string PlayerAudioTracks = "player-audio-tracks";
    public const string PlayerSubtitleTracks = "player-subtitle-tracks";
    public const string PlayerAspect = "player-aspect";
    public const string PlayerRotate = "player-rotate";

    /// <summary>Named-playlist destinations for the current card, song or queue row.</summary>
    public const string PlaylistDestinations = "playlist-destinations";

    public static bool IsKnown(string? value) => value is
        MpvMenu or DiscMenu or
        PlayerSpeed or PlayerChapters or PlayerRepeatMode or PlayerAbLoop or
        PlayerVideoTracks or PlayerAudioTracks or PlayerSubtitleTracks or
        PlayerAspect or PlayerRotate or PlaylistDestinations;
}

/// <summary>
/// One entry of a scene menu, resolved to what the surface should draw.
///
/// <para>Produced by <see cref="SceneMenuPlanner"/> and consumed by the four
/// surfaces. The split exists so the rules that can be wrong on their own —
/// ordering, hidden, separator collapsing, unknown-action dropping, label
/// resolution — are a pure function over data, and are asserted without a
/// window. Nothing here touches WinUI.</para>
/// </summary>
public sealed record SceneMenuNode(
    SceneNodeKind Kind,
    string? Id,
    string Text,
    string? Icon,
    string? Action,
    string? MpvCommand,
    string? ComponentId,
    IReadOnlyList<SceneMenuNode> Children)
{
    /// <summary>Set only for <see cref="SceneNodeKind.Dynamic"/>.</summary>
    public string? Block { get; init; }

    public static SceneMenuNode Separator() =>
        new(SceneNodeKind.Separator, null, "", null, null, null, null, []);

    public static SceneMenuNode DynamicBlock(string block) =>
        new(SceneNodeKind.Dynamic, null, "", null, null, null, null, []) { Block = block };
}

/// <summary>
/// Turns a scene's entry list into the nodes a surface draws.
///
/// <para><b>What it guarantees, and why each one is here:</b></para>
/// <list type="bullet">
/// <item><b>Order is the file's order.</b> The request asks for sorting, and
/// the only sorting that survives a restart is the one written in the file, so
/// the planner never reorders. (The mpv-menu side of this app forbids UI-side
/// reordering for the same reason.)</item>
/// <item><b>Hidden entries are dropped, not rendered.</b> They stay in the file
/// — that is the reversible half of hide/remove.</item>
/// <item><b>No leading, trailing or doubled separators.</b> An entry that is
/// dropped for any reason takes its neighbouring separator with it, which is
/// the same rule the menu bar's builder follows; without it, hiding one entry
/// leaves a visible gap where an entry used to be.</item>
/// <item><b>An entry with no action, no command and no component is dropped.</b>
/// A submenu left with nothing in it is dropped too, rather than opening on an
/// empty box.</item>
/// <item><b>An unknown action is dropped with a reason.</b> A scene file from a
/// newer build, or a hand edit with a typo, must not throw on right-click.</item>
/// </list>
/// </summary>
public static class SceneMenuPlanner
{
    /// <summary>
    /// Plans one scene level.
    /// </summary>
    /// <param name="items">The scene's entries, in file order.</param>
    /// <param name="resolveLabel">AppLang property name → caption. Returns null
    /// when the key is unknown, which drops the entry: a menu item captioned
    /// "MusicLyricSearch" is worse than one that is missing.</param>
    /// <param name="isKnownAction">Whether the surface can run this action id.</param>
    /// <param name="onDropped">Optional: called with (id, reason) for every
    /// dropped entry. The page logs these; the tests assert them.</param>
    public static IReadOnlyList<SceneMenuNode> Plan(
        IReadOnlyList<SceneMenuItem> items,
        Func<string, string?> resolveLabel,
        Func<string, bool> isKnownAction,
        Action<string, string>? onDropped = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(resolveLabel);
        ArgumentNullException.ThrowIfNull(isKnownAction);

        var planned = new List<SceneMenuNode>();
        var pendingSeparator = false;

        foreach (var item in items)
        {
            if (item is null)
            {
                continue;
            }

            if (item.Separator)
            {
                // Only meaningful once something is on screen to divide.
                if (planned.Count > 0)
                {
                    pendingSeparator = true;
                }
                continue;
            }

            if (item.Hidden)
            {
                continue;
            }

            var id = item.Id ?? item.Action ?? item.ComponentId ?? item.Dynamic ?? item.Label ?? "?";

            // A live block: the entry is a place marker, so only its position
            // and its own visibility are configurable.
            if (!string.IsNullOrWhiteSpace(item.Dynamic))
            {
                if (!SceneDynamicBlocks.IsKnown(item.Dynamic))
                {
                    onDropped?.Invoke(id, "unknown dynamic block " + item.Dynamic);
                    continue;
                }

                if (pendingSeparator)
                {
                    planned.Add(SceneMenuNode.Separator());
                    pendingSeparator = false;
                }

                planned.Add(SceneMenuNode.DynamicBlock(item.Dynamic));
                continue;
            }

            // A submenu is a container: its children decide whether it survives.
            if (item.Children is { Count: > 0 } children)
            {
                var text = ResolveText(item, resolveLabel, onDropped, id);
                if (text is null)
                {
                    continue;
                }

                var sub = Plan(children, resolveLabel, isKnownAction, onDropped);
                if (sub.Count == 0)
                {
                    onDropped?.Invoke(id, "empty submenu");
                    continue;
                }

                if (pendingSeparator)
                {
                    planned.Add(SceneMenuNode.Separator());
                    pendingSeparator = false;
                }

                planned.Add(new SceneMenuNode(
                    SceneNodeKind.Submenu, item.Id, text, item.Icon, item.Action, item.MpvCommand,
                    item.ComponentId, sub));
                continue;
            }

            // A component switch resolves its caption from the catalog name, so
            // its own label is optional; everything else needs a caption.
            var isSwitch = !string.IsNullOrWhiteSpace(item.ComponentId);
            var leafText = isSwitch
                ? (item.LabelKey is not null || item.Label is not null
                    ? ResolveText(item, resolveLabel, onDropped, id)
                    : string.Empty)
                : ResolveText(item, resolveLabel, onDropped, id);
            if (leafText is null)
            {
                continue;
            }

            if (isSwitch)
            {
                if (pendingSeparator)
                {
                    planned.Add(SceneMenuNode.Separator());
                    pendingSeparator = false;
                }

                planned.Add(new SceneMenuNode(
                    SceneNodeKind.ComponentSwitch, item.Id, leafText, item.Icon, null, null,
                    item.ComponentId, []));
                continue;
            }

            if (!string.IsNullOrWhiteSpace(item.Action) && !isKnownAction(item.Action))
            {
                onDropped?.Invoke(id, "unknown action " + item.Action);
                continue;
            }

            var hasCommand = !string.IsNullOrWhiteSpace(item.MpvCommand);
            if (string.IsNullOrWhiteSpace(item.Action) && !hasCommand)
            {
                onDropped?.Invoke(id, "no action, command or component");
                continue;
            }

            if (pendingSeparator)
            {
                planned.Add(SceneMenuNode.Separator());
                pendingSeparator = false;
            }

            planned.Add(new SceneMenuNode(
                SceneNodeKind.Command, item.Id, leafText, item.Icon, item.Action, item.MpvCommand,
                null, []));
        }

        // A separator queued at the end of a level has nothing to divide.
        return planned;
    }

    private static string? ResolveText(
        SceneMenuItem item,
        Func<string, string?> resolveLabel,
        Action<string, string>? onDropped,
        string id)
    {
        if (!string.IsNullOrWhiteSpace(item.LabelKey))
        {
            var text = resolveLabel(item.LabelKey);
            if (text is null)
            {
                onDropped?.Invoke(id, "unknown labelKey " + item.LabelKey);
            }
            return text;
        }

        if (!string.IsNullOrWhiteSpace(item.Label))
        {
            return item.Label;
        }

        onDropped?.Invoke(id, "no label");
        return null;
    }
}
