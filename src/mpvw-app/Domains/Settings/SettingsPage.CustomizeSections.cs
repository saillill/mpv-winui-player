using mpv_winui.Domains.Settings.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The folder list the customize tree renders for one category. Kept apart from
/// the WinUI tree-building partial so the layout host exercises the same
/// ordering rules as the shipped page.
/// </summary>
public sealed partial class SettingsPage
{
    /// <summary>
    /// Folders of a category, in display order, with their display names.
    ///
    /// Keyed by the stable category key rather than by its caption: a category
    /// the user renamed no longer matches its built-in text, and looking a
    /// user-created folder up by caption is what would silently drop it from
    /// the tree.
    /// </summary>
    private List<(string Id, string Caption, bool IsCustom)> SectionsOf(string categoryKey)
    {
        var result = new List<(string, string, bool)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Rows carry the caption the category shows, which is the renamed one
        // when the user renamed it — RenameCategoryRows keeps the two in step.
        var categoryCaption = CategoryCaptionForKey(categoryKey);

        foreach (var option in Settings.Where(o => string.Equals(o.Category, categoryCaption, StringComparison.Ordinal)))
        {
            if (option.SectionId is not { } id || !seen.Add(id))
            {
                continue;
            }

            // A folder the layout holds is one the user made; a built-in folder
            // has no record there. Testing the id instead of the caption is what
            // keeps a *renamed* built-in folder from looking user-made — and
            // therefore from being offered a delete it must never have.
            var isCustom = _layout.FindSection(id) is not null;

            // A column is a pane-only grouping: it must not become a tree node,
            // or "keep it out of the sidebar" would be exactly what it fails to
            // do. It is still filtered out of `seen` above so the second pass
            // does not add it back either.
            if (isCustom && _layout.FindSection(id)?.PaneOnly == true)
            {
                continue;
            }

            var caption = SectionDisplayName(id, option.Section ?? string.Empty);
            result.Add((id, caption, isCustom));
        }

        // A folder the user created but which holds nothing has no row to be
        // discovered from, so it is appended from the stored list.
        foreach (var section in _layout.CustomSections)
        {
            if (section.PaneOnly
                || !string.Equals(SectionPresentationCategory(section.Id), categoryKey, StringComparison.Ordinal)
                || !seen.Add(section.Id))
            {
                continue;
            }

            result.Add((section.Id, section.DisplayFor(ActiveLanguageKey), true));
        }

        return result;
    }
}
