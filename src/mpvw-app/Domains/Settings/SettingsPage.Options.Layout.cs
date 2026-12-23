using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Domains.Settings.Layout;
using System;
using System.Collections.Generic;
using System.Linq;

namespace mpv_winui.Domains.Settings;

/// <summary>
/// The customizable-settings half of the page: merges the user's
/// settings-layout.json into the code-defined option tree, and exposes the
/// operations the inline customize mode performs (reorder, hide, restore
/// default, rename, raw mpv key/value).
/// </summary>
public sealed partial class SettingsPage
{
    private SettingsLayout _layout = SettingsLayoutStore.Load();

    /// <summary>Loaded customization; shared with <see cref="OptionListControl"/>.</summary>
    internal SettingsLayout Layout => _layout;

    /// <summary>
    /// True while the inline customize mode is on. The list then renders the
    /// edit template (drag handle, editable fields, delete menu) instead of the
    /// value controls, and hidden rows stay visible so they can be restored.
    /// </summary>
    private bool _customizeMode;

    /// <summary>Merges stored customization into the freshly built option tree.</summary>
    private void ApplyLayout(List<Option> options)
    {
        if (_layout.IsEmpty)
        {
            return;
        }

        var language = ActiveLanguageKey;

        foreach (var option in options)
        {
            if (!_layout.Entries.TryGetValue(option.Key, out var entry))
            {
                continue;
            }

            // Renames are stored as an override, never written into the
            // language files: the built-in caption keeps changing with the UI
            // language underneath, and this simply wins when it applies.
            // A null result means "no override for this language", so the
            // built-in text stands; an empty string is a deliberate blank.
            if (LabelOverrides.ResolveLabel(entry, language) is { } label)
            {
                option.Label = label;
            }

            if (LabelOverrides.ResolveDescription(entry, language) is { } description)
            {
                option.Description = description;
            }

            // Hidden rows are filtered out of the normal list by IsVisible; the
            // customize mode can list them again (behind its "show hidden"
            // toggle) so they can be brought back. The caption is refreshed
            // here rather than with the rest of the page because the hide flag
            // is applied after that pass, and the entry has to read "show
            // again" the moment the row is known to be hidden.
            if (entry.Hidden)
            {
                option.IsVisible = false;
                option.IsHiddenByUser = true;
                option.Edit.Refresh(hiddenByUser: true);
            }
        }

        if (_layout.Order.Count == 0)
        {
            return;
        }

        // Rank by the stored order. Anything unlisted inherits int.MaxValue and
        // so keeps its built-in relative position.
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < _layout.Order.Count; i++)
        {
            rank[_layout.Order[i]] = i;
        }

        int RankOf(Option option) =>
            rank.TryGetValue(option.Key, out var r) ? r : int.MaxValue;

        // The reorder is applied WITHIN each section, and each section is put
        // back together as one contiguous run.
        //
        // It used to be a single flat sort over the whole list, which was wrong
        // in a way that only appeared after a drag. `_layout.Order` is the drag
        // order of every row on a page, captured as one flat list; sorting
        // globally by it lets a row dragged across a section boundary land
        // between two rows of another section, so the category's rows stop being
        // grouped by section. Nothing downstream expects that -- the overview
        // walks the list and emits a card each time it enters a section, so an
        // interleaved list produced the same card two or three times at the
        // wrong places. That is what "the cards turn chaotic after a couple of
        // drags" was.
        //
        // Grouping also repairs a layout file already saved in that state: the
        // rows of one section are pulled back together however they were stored.
        // Section ORDER is not decided here -- _layout.SectionOrder owns that,
        // applied by the section pass -- so this leaves the built-in section
        // sequence alone and settles only the rows inside each section. Moving a
        // row to a different section is a separate gesture (dropping it on a
        // folder), which rewrites the row's Section rather than its rank, and is
        // why scoping this to the row's own section is the right reading.
        var runs = options
            .Select((option, index) => (option, index))
            .GroupBy(x => (x.option.Category, x.option.Section))
            .OrderBy(g => g.Min(x => x.index))
            .Select(g => g
                .OrderBy(x => RankOf(x.option))
                .ThenBy(x => x.index)
                .Select(x => x.option)
                .ToList())
            .ToList();

        options.Clear();
        foreach (var run in runs)
        {
            options.AddRange(run);
        }
    }

    /// <summary>
    /// UI language overrides are keyed against, normalized so a missing or
    /// malformed setting cannot silently match nothing.
    /// </summary>
    private static string ActiveLanguageKey
    {
        get
        {
            var language = AppContext.AppSetting.CurrentLanguage;
            return string.IsNullOrWhiteSpace(language) ? "en-US" : language;
        }
    }

    /// <summary>
    /// Persists the current customization and reports whether the file write
    /// succeeded. A failure stays visible in customize mode and keeps the
    /// draft alive so Apply / Discard can retry instead of exiting silently.
    /// </summary>
    internal bool SaveLayout()
    {
        if (SettingsLayoutStore.TrySave(_layout, out var error))
        {
            if (_customizeSaveFailed)
            {
                _customizeSaveFailed = false;
                if (_customizeMode)
                {
                    RefreshCustomizeStatus();
                }
            }

            return true;
        }

        _customizeSaveFailed = true;
        AppContext.AppLogger.Warn(
            "settings layout save failed: {0}", error ?? "unknown error");
        if (_customizeMode)
        {
            ShowCustomizeSaveFailed();
        }

        return false;
    }

    /// <summary>
    /// Sidebar glyph for a stable category key. A built-in key indexes the
    /// fixed glyph table; a key the user created resolves to the icon they
    /// picked when they made the category, falling back to a folder.
    /// </summary>
    private string GlyphForCategoryKey(string key)
    {
        if (SettingsTopNavigation.IsTopCategory(key)) return SettingsTopNavigation.GlyphFor(key);
        if (key == "desktop") return "\uE7F8";
        var builtIn = Array.IndexOf(CategoryKeys, key);
        if (builtIn >= 0 && builtIn < CategoryGlyphs.Length)
        {
            return CategoryGlyphs[builtIn];
        }

        return _layout.FindCategory(key)?.Glyph ?? "\uE8B7";
    }

    /// <summary>
    /// Localized caption for a stable category key, covering the categories
    /// the user created (which have no AppLang caption to look up) and the
    /// rename the user may have put on top of a built-in one.
    /// </summary>
    private string? CategoryCaptionForKey(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        // A rename is an override on the built-in caption, exactly like a row's
        // or a folder's, so it is consulted before the language file. An empty
        // override (a deliberately blank name) keeps the built-in text, because
        // a nameless entry in the sidebar is unreachable rather than tidy.
        if (LabelOverrides.ResolveLabel(
                _layout.Entries.TryGetValue(CategoryEntryKey(key), out var entry) ? entry : null,
                ActiveLanguageKey) is { Length: > 0 } renamed)
        {
            return renamed;
        }

        // An old rename on the source class keeps naming its primary UI28
        // successor until the user sets a new label for the successor itself.
        foreach (var legacy in SettingsTopNavigation.LegacyAliasesFor(key))
        {
            if (LabelOverrides.ResolveLabel(
                    _layout.Entries.TryGetValue(CategoryEntryKey(legacy), out var oldEntry) ? oldEntry : null,
                    ActiveLanguageKey) is { Length: > 0 } oldRenamed)
            {
                return oldRenamed;
            }
        }

        return _layout.FindCategory(key)?.DisplayFor(ActiveLanguageKey)
            ?? BuiltInCategoryCaption(key);
    }

    /// <summary>Untranslated-by-layout caption for a built-in class, old or UI28.</summary>
    private static string? BuiltInCategoryCaption(string? key) =>
        key is null ? null
        : SettingsTopNavigation.IsTopCategory(key) ? SettingsTopNavigationText.Caption(key)
        : SettingsSections.CategoryCaptionFor(key);

    /// <summary>
    /// Key a category rename is stored under. Prefixed so it cannot collide
    /// with a real option key, matching <c>SectionEntryKey</c>.
    /// </summary>
    private static string CategoryEntryKey(string categoryKey) => "category-label:" + categoryKey;

    /// <summary>
    /// Key a built-in folder's rename override is stored under. Prefixed so it
    /// cannot collide with a real option key.
    /// </summary>
    private static string SectionEntryKey(string sectionId) => "section-label:" + sectionId;

    /// <summary>Current display name of a folder, honouring any rename.</summary>
    private string SectionDisplayName(string sectionId, string fallbackCaption)
    {
        if (LabelOverrides.ResolveLabel(
                _layout.Entries.TryGetValue(SectionEntryKey(sectionId), out var e) ? e : null,
                ActiveLanguageKey) is { } renamed && !string.IsNullOrEmpty(renamed))
        {
            return renamed;
        }

        return _layout.FindSection(sectionId)?.DisplayFor(ActiveLanguageKey) ?? fallbackCaption;
    }

    /// <summary>
    /// Stores a row's rename/description override. Empty fields clear their
    /// override; scope is only meaningful while at least one override exists.
    /// </summary>
    internal void RenameRow(string optionKey, string label, string description, bool allLanguages)
    {
        var entry = _layout.EntryFor(optionKey);
        entry.Label = string.IsNullOrEmpty(label) ? null : label;
        entry.Description = string.IsNullOrEmpty(description) ? null : description;
        if (entry.Label is null && entry.Description is null)
        {
            entry.Scope = null;
            entry.Language = null;
        }
        else
        {
            entry.Scope = allLanguages ? RenameScopes.All : RenameScopes.Current;
            entry.Language = allLanguages ? null : ActiveLanguageKey;
        }

        _layout.Prune(optionKey);
        SaveLayout();
    }

    /// <summary>
    /// Stores a folder rename. A user folder's display name never touches its
    /// id; a built-in folder keeps a language-aware label override. An empty
    /// name (or the built-in caption) clears that override. Clearing also
    /// clears scope/language so Prune can remove the entry rather than leaving
    /// an all-null phantom behind. Comparing against the built-in caption (not
    /// the caption currently shown) keeps re-saving a renamed folder unchanged
    /// from silently removing the rename.
    /// </summary>
    internal void RenameSection(string sectionId, string name, bool allLanguages)
    {
        if (_layout.FindSection(sectionId) is { } custom)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            var trimmed = name.Trim();
            custom.DisplayName = string.Equals(trimmed, custom.Name, StringComparison.Ordinal) ? null : trimmed;
            SaveLayout();
            return;
        }

        if (SettingsSections.CaptionFor(sectionId) is not { } builtInCaption)
        {
            return;
        }

        var typed = name.Trim();
        var entry = _layout.EntryFor(SectionEntryKey(sectionId));
        entry.Label = typed.Length == 0 || string.Equals(typed, builtInCaption, StringComparison.Ordinal)
            ? null
            : typed;
        if (entry.Label is null)
        {
            entry.Scope = null;
            entry.Language = null;
        }
        else
        {
            entry.Scope = allLanguages ? RenameScopes.All : RenameScopes.Current;
            entry.Language = allLanguages ? null : ActiveLanguageKey;
        }

        _layout.Prune(SectionEntryKey(sectionId));
        SaveLayout();
    }

    /// <summary>
    /// Stores a category rename. User categories use DisplayName; built-in
    /// categories use a language-aware label override under category-label:.
    /// Returning to the built-in caption clears the override and scope too,
    /// so no phantom entry survives.
    /// </summary>
    internal void RenameCategory(string categoryKey, string name, bool allLanguages)
    {
        var typed = name.Trim();
        if (_layout.FindCategory(categoryKey) is { } custom)
        {
            if (typed.Length == 0)
            {
                return;
            }

            custom.DisplayName = string.Equals(typed, custom.Name, StringComparison.Ordinal) ? null : typed;
            SaveLayout();
            return;
        }

        if (BuiltInCategoryCaption(categoryKey) is not { } builtInCaption)
        {
            return;
        }

        var entry = _layout.EntryFor(CategoryEntryKey(categoryKey));
        entry.Label = typed.Length == 0 || string.Equals(typed, builtInCaption, StringComparison.Ordinal)
            ? null
            : typed;
        if (entry.Label is null)
        {
            entry.Scope = null;
            entry.Language = null;
        }
        else
        {
            entry.Scope = allLanguages ? RenameScopes.All : RenameScopes.Current;
            entry.Language = allLanguages ? null : ActiveLanguageKey;
        }

        _layout.Prune(CategoryEntryKey(categoryKey));
        if (entry.Label is null)
        {
            // Resetting a UI28 class to its own built-in caption must not make a
            // legacy source-class rename reappear through the compatibility alias.
            foreach (var legacy in SettingsTopNavigation.LegacyAliasesFor(categoryKey))
            {
                _layout.Entries.Remove(CategoryEntryKey(legacy));
            }
        }
        SaveLayout();
    }

    /// <summary>
    /// Re-labels the rows of every renamed category so <c>option.Category</c>
    /// and the sidebar label stay one string.
    ///
    /// A category's rows are grouped and filtered by their own Category field,
    /// not by the stable key — the sidebar label, the bookmark pane, the search
    /// index and the per-category reset all compare against it. Renaming the
    /// sidebar alone would leave those four looking for a name no row carries
    /// any more, so the rows move with the label, the same way
    /// <c>ApplySectionLayout</c> moves a row into a renamed folder.
    /// </summary>
    private void RenameCategoryRows(List<(string Key, string Label)> categories)
    {
        foreach (var (key, label) in categories)
        {
            if (SettingsSections.CategoryCaptionFor(key) is not { } builtIn
                || string.Equals(builtIn, label, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var option in Settings)
            {
                if (string.Equals(option.Category, builtIn, StringComparison.Ordinal))
                {
                    option.Category = label;
                }
            }
        }
    }

    /// <summary>
    /// Records a drag-reorder so it survives a rebuild. The list can be a
    /// filtered view (one category, one folder's members plus unfiled rows, or
    /// hidden rows omitted by "show hidden"), so the incoming keys are merged
    /// into the live full order by rewriting only the slots they occupy. The
    /// old assignment replaced the whole order with that subset, silently
    /// discarding the saved rank of every row not on screen.
    /// </summary>
    internal void StoreOrder(IEnumerable<string> keysInDisplayOrder)
    {
        var incoming = (keysInDisplayOrder ?? [])
            .Where(key => !string.IsNullOrEmpty(key))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (incoming.Count == 0)
        {
            return;
        }

        // Settings is the live post-layout order, hidden rows included: the
        // safe base for the first drag (when Order is still empty) as well as
        // later ones. Fall back to the stored order for host calls without a
        // built option list.
        var slots = Settings.Select(option => option.Key)
            .Where(key => !string.IsNullOrEmpty(key))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (slots.Count == 0)
        {
            slots = _layout.Order
                .Where(key => !string.IsNullOrEmpty(key))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        var moved = new HashSet<string>(incoming, StringComparer.Ordinal);
        var queue = new Queue<string>(incoming);
        var rebuilt = new List<string>(slots.Count + incoming.Count);
        foreach (var key in slots)
        {
            if (moved.Contains(key))
            {
                if (queue.Count > 0)
                {
                    rebuilt.Add(queue.Dequeue());
                }
            }
            else
            {
                rebuilt.Add(key);
            }
        }
        while (queue.Count > 0)
        {
            rebuilt.Add(queue.Dequeue());
        }

        _layout.Order = rebuilt;
        SaveLayout();
    }

    /// <summary>Hides a row (its stored setting value is kept) or brings it back.</summary>
    internal void SetHidden(Option option, bool hidden)
    {
        // A row set aside only because its folder is hidden offers the same
        // "Show this row again" entry as an individually hidden row. Clearing
        // its row flag alone could never make it visible while HiddenSections
        // still held the folder; treat that action as restoring the folder.
        if (!hidden && option.IsHiddenSection && option.SectionId is { } sectionId)
        {
            _layout.HiddenSections.Remove(sectionId);
        }

        var entry = _layout.EntryFor(option.Key);
        entry.Hidden = hidden;
        _layout.Prune(option.Key);
        option.IsVisible = !hidden;
        option.IsHiddenByUser = hidden;

        // The row's own menu carries one entry that flips between "hide" and
        // "show again", so its caption has to follow the new state.
        option.Edit.Refresh(hiddenByUser: hidden);
        SaveLayout();
    }

    // ===== sidebar (category pane) customization =====

    /// <summary>
    /// Reorders/hides the pane entries to match the stored layout. The pairs are
    /// (stable category key, localized label) so both lists stay in lockstep.
    /// </summary>
    private void ApplyCategoryLayout(List<(string Key, string Label)> categories)
    {
        if (_layout.CategoryOrder.Count == 0 && _layout.HiddenCategories.Count == 0)
        {
            return;
        }

        // UI28 reads old layout keys as display-time compatibility aliases; it
        // never migrates or rewrites settings-layout.json here. New/custom keys
        // rank directly; legacy built-in keys rank their successor class.
        var labels = categories.ToDictionary(item => item.Key, item => item.Label, StringComparer.Ordinal);
        var customIds = categories.Select(item => item.Key)
            .Where(key => !SettingsTopNavigation.IsTopCategory(key))
            .ToList();
        var visible = SettingsTopNavigation.ProjectVisibleCategories(
            SettingsTopNavigation.CategoryOrder, customIds,
            _layout.CategoryOrder, _layout.HiddenCategories);
        categories.Clear();
        foreach (var key in visible)
        {
            categories.Add((key, labels.TryGetValue(key, out var label) ? label : CategoryCaptionForKey(key) ?? key));
        }
    }

    /// <summary>Keys currently shown in the pane, in display order.</summary>
    private readonly List<string> _displayedCategoryKeys = [];

    /// <summary>
    /// Every built-in UI28 class plus every user-created category id. Used when
    /// an explicit reorder records the full sidebar order: categories hidden
    /// at that moment take no part in the gesture but keep their stored key in
    /// the full order (appended after the visible ones, exactly like hidden
    /// built-ins).
    /// </summary>
    private IEnumerable<string> AllCategoryKeys() =>
        CategoryKeys.Concat(_layout.CustomCategories.Select(category => category.Id));

    /// <summary>Moves a sidebar category one slot up or down.</summary>
    internal void MoveCategory(int index, int delta)
    {
        var target = index + delta;
        if (index < 0 || index >= _displayedCategoryKeys.Count || target < 0 || target >= _displayedCategoryKeys.Count)
        {
            return;
        }

        var keys = _displayedCategoryKeys.ToList();
        (keys[index], keys[target]) = (keys[target], keys[index]);

        // Store the full order (hidden ones appended) so unlisted categories do
        // not snap back to their built-in position on the next launch.
        _layout.CategoryOrder = keys
            .Concat(AllCategoryKeys().Where(k => !keys.Contains(k)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        SaveLayout();
    }

    /// <summary>Stable key of the pane entry currently shown at the given index.</summary>
    private string? DisplayedCategoryKeyAt(int index) =>
        index >= 0 && index < _displayedCategoryKeys.Count ? _displayedCategoryKeys[index] : null;

    /// <summary>
    /// Sidebar drag reorder: moves the pane entry at <paramref name="from"/> to
    /// <paramref name="to"/> and records the full order. The pane is a
    /// NavigationView, which has no built-in drag, so the gesture is
    /// implemented by hand and lands here as a pair of indices.
    /// </summary>
    internal void MoveCategoryTo(int from, int to)
    {
        if (from < 0 || from >= _displayedCategoryKeys.Count
            || to < 0 || to >= _displayedCategoryKeys.Count
            || from == to)
        {
            return;
        }

        var keys = _displayedCategoryKeys.ToList();
        var moved = keys[from];
        keys.RemoveAt(from);
        keys.Insert(to, moved);

        // Store the full order (hidden ones appended) so unlisted categories do
        // not snap back to their built-in position on the next launch.
        _layout.CategoryOrder = keys
            .Concat(AllCategoryKeys().Where(k => !keys.Contains(k)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        SaveLayout();
    }

    /// <summary>Hides or restores a sidebar category.</summary>
    internal void SetCategoryHidden(string key, bool hidden)
    {
        // UI28 stores some classes under several legacy source keys. An explicit
        // restore of the class has to clear every old key that projects to it;
        // otherwise the legacy flag keeps the class hidden and "show again"
        // silently does nothing. Other classes' hidden flags are left alone.
        var normalized = SettingsTopNavigation.NormalizeStoredCategoryKey(key) ?? key;
        _layout.HiddenCategories.RemoveAll(existing =>
            string.Equals(
                SettingsTopNavigation.NormalizeStoredCategoryKey(existing) ?? existing,
                normalized,
                StringComparison.Ordinal));
        if (hidden)
        {
            _layout.HiddenCategories.Add(normalized);
        }
        SaveLayout();
    }

    // ===== section (2nd-level / column) customization =====

    /// <summary>
    /// Applies the folders: rows the user moved into another folder are
    /// re-labelled, then hidden folders are dropped, then folders are
    /// re-emitted in the stored order. Runs before the per-row ordering so an
    /// explicitly ranked row still wins over its folder's position.
    /// </summary>
    private void ApplySectionLayout(List<Option> options)
    {
        // 1) Row -> folder assignments, including folders the user created.
        foreach (var option in options)
        {
            if (!_layout.Entries.TryGetValue(option.Key, out var entry) || entry.SectionId is null)
            {
                continue;
            }

            // The caption put on the row is the folder's *display* name, so a
            // renamed folder is renamed in the card pane as well as in the tree.
            // Which kind of folder it is travels as a flag, not as a caption
            // test: after a rename the caption no longer matches AppLang.
            if (_layout.FindSection(entry.SectionId) is { } custom)
            {
                option.Section = custom.DisplayFor(ActiveLanguageKey);
                option.SectionId = custom.Id;
                option.IsCustomSection = true;
            }
            else if (SettingsSections.CaptionFor(entry.SectionId) is { } caption)
            {
                option.Section = SectionDisplayName(entry.SectionId, caption);
                option.SectionId = entry.SectionId;
            }
        }

        // A built-in folder rename lives under section-label:<id> and no row
        // carries a per-row entry for it. Refresh every row that still belongs
        // to that built-in folder so card headings, normal browsing and search
        // paths all show the same caption as the tree node and pane title.
        foreach (var option in options)
        {
            if (!option.IsCustomSection
                && option.SectionId is { } builtInId
                && SettingsSections.CaptionFor(builtInId) is { } builtInCaption)
            {
                option.Section = SectionDisplayName(builtInId, builtInCaption);
            }
        }

        if (_layout.SectionOrder.Count == 0
            && _layout.HiddenSections.Count == 0
            && _layout.CustomSections.Count == 0)
        {
            // Nothing structural at all: no ordering to apply, no hidden
            // folder to drop and no user folder that needs a header. Applying
            // while CustomSections is non-empty matters even when SectionOrder
            // is still empty — that is exactly the state right after the first
            // folder is created in a category that had no stored order, and
            // returning here left the new folder invisible.
            return;
        }

        if (_layout.HiddenSections.Count > 0)
        {
            // A hidden folder's rows stay in the model and are marked invisible,
            // exactly like a hidden row — they are not removed. Removing them is
            // what made hiding a folder a one-way trip: with no row left to be
            // discovered from, the folder also vanished from the tree, so nothing
            // was left on screen to bring it back. Kept, they are still the
            // folder's members, and the customize mode can list them (behind its
            // "show hidden" switch) with a header that offers "show again".
            foreach (var option in options)
            {
                if (option.SectionId is { } id && _layout.HiddenSections.Contains(id))
                {
                    option.IsVisible = false;
                    option.IsHiddenByUser = true;
                    option.IsHiddenSection = true;
                    option.Edit.Refresh(hiddenByUser: true);
                }
            }
        }

        // 2) Folders hold contiguous runs; re-emit them in the stored order.
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < _layout.SectionOrder.Count; i++)
        {
            rank[_layout.SectionOrder[i]] = i;
        }

        // Empty user folders take part in the same stored order as populated
        // ones. They used to be appended after this sort from the record list,
        // so Move up changed SectionOrder on disk while both the tree and the
        // pane kept showing the old tail order. Add placeholders first so the
        // stable rank pass below positions every folder together.
        AppendEmptyCustomFolders(options);

        var reordered = options
            .Select((option, index) => (option, index,
                rankKey: option.SectionId is { } id && rank.TryGetValue(id, out var r) ? r : int.MaxValue))
            .OrderBy(x => x.rankKey)
            .ThenBy(x => x.index)
            .Select(x => x.option)
            .ToList();

        options.Clear();
        options.AddRange(reordered);

        RecomputeSectionHeaders(options);
    }

    /// <summary>Re-flags which row starts each section run, after reordering.</summary>
    private static void RecomputeSectionHeaders(List<Option> options)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in options)
        {
            option.ShowSectionHeader = option.SectionId is not null && seen.Add(option.SectionId);
        }
    }

    /// <summary>Adds a bare header row for each created folder that holds nothing yet.</summary>
    private void AppendEmptyCustomFolders(List<Option> options)
    {
        if (_layout.CustomSections.Count == 0)
        {
            return;
        }

        var populated = new HashSet<string>(
            options.Where(o => o.SectionId is not null).Select(o => o.SectionId!),
            StringComparer.Ordinal);

        foreach (var section in _layout.CustomSections)
        {
            if (populated.Contains(section.Id))
            {
                continue;
            }

            var normalizedCategory = SettingsTopNavigation.NormalizeStoredCategoryKey(section.CategoryKey);
            var categoryName = normalizedCategory is not null && SettingsTopNavigation.IsTopCategory(normalizedCategory)
                ? SettingsTopNavigationText.Caption(normalizedCategory)
                : normalizedCategory is null ? null
                    : _layout.FindCategory(normalizedCategory)?.DisplayFor(ActiveLanguageKey);
            if (categoryName is null)
            {
                continue;
            }

            // A placeholder row so an empty folder still renders and stays a
            // drop target. Action rows render as a labelled entry with no
            // value control, which is exactly what a bare folder needs.
            // It is created after the hidden-folder pass, so carry the hidden
            // flags itself: otherwise hiding an empty custom folder left its
            // placeholder visible in normal browse/search and gave its heading
            // the hide action again instead of a hidden badge + show-again.
            var hidden = _layout.HiddenSections.Contains(section.Id);
            var placeholder = new Option
            {
                Key = "custom-section:" + section.Id,
                Label = section.DisplayFor(ActiveLanguageKey),
                Description = AppContext.AppLang.CustomizeEmptySection,
                Category = categoryName,
                Section = section.DisplayFor(ActiveLanguageKey),
                SectionId = section.Id,
                IsCustomSection = true,
                Type = OptionType.Action,
                IsVisible = !hidden,
                IsHiddenByUser = hidden,
                IsHiddenSection = hidden,
                ShowSectionHeader = true,
                Getter = () => null!,
                Setter = _ => { },
            };
            if (hidden)
            {
                placeholder.Edit.Refresh(hiddenByUser: true);
            }
            options.Add(placeholder);
        }
    }

    /// <summary>
    /// Creates a 2nd-level grouping. <paramref name="paneOnly"/> separates the
    /// two gestures the toolbar offers: a plain folder also becomes a sidebar
    /// node, while a column groups cards in the pane and stays out of the tree.
    /// </summary>
    internal void CreateSection(string categoryKey, string name, bool paneOnly = false)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(categoryKey))
        {
            return;
        }

        var trimmed = name.Trim();
        var targetCategory = SettingsTopNavigation.NormalizeStoredCategoryKey(categoryKey) ?? categoryKey;
        var baseId = "sec:" + trimmed;
        var existing = _layout.FindSection(baseId);
        var sameFolder = existing is not null
            && string.Equals(
                SectionPresentationCategory(existing.Id)
                    ?? SettingsTopNavigation.NormalizeStoredCategoryKey(existing.CategoryKey),
                targetCategory,
                StringComparison.Ordinal)
            ? existing
            : _layout.CustomSections.FirstOrDefault(section =>
                string.Equals(section.Name, trimmed, StringComparison.Ordinal)
                && string.Equals(
                    SectionPresentationCategory(section.Id)
                        ?? SettingsTopNavigation.NormalizeStoredCategoryKey(section.CategoryKey),
                    targetCategory,
                    StringComparison.Ordinal));
        string id;
        if (sameFolder is not null)
        {
            // Same name in the same category already names this folder. Replacing
            // the record would silently drop its DisplayName and flip PaneOnly
            // while the id every moved row points at stayed the same. UI28: the
            // folder's category is its projected class, so an old folder stored
            // against a legacy key is still "the same folder" when its new class
            // is the one being edited. UI27 could already have assigned a
            // suffixed id such as sec:Name#2 to the same name in another class;
            // re-entering that name there (or after the base id was deleted)
            // must find that folder too instead of stacking sec:Name#3.
            return;
        }
        else if (existing is not null)
        {
            // Folder ids are the key rows store in SectionId. Reusing an id
            // that already belongs to another category moved that folder's
            // rows across categories and left the folder listed twice. Keep
            // the first folder's id and give this one the next free suffix.
            var suffix = 2;
            do
            {
                id = baseId + "#" + suffix;
                suffix++;
            }
            while (_layout.FindSection(id) is not null);
        }
        else
        {
            id = baseId;
        }

        _layout.CustomSections.Add(new CustomSection
        {
            Id = id,
            CategoryKey = categoryKey,
            Name = trimmed,
            PaneOnly = paneOnly,
        });

        // A new folder carries no order yet. Putting its id into SectionOrder
        // before it has rows made a lone new id rank ahead of every existing
        // folder (including when no Stored order existed), so an empty folder
        // could not stay at the tail where its placeholder is shown. It joins
        // the order only through an explicit reorder, or when its first row is
        // moved in below (which preserves the legacy front placement).

        SaveLayout();
    }

    /// <summary>
    /// Creates a top-level sidebar category.
    ///
    /// The id is derived from the name so re-adding the same name updates the
    /// existing category instead of stacking a second one — and so a category
    /// the user made is addressable by a stable key everywhere the layout
    /// stores per-category data (folder order, hidden state).
    /// </summary>
    internal void CreateCategory(string name, string glyph)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        var id = "cat:" + trimmed;
        if (_layout.FindCategory(id) is { } existing)
        {
            existing.Name = trimmed;
            existing.Glyph = glyph;
        }
        else
        {
            // Rows, sidebar items and the tree are still keyed by their shown
            // caption in several places. A user category that repeats a
            // built-in (or another user category's shown) caption made the
            // same rows appear under both; the dialog shows the localized
            // "name taken" error and this guard keeps programmatic calls too.
            var takenByBuiltIn = CategoryKeys.Any(key => string.Equals(
                CategoryCaptionForKey(key), trimmed, StringComparison.Ordinal));
            var takenByUser = _layout.CustomCategories.Any(category =>
                !string.Equals(category.Id, id, StringComparison.Ordinal)
                && string.Equals(category.DisplayFor(ActiveLanguageKey), trimmed, StringComparison.Ordinal));
            if (takenByBuiltIn || takenByUser)
            {
                return;
            }

            _layout.CustomCategories.Add(new CustomCategory
            {
                Id = id,
                Name = trimmed,
                Glyph = glyph,
            });
        }

        // New categories go last in the sidebar so nothing already placed moves.
        if (!_layout.CategoryOrder.Contains(id))
        {
            _layout.CategoryOrder.Add(id);
        }

        SaveLayout();
    }

    /// <summary>
    /// Moves a row into a folder, or back out of every folder when
    /// <paramref name="sectionId"/> is null.
    ///
    /// The target must be a real folder in the row's own category. A custom
    /// folder id from another category (or an invented id) used to be stored
    /// verbatim, which made the row appear under a folder its category does
    /// not own and listed the same folder node in two categories. Unknown
    /// rows, foreign folders and moves to the folder the row already has are
    /// no-ops and do not touch the layout file.
    /// </summary>
    internal void MoveRowToSection(string optionKey, string? sectionId)
    {
        if (string.IsNullOrEmpty(optionKey))
        {
            return;
        }

        var option = Settings.FirstOrDefault(o => string.Equals(o.Key, optionKey, StringComparison.Ordinal));
        if (option is null)
        {
            return;
        }

        if (string.Equals(option.SectionId, sectionId, StringComparison.Ordinal))
        {
            return;
        }

        if (sectionId is not null && !SectionBelongsToCategory(sectionId, option.Category))
        {
            AppContext.AppLogger.Warn(
                "settings layout: refused to move row {0} into folder {1} outside category {2}",
                optionKey, sectionId, option.Category);
            return;
        }

        // A folder created while no order existed is intentionally left
        // unranked so it stays at the tail while empty. The legacy contract
        // for the first row moved into such a brand-new folder was to bring it
        // to the front; retain that when it stops being a placeholder.
        var firstRowInNewFolder = sectionId is not null
            && _layout.FindSection(sectionId) is not null
            && !_layout.SectionOrder.Contains(sectionId)
            && !_layout.Entries.Any(pair => string.Equals(pair.Value.SectionId, sectionId, StringComparison.Ordinal));

        var entry = _layout.EntryFor(optionKey);
        entry.SectionId = sectionId;
        _layout.Prune(optionKey);
        if (firstRowInNewFolder)
        {
            if (_layout.SectionOrder.Count == 0)
            {
                _layout.SectionOrder.Insert(0, sectionId!);
            }
            else
            {
                _layout.SectionOrder.Add(sectionId!);
            }
        }
        SaveLayout();
    }

    /// <summary>
    /// Whether a folder id is a folder in the given category caption. Custom
    /// folders carry their stable category key; built-in folders belong to the
    /// category of the rows that name them as their SectionId.
    /// </summary>
    private bool SectionBelongsToCategory(string sectionId, string categoryCaption)
    {
        if (_layout.FindSection(sectionId) is { } custom)
        {
            // In-memory rows of a custom folder were re-labelled to their UI28
            // class, so a populated folder is decided by its members (which also
            // covers old folders whose class comes from their dominant rows). An
            // empty folder falls back to its stored key's primary successor.
            if (Settings.Any(option =>
                    string.Equals(option.SectionId, sectionId, StringComparison.Ordinal)
                    && string.Equals(option.Category, categoryCaption, StringComparison.Ordinal)))
            {
                return true;
            }

            var mapped = SettingsTopNavigation.NormalizeStoredCategoryKey(custom.CategoryKey);
            return mapped is not null
                && string.Equals(CategoryCaptionForKey(mapped), categoryCaption, StringComparison.Ordinal);
        }

        return Settings.Any(option =>
            string.Equals(option.SectionId, sectionId, StringComparison.Ordinal)
            && string.Equals(option.Category, categoryCaption, StringComparison.Ordinal));
    }

    /// <summary>Removes a folder the user created; its rows fall back to their own section.</summary>
    internal void DeleteSection(string sectionId)
    {
        _layout.CustomSections.RemoveAll(s => string.Equals(s.Id, sectionId, StringComparison.Ordinal));
        _layout.SectionOrder.Remove(sectionId);
        _layout.HiddenSections.Remove(sectionId);

        foreach (var key in _layout.Entries
            .Where(p => string.Equals(p.Value.SectionId, sectionId, StringComparison.Ordinal))
            .Select(p => p.Key)
            .ToList())
        {
            _layout.Entries[key].SectionId = null;
            // Clearing the only field must prune the entry; leaving an all-null
            // dictionary item behind kept a dead entry and an "empty" layout file.
            _layout.Prune(key);
        }

        SaveLayout();
    }

    /// <summary>
    /// Persists the order a folder-tree drag left behind: the root categories
    /// in display order and every tree section (across categories) in tree
    /// order. Kept apart from the control's RootNodes walk so the exact order
    /// rules run in the host tests as well.
    /// </summary>
    internal void StoreTreeOrder(
        IEnumerable<string> categoryKeysInDisplayOrder,
        IEnumerable<string> sectionIdsInDisplayOrder)
    {
        var categoryKeys = (categoryKeysInDisplayOrder ?? [])
            .Where(key => !string.IsNullOrEmpty(key))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (categoryKeys.Count > 0)
        {
            _layout.CategoryOrder = categoryKeys
                .Concat(AllCategoryKeys().Where(key => !categoryKeys.Contains(key)))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        var sectionIds = (sectionIdsInDisplayOrder ?? [])
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (sectionIds.Count > 0)
        {
            StoreSectionOrder(sectionIds);
        }
        else
        {
            SaveLayout();
        }
    }

    /// <summary>Ranks the folders of the current category in display order.</summary>
    internal void StoreSectionOrder(IEnumerable<string> sectionIdsInDisplayOrder)
    {
        // Deduplicate first: a repeated id would otherwise be appended to the
        // stored order a second time, and the file would grow a phantom entry
        // that no folder ever matches again.
        var order = sectionIdsInDisplayOrder
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (order.Count == 0)
        {
            return;
        }

        // The stored order is global (folders from every category share one
        // list), so a reorder only rewrites the slots the moved folders occupy
        // and leaves the other categories' entries where they were.
        var moved = new HashSet<string>(order, StringComparer.Ordinal);
        var queue = new Queue<string>(order);
        var rebuilt = new List<string>();
        foreach (var id in _layout.SectionOrder)
        {
            if (moved.Contains(id))
            {
                // Guard rather than assert: a stale stored order can carry more
                // slots for a set than the live list has members, and Dequeue on
                // an empty queue would take the settings page down.
                if (queue.Count > 0)
                {
                    rebuilt.Add(queue.Dequeue());
                }
            }
            else
            {
                rebuilt.Add(id);
            }
        }
        while (queue.Count > 0)
        {
            rebuilt.Add(queue.Dequeue());
        }

        _layout.SectionOrder = rebuilt.Distinct(StringComparer.Ordinal).ToList();
        SaveLayout();
    }

    /// <summary>Section ids of a category, in display order.</summary>
    internal List<string> SectionIdsOf(string category, bool includePaneOnly = true)
    {
        var ids = new List<string>();
        foreach (var option in Settings.Where(o => string.Equals(o.Category, category, StringComparison.Ordinal)))
        {
            if (option.SectionId is { } id && !ids.Contains(id))
            {
                if (!includePaneOnly && _layout.FindSection(id)?.PaneOnly == true)
                {
                    continue;
                }
                ids.Add(id);
            }
        }
        return ids;
    }

    /// <summary>
    /// Moves a section one slot up or down within its category. The tree node
    /// menu passes the category it read from its own node, because the folder
    /// a menu belongs to need not be the selected node; the pane's folder
    /// heading omits it and falls back to the current category.
    /// </summary>
    internal void MoveSection(string sectionId, int delta, string? categoryCaption = null)
    {
        var category = categoryCaption ?? CurrentCategory;
        if (category is null)
        {
            return;
        }

        // A tree node menu names its category; the tree never shows a pane-only
        // column. Pane-only columns still occupy slots in the full pane order,
        // so counting them here meant "Move up" on a folder could swap it with
        // an invisible column and leave the tree order unchanged. Only the pane
        // heading menu (no explicit category caption) moves across all columns.
        var order = SectionIdsOf(category, includePaneOnly: categoryCaption is null);
        var index = order.IndexOf(sectionId);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= order.Count)
        {
            return;
        }

        (order[index], order[target]) = (order[target], order[index]);
        StoreSectionOrder(order);
    }

    /// <summary>Hides or restores a whole section.</summary>
    internal void SetSectionHidden(string sectionId, bool hidden)
    {
        _layout.HiddenSections.Remove(sectionId);
        if (hidden)
        {
            _layout.HiddenSections.Add(sectionId);
        }
        SaveLayout();
    }

    /// <summary>Restores every section the customize mode hid.</summary>
    internal void RestoreHiddenSections()
    {
        _layout.HiddenSections.Clear();
        SaveLayout();
    }

    /// <summary>Whether either paired restore operation has anything to bring back.</summary>
    internal bool HasHiddenLayoutEntries =>
        _layout.HiddenCategories.Count > 0 || _layout.HiddenSections.Count > 0;

    /// <summary>
    /// Restores every hidden category and section as one customize edit. Both
    /// the visible tree-toolbar button and the legacy pane footer call this
    /// pair, so old aliases, user categories and hidden folders cannot diverge.
    /// </summary>
    internal void RestoreHiddenLayout()
    {
        RestoreHiddenCategories();
        RestoreHiddenSections();
    }

    /// <summary>
    /// Restores every sidebar category the customize mode hid.
    ///
    /// Lives here rather than in the customize module because it is the exact
    /// counterpart of <see cref="RestoreHiddenSections"/>: one clears the
    /// category pane's hidden set, the other the folder set, and both are
    /// reached together from the visible tree toolbar (and the legacy pane
    /// footer). Keeping the pair together is what stops them from drifting.
    /// </summary>
    internal void RestoreHiddenCategories()
    {
        _layout.HiddenCategories.Clear();
        SaveLayout();
    }

}
