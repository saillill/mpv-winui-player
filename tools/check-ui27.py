#!/usr/bin/env python3
"""UI27 customize editing/persistence contract guard.

The behavioural proof for these fixes lives in tests/settings-layout: it runs
the real SettingsPage.Options.Layout.cs against a temp settings-layout.json and
a small WinUI test host. This checker pins the wiring those tests cannot reach
without a window: the control's drag/drop branch, the dialogs' calls into the
pure rename operations, and the production source links in the host project.
"""
from __future__ import annotations

import sys
from pathlib import Path

for stream in (sys.stdout, sys.stderr):
    try:
        stream.reconfigure(encoding="utf-8", errors="replace")
    except (AttributeError, ValueError):
        pass

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"
CONTROLS = SETTINGS / "Controls"
LAYOUT_TESTS = ROOT / "tests" / "settings-layout"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit("FAIL: " + message)


def body(source: str, marker: str) -> str:
    start = source.find(marker)
    require(start >= 0, "missing source marker: " + marker)
    brace = source.find("{", start)
    require(brace >= 0, "source marker has no body: " + marker)
    depth = 0
    for index in range(brace, len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[start:index + 1]
    raise SystemExit("FAIL: unbalanced source body: " + marker)


def before(text: str, first: str, second: str, label: str) -> None:
    a = text.find(first)
    b = text.find(second)
    require(a >= 0, label + " missing: " + first)
    require(b >= 0, label + " missing: " + second)
    require(a < b, label + " order must be: " + first + " before " + second)


opts_layout = read(SETTINGS / "SettingsPage.Options.Layout.cs")
customize = read(SETTINGS / "SettingsPage.Customize.cs")
shell = read(SETTINGS / "SettingsPage.CustomizeShell.cs")
tree = read(SETTINGS / "SettingsPage.CustomizeTree.cs")
list_cs = read(CONTROLS / "OptionListControl.xaml.cs")

# 1) StoreOrder merges a filtered drag list into the live full order instead of
#    assigning the subset over _layout.Order.
store_order = body(opts_layout, "internal void StoreOrder(")
for token in (
    "var incoming = (keysInDisplayOrder ?? [])",
    ".Distinct(StringComparer.Ordinal)",
    "var slots = Settings.Select(option => option.Key)",
    "var moved = new HashSet<string>(incoming, StringComparer.Ordinal);",
    "if (moved.Contains(key))",
    "rebuilt.Add(queue.Dequeue());",
    "_layout.Order = rebuilt;",
):
    require(token in store_order, "StoreOrder merge contract missing: " + token)
require("_layout.Order = keysInDisplayOrder.ToList();" not in store_order,
        "StoreOrder still overwrites the whole order with the visible subset")

# 2) Category-page drops use the list's own per-row targets; a defensive null
#    pane target cannot fall through to PaneJoinRequested.
drop = body(list_cs, "private void OptionListView_Drop(")
require("if (_paneDrop)" in drop, "pane-drop branch missing")
pane_branch = drop[drop.index("if (_paneDrop)"):drop.index("// The drop lands on whatever row")]
require("if (_paneSectionId is null)" in pane_branch, "null pane target guard missing")
for token in ("_folderJoinHandled = false;", "return;"):
    require(token in pane_branch, "null pane target must fall back to reorder: " + token)
before(pane_branch, "if (_paneSectionId is null)", "PaneJoinRequested?.Invoke(", "null target guard")
require("public void ClearPaneDropTarget() => _paneDrop = false;" in list_cs,
        "ClearPaneDropTarget must keep turning pane-drop off")
update_pane = body(tree, "private void UpdateCustomizePane()")
require("CustomizeOptionsControl.ClearPaneDropTarget();" in update_pane,
        "category page must clear the pane drop target")
require("SetPaneDropTarget(null)" not in update_pane,
        "category page must not set a null pane target")
require("CustomizeOptionsControl.SetPaneDropTarget(paneSectionId);" in update_pane,
        "folder page must keep its pane join target")

# 3) Custom folder ids are unique across categories; same-category re-add is a
#    no-op that preserves DisplayName/PaneOnly.
create_section = body(opts_layout, "internal void CreateSection(")
for token in (
    'var baseId = "sec:" + trimmed;',
    "var existing = _layout.FindSection(baseId);",
    "SectionPresentationCategory(existing.Id)",
    "SettingsTopNavigation.NormalizeStoredCategoryKey(existing.CategoryKey)",
    "SettingsTopNavigation.NormalizeStoredCategoryKey(categoryKey)",
    'id = baseId + "#" + suffix;',
    "while (_layout.FindSection(id) is not null);",
):
    require(token in create_section, "CreateSection id collision contract missing: " + token)
require("_layout.CustomSections.RemoveAll(s => string.Equals(s.Id, id" not in create_section,
        "CreateSection still replaces a folder by name")
before(create_section, "if (existing is not null", "_layout.CustomSections.Add(", "existing-id handling")

# 4) Tree MoveSection ignores pane-only columns that never appear as tree nodes;
#    the pane heading path (no category caption) still includes them.
require("internal List<string> SectionIdsOf(string category, bool includePaneOnly = true)"
        in opts_layout, "SectionIdsOf includePaneOnly parameter missing")
ids_body = body(opts_layout, "internal List<string> SectionIdsOf(")
require("if (!includePaneOnly && _layout.FindSection(id)?.PaneOnly == true)" in ids_body,
        "SectionIdsOf pane-only filter missing")
move_section = body(opts_layout, "internal void MoveSection(")
require("var category = categoryCaption ?? CurrentCategory;" in move_section,
        "MoveSection category fallback changed")
require("SectionIdsOf(category, includePaneOnly: categoryCaption is null);" in move_section,
        "tree MoveSection must exclude pane-only columns; pane heading must keep them")

# 5) Built-in folder rename reaches row captions; pure rename methods clear
#    overrides and prune instead of comparing against the shown caption.
apply_sections = body(opts_layout, "private void ApplySectionLayout(")
require("SectionDisplayName(builtInId, builtInCaption)" in apply_sections,
        "ApplySectionLayout does not apply a built-in folder rename to rows")
require("!option.IsCustomSection" in apply_sections, "built-in rename pass must skip custom folders")
rename_section = body(opts_layout, "internal void RenameSection(")
require("string.Equals(typed, builtInCaption, StringComparison.Ordinal)" in rename_section,
        "RenameSection must compare against the built-in caption, not the shown override")
require("entry.Scope = null;" in rename_section and "entry.Language = null;" in rename_section,
        "clearing a built-in folder rename must clear scope/language for pruning")
require("_layout.Prune(SectionEntryKey(sectionId));" in rename_section, "folder rename prune missing")
rename_category = body(opts_layout, "internal void RenameCategory(")
require("string.Equals(typed, builtInCaption, StringComparison.Ordinal)" in rename_category,
        "RenameCategory built-in comparison missing")
require("_layout.Prune(CategoryEntryKey(categoryKey));" in rename_category, "category rename prune missing")
rename_row = body(opts_layout, "internal void RenameRow(")
require("entry.Scope = null;" in rename_row and "_layout.Prune(optionKey);" in rename_row,
        "RenameRow must clear scope and prune")
require("string.Equals(name, currentCaption, StringComparison.Ordinal)" not in customize,
        "dialog still compares against the currently shown caption")
require("() => RenameSection(sectionId, name, scopeToggle?.IsOn == true)" in customize,
        "folder rename dialog does not call the pure RenameSection")
require("() => RenameCategory(categoryKey, name, scopeToggle?.IsOn == true)" in customize,
        "category rename dialog does not call the pure RenameCategory")
require("=> RenameRow(optionKey, label, description, allLanguages);" in customize,
        "row rename wrapper does not call the pure RenameRow")
require("if (string.IsNullOrEmpty(name))" not in body(customize, "private async Task RenameSectionInteractiveAsync("),
        "folder rename dialog still blocks clearing a built-in name with an empty box")
require(customize.count("ShowCustomizeDialogAsync(dialog)") == 5,
        "customize dialogs unexpectedly changed count")

# 6) MoveRowToSection rejects foreign/unknown targets and no-ops, pruning empties.
move_row = body(opts_layout, "internal void MoveRowToSection(")
for token in (
    "var option = Settings.FirstOrDefault(",
    "if (option is null)",
    "if (string.Equals(option.SectionId, sectionId, StringComparison.Ordinal))",
    "!SectionBelongsToCategory(sectionId, option.Category)",
    "_layout.Prune(optionKey);",
):
    require(token in move_row, "MoveRowToSection guard missing: " + token)
belongs = body(opts_layout, "private bool SectionBelongsToCategory(")
require("SettingsTopNavigation.NormalizeStoredCategoryKey(custom.CategoryKey)" in belongs
        and "CategoryCaptionForKey(mapped)" in belongs,
        "UI28 custom folder projection/category check missing")
require("option.Category, categoryCaption" in belongs,
        "custom folder member-row category check missing")
require("option.SectionId, sectionId, StringComparison.Ordinal" in belongs,
        "built-in folder category check missing")

# 7) DeleteSection prunes entries whose SectionId was their only content.
delete_section = body(opts_layout, "internal void DeleteSection(")
require("_layout.Prune(key);" in delete_section, "DeleteSection does not prune cleared entries")

# 8) Hidden state: empty-folder placeholders carry hidden flags; showing a
#    section-hidden row restores its folder.
append_empty = body(opts_layout, "private void AppendEmptyCustomFolders(")
for token in (
    "var hidden = _layout.HiddenSections.Contains(section.Id);",
    "IsVisible = !hidden,",
    "IsHiddenByUser = hidden,",
    "IsHiddenSection = hidden,",
    "placeholder.Edit.Refresh(hiddenByUser: true);",
):
    require(token in append_empty, "hidden empty-folder placeholder contract missing: " + token)
set_hidden = body(opts_layout, "internal void SetHidden(")
require("if (!hidden && option.IsHiddenSection && option.SectionId is { } sectionId)" in set_hidden
        and "_layout.HiddenSections.Remove(sectionId);" in set_hidden,
        "SetHidden must restore the folder of a section-hidden row")

# 9) Tree drag order goes through the testable production helper.
for token in (
    "internal void StoreTreeOrder(",
    "IEnumerable<string> categoryKeysInDisplayOrder,",
    "IEnumerable<string> sectionIdsInDisplayOrder)",
    "StoreSectionOrder(sectionIds);",
):
    require(token in opts_layout, "StoreTreeOrder helper missing: " + token)
tree_store = body(tree, "private void StoreTreeOrder()")
require("StoreTreeOrder(categoryKeys, sectionIds);" in tree_store,
        "FolderTree drag completion does not call the StoreTreeOrder helper")

# 10) CreateCategory cannot stack a second category with an already-shown caption.
create_category = body(opts_layout, "internal void CreateCategory(")
for token in ("var takenByBuiltIn = CategoryKeys.Any(", "var takenByUser =", "if (takenByBuiltIn || takenByUser)"):
    require(token in create_category, "CreateCategory duplicate-caption guard missing: " + token)
create_dialog = body(shell, "private async Task CreateCategoryInteractiveAsync()")
for token in (
    "dialog.PrimaryButtonClick +=",
    "var updatingExisting = _layout.FindCategory(\"cat:\" + typed) is not null;",
    "errorText.Text = string.Format(lang.CustomizeErrorNameTaken, typed);",
    "errorText.Visibility = Visibility.Visible;",
    "args.Cancel = true;",
):
    require(token in create_dialog, "CreateCategory dialog duplicate-name guard missing: " + token)
require(shell.count("ShowCustomizeDialogAsync(dialog)") == 1,
        "shell dialog helper call count unexpectedly changed")

# 11) The repeatable host regression exists and links the real production files.
project = LAYOUT_TESTS / "mpv-settings-layout-test.csproj"
require(project.is_file(), "tests/settings-layout host project missing")
project_text = read(project)
for include in (
    r"src\mpvw-app\Domains\Settings\SettingsPage.Options.Layout.cs",
    r"src\mpvw-app\Domains\Settings\Layout\LayoutDraft.cs",
    r"src\mpvw-app\Domains\Settings\Layout\SettingsLayout.cs",
    r"src\mpvw-app\Domains\Settings\Layout\SettingsLayoutJsonContext.cs",
    r"src\mpvw-app\Domains\Settings\Layout\CustomizeExitFlow.cs",
    r"src\mpvw-app\Infrastructure\Common\Utils\AtomicFile.cs",
):
    require(include in project_text, "host project does not link real production file: " + include)
for name in ("Ui27BaselineDefectTests.cs", "Ui27EditingPersistenceTests.cs", "LayoutFixture.cs", "TestHost.cs"):
    require((LAYOUT_TESTS / name).is_file(), "host test file missing: " + name)
test_text = read(LAYOUT_TESTS / "Ui27BaselineDefectTests.cs") + read(LAYOUT_TESTS / "Ui27EditingPersistenceTests.cs")
required_tests = (
    "ReorderInOneCategoryKeepsOtherCategoriesAndRoundTrips",
    "ReorderInsideVideoFolderKeepsProgramAndRowsOutsideThePane",
    "ReorderWithHiddenRowKeepsItsOrderSlotAndRestoresIt",
    "SameFolderNameInTwoCategoriesGetsDistinctIdsAndKeepsBothFolders",
    "MoveSectionFromTreeSwapsWithTheNextTreeFolderNotAnInvisibleColumn",
    "PaneHeadingMoveSectionStillMovesPaneOnlyColumns",
    "BuiltInFolderRenameReachesRowCaptionsAndClearingRestoresBuiltIn",
    "DeleteCustomSectionRestoresRowsAndLeavesNoEmptyEntries",
    "MoveRowToSectionRejectsOtherCategoryAndUnknownTargets",
    "UndoRedoNewEditClearsRedoAndReopenReadsLiveEdits",
    "DiscardRestoresSessionStartOnDiskAndInMemoryAndSurvivesReopen",
    "FailedLiveWriteKeepsDraftAndPriorFileThenRetryClearsTheFailure",
    "HidingRowAndFolderFlipsTheVisibilityFlagsBrowseAndSearchRead",
    "HiddenEmptyCustomFolderPlaceholderFollowsHiddenState",
    "ShowingARowHiddenOnlyWithItsFolderRestoresThatFolder",
    "StoreTreeOrderPersistsRootAndFolderOrderAcrossReopen",
    "CreateCategoryRejectsCaptionsAlreadyShownByAnotherCategory",
)
for name in required_tests:
    require(("void " + name + "(") in test_text, "host regression missing: " + name)
require(test_text.count("[Test]") >= 26, "host regression test count unexpectedly small")
require('AppData.Root = _root;' in test_text and 'Path.GetTempPath()' in test_text,
        "host tests must write only under a per-test temp root")

print("OK: UI27 customize editing/persistence contracts hold "
      "(real-layout host links, merge order, folder ids, tree moves, rename/hide/drop guards)")
