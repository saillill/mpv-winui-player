using Microsoft.UI.Xaml;
using mpv_winui.Domains.Settings.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// One row of a designed settings page.
///
/// <para>A row is either a real <see cref="Option"/> (the page renders it with
/// the same editor the classic list would, so the value, the setter and the
/// dependency gate are one implementation) or a navigational row that opens
/// another page (<see cref="NavigationTag"/>). The distinction is carried by the
/// data rather than by the template: a row with a tag is a link, a row with a
/// setting is a control.</para>
///
/// <para><see cref="Key"/> is what the coverage check compares against the
/// option tree. It is required even for a navigation row -- the row's identity
/// has to be checkable, or a page can lose a row and still look finished. A
/// navigation row's key is the address of the page it opens, never a caption, so
/// a language switch or a reordered layout cannot break the link.</para>
/// </summary>
internal sealed class SettingsShellItem
{
    /// <summary>The option key this row owns, or the address of the page it opens.</summary>
    public required string Key { get; init; }

    /// <summary>The row's option, when the row edits a value.</summary>
    public Option? Setting { get; init; }

    /// <summary>Captions for a row that has no option behind it (navigation rows, actions).</summary>
    public string? Caption { get; init; }

    public string? Description { get; init; }

    /// <summary>Segoe Fluent Icons glyph, drawn on a row that opens something or names a feature.</summary>
    public string? Glyph { get; init; }

    /// <summary>Address of the page this row opens. Null means the row edits in place.</summary>
    public object? NavigationTag { get; init; }

    /// <summary>
    /// A body drawn by the page instead of a standard editor: the shader chain
    /// list is the one row whose editor is a list, not a control.
    /// </summary>
    public Func<UIElement>? CustomContent { get; init; }

    /// <summary>
    /// True when this row's value can be put back to its default, which is what
    /// the row's context menu offers. Resetting one row is the narrowest scope
    /// the redesign keeps: a page and the whole store are reset from the page's
    /// own menu with a confirmation.
    /// </summary>
    public bool CanReset { get; init; }

    /// <summary>
    /// True when this row's editor needs the card's full width under its label
    /// even though its type would normally fit the right-hand column. The filter
    /// graph is the case: a lavfi expression is longer than any inline box.
    /// </summary>
    public bool Wide { get; init; }

    internal string TitleText => Caption ?? Setting?.Label ?? string.Empty;

    internal string? DescriptionText => Description ?? Setting?.Description;
}

/// <summary>
/// A captioned group of rows.
///
/// Parameter groups share one surface. Collections own their native surface,
/// and projected pages keep disclosure only for dependent controls.
/// </summary>
internal sealed class SettingsShellGroup
{
    /// <summary>Empty for a group that needs no caption (one card, or the page's own subject).</summary>
    public required string Caption { get; init; }

    public required IReadOnlyList<SettingsShellItem> Items { get; init; }

    /// <summary>Optional one-line note under the group (a data source, a caveat).</summary>
    public string? Note { get; init; }

    /// <summary>True when the rows live behind a header with this caption.</summary>
    public bool IsExpander { get; init; }

    /// <summary>Initial state of a retained disclosure.</summary>
    public bool DefaultExpanded { get; init; }
}

/// <summary>A designed page: ordered groups of rows.</summary>
internal sealed class SettingsShellPage
{
    /// <summary>
    /// The page's name for assistive technology. It is deliberately NOT drawn:
    /// the breadcrumb above the page already names it, and a second heading with
    /// the same word (plus a "video settings" caption under it) is the repeated
    /// title this round removed.
    /// </summary>
    public required string Title { get; init; }

    public required IReadOnlyList<SettingsShellGroup> Groups { get; init; }

    // Only reviewed parameter groups opt in. Controls with their own surface stay independent.
    public bool ContinuousGroups { get; init; }

    /// <summary>Every option key this page renders, in order, for the coverage check.</summary>
    internal IEnumerable<string> Keys => Groups
        .SelectMany(group => group.Items)
        .Select(item => item.Key);
}
