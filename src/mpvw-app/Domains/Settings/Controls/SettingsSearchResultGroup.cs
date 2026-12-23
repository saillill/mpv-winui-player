using Microsoft.UI.Xaml;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Settings.Controls;

/// <summary>
/// A live search-result group: one truthful path followed by the real
/// <see cref="Option"/> instances that matched under it. Rendering these keeps
/// every ordinary row directly editable while the path is a separate, optional
/// navigation target.
/// </summary>
internal sealed record SettingsSearchResultGroup(
    SettingsSearchPath Path,
    IReadOnlyList<Option> Options);

/// <summary>
/// The visual separator of one search-result group. It is deliberately not a
/// settings card: the compact path caption sits above the existing card rows,
/// so there is no second nested interactive surface. A non-navigable path is
/// drawn as plain text (the matching rows remain editable in place).
/// </summary>
public sealed class SearchPathHeaderItem
{
    public string DisplayText { get; init; } = string.Empty;

    public bool CanNavigate { get; init; }

    public string AccessibleName { get; init; } = string.Empty;

    public Visibility NavigateVisibility =>
        CanNavigate ? Visibility.Visible : Visibility.Collapsed;

    public Visibility DirectVisibility =>
        CanNavigate ? Visibility.Collapsed : Visibility.Visible;

    internal SettingsSearchPath Path { get; init; } =
        new(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, false, false);

    internal string TargetKey { get; init; } = string.Empty;

    internal static SearchPathHeaderItem From(
        SettingsSearchPath path, string targetKey, string openDetails)
    {
        var text = path.DisplayText;
        var open = string.IsNullOrWhiteSpace(openDetails) ? string.Empty : $" · {openDetails}";
        return new SearchPathHeaderItem
        {
            DisplayText = text,
            CanNavigate = path.CanNavigate,
            AccessibleName = path.CanNavigate ? text + open : text,
            Path = path,
            TargetKey = targetKey,
        };
    }
}
