using System.Collections.Generic;

namespace mpv_winui.Domains.Menu.Scene;

/// <summary>
/// One entry of a scene's right-click menu (<c>Menus/menus.scenes.json</c>, or
/// the user's copy in the mpv config directory).
///
/// <para>Shaped like <see cref="MenuDefinition"/> on purpose — same label
/// resolution, same action/command split, same separators and submenus — so the
/// editor, the checks and the reader only have to learn one shape. Three things
/// are scene-only:</para>
///
/// <list type="bullet">
/// <item><see cref="Hidden"/>: keep but do not render (the reversible half of
/// "hide/remove").</item>
/// <item><see cref="ComponentId"/>: render as a live switch for an installed
/// component / shader rather than as a plain command.</item>
/// <item>Values are <em>not</em> validated against a whitelist at load time.
/// An unknown action is dropped when the menu is built (with a log line), the
/// way the menu bar drops one, so a scene file written by a newer build does
/// not take the whole menu down on an older one.</item>
/// </list>
/// </summary>
public sealed class SceneMenuItem
{
    public string? Id { get; set; }

    /// <summary>AppLang property name that holds the localized label.</summary>
    public string? LabelKey { get; set; }

    /// <summary>Verbatim caption. Used when <see cref="LabelKey"/> is absent —
    /// this is how a hand-written advanced entry names itself.</summary>
    public string? Label { get; set; }

    /// <summary>Optional FontIcon glyph (Fluent System Icons codepoint).</summary>
    public string? Icon { get; set; }

    /// <summary>App action id, dispatched through the player page's registry.</summary>
    public string? Action { get; set; }

    /// <summary>Raw mpv command — the advanced escape hatch, kept from the
    /// existing editor's command box.</summary>
    public string? MpvCommand { get; set; }

    /// <summary>Present but not rendered. See the type remarks.</summary>
    public bool Hidden { get; set; }

    /// <summary>Catalog id of the component this entry switches on and off.</summary>
    public string? ComponentId { get; set; }

    /// <summary>
    /// A block whose contents are built at open time rather than configured.
    ///
    /// <para>Two exist: <c>mpv-menu</c> — the entries mpv's own scripts publish
    /// through <c>menu-data</c> — and <c>disc-menu</c> — the Blu-ray title and
    /// chapter sections. Both are live data (they change with the file that is
    /// playing), so they cannot be a list of fixed entries; what the scene
    /// configures is <em>where they appear</em>. Placing the marker is how the
    /// request's "keep the dynamic mpv menu" and "the scene's order is the
    /// user's" both hold: move the marker to move the block, omit it to leave
    /// the block out.</para>
    ///
    /// <para>An unknown value is dropped with a reason, the way an unknown
    /// action is.</para>
    /// </summary>
    public string? Dynamic { get; set; }

    public bool Separator { get; set; }

    public List<SceneMenuItem>? Children { get; set; }
}
