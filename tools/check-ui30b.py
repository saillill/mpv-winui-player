#!/usr/bin/env python3
"""UI30b real-device defect contracts.

F1  empty custom folders take part in the same stable SectionOrder pass as
    populated folders, and a new empty folder is not pre-ranked before the
    user orders it;
F2  a standard keyboard-focusable restore button lives in the visible
    customize tree toolbar, is collapsed when nothing is hidden, shares the
    original paired restore action, and has localized name/tooltip copy.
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
TESTS = ROOT / "tests" / "settings-layout"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit("FAIL: " + message)


def method_body(source: str, marker: str) -> str:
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


def between(text: str, start: str, end: str, label: str) -> str:
    a = text.find(start)
    require(a >= 0, label + " start marker missing: " + start)
    b = text.find(end, a + len(start))
    require(b >= 0, label + " end marker missing: " + end)
    return text[a:b]


options_layout = read(SETTINGS / "SettingsPage.Options.Layout.cs")
customize = read(SETTINGS / "SettingsPage.Customize.cs")
shell = read(SETTINGS / "SettingsPage.CustomizeShell.cs")
tree = read(SETTINGS / "SettingsPage.CustomizeTree.cs")
sections = read(SETTINGS / "SettingsPage.CustomizeSections.cs")
page_xaml = read(SETTINGS / "SettingsPage.xaml")
page_cs = read(SETTINGS / "SettingsPage.xaml.cs")
host_project = read(TESTS / "mpv-settings-layout-test.csproj")
host_tests = read(TESTS / "Ui30bLayoutTests.cs")


# ---- F1: empty placeholders are ordered by the one rank pass ----------------
apply = method_body(options_layout, "private void ApplySectionLayout(")
append_call = "AppendEmptyCustomFolders(options);"
require(apply.count(append_call) == 1, "ApplySectionLayout must append placeholders once")
rank_pos = apply.find("var rank = new Dictionary<string, int>")
append_pos = apply.find(append_call)
sort_pos = apply.find("var reordered = options")
header_pos = apply.find("RecomputeSectionHeaders(options);")
require(0 <= rank_pos < append_pos < sort_pos < header_pos,
        "empty placeholders must exist before the stable SectionOrder rank sort and header pass")
require("rankKey: option.SectionId is { } id && rank.TryGetValue(id, out var r) ? r : int.MaxValue" in apply,
        "F1 rank lookup must use each option's stable SectionId, not its caption/name")
require("options.Add(placeholder);" in method_body(options_layout, "private void AppendEmptyCustomFolders("),
        "empty-folder placeholders must keep entering the shared option list")

create = method_body(options_layout, "internal void CreateSection(")
require("_layout.SectionOrder" not in create,
        "CreateSection must leave a new folder unranked until an explicit reorder or its first row")
require("var firstRowInNewFolder = sectionId is not null" in options_layout
        and "_layout.SectionOrder.Insert(0, sectionId!);" in options_layout
        and "_layout.SectionOrder.Add(sectionId!);" in options_layout,
        "the first real row moved into a new unranked folder must keep its legacy placement")

require("SettingsPage.CustomizeSections.cs" in host_project,
        "layout host no longer compiles the real customize tree folder-list projection")
require("private List<(string Id, string Caption, bool IsCustom)> SectionsOf(string categoryKey)" in sections,
        "real SectionsOf projection missing from its pure partial")
require("SectionsOf(categoryKey)" in tree, "BuildCustomizeTree no longer consumes the compiled SectionsOf projection")
for name in (
    "EmptyFolderMoveUpReordersOptionsAndTreeAcrossReopenWithoutMergingSameNameFolders",
    "EmptyAndPopulatedFoldersShareOneOrderThroughHideRestoreAndReopen",
):
    require(f"public void {name}(" in host_tests, "UI30b layout regression missing: " + name)


# ---- F2: visible, accessible, state-bound restore entry ----------------------
restore_block = between(
    page_xaml, 'x:Name="CustomizeRestoreHiddenButton"', "</Button>", "customize tree restore button")
for token in (
    "Click=\"CustomizeRestoreHidden_Click\"",
    'Visibility="Collapsed"',
    'MinWidth="0"',
    'Padding="{StaticResource MpvCompactButtonPadding}"',
    "<FontIcon",
    "MpvInlineIconSize",
):
    require(token in restore_block, "F2 tree restore button missing token: " + token)
require("IsTabStop=\"False\"" not in restore_block and "IsEnabled=\"False\"" not in restore_block,
        "restore button must remain a normal keyboard-focusable, enabled Button")
require("Content=\"" not in restore_block, "restore button should stay a concise glyph button, not a long caption")

sidebar = between(page_xaml, 'x:Name="SidebarPanel"', 'x:Name="ExpandSidebarButton"', "visible customize sidebar")
require('x:Name="CustomizeRestoreHiddenButton"' in sidebar,
        "restore button must be in the visible customize tree toolbar (SidebarPanel header)")
require(sidebar.index('x:Name="CustomizeRestoreHiddenButton"') < sidebar.index('x:Name="FolderTree"'),
        "restore button must precede the tree and stay outside its scroller")
require('x:Name="CustomizeRestoreHiddenButton"' not in between(
        page_xaml, 'x:Name="CustomizePaneBar"', "<!-- The one scrolling surface", "right pane bar"),
        "restore button must not be squeezed into the right pane toolbar")
require('x:Name="CategoryNav"' in page_xaml and 'x:Name="CustomizeRestoreHiddenButton"' not in between(
        page_xaml, 'x:Name="CategoryNav"', 'x:Name="CustomizeRoot"', "hidden CategoryNav"),
        "the new restore control must not live in the hidden CategoryNav")

chrome = method_body(customize, "private void ApplyCustomizeChrome()")
for token in (
    "AutomationProperties.SetName(CustomizeRestoreHiddenButton, lang.CustomizeRestoreCategories);",
    "ToolTipService.SetToolTip(CustomizeRestoreHiddenButton, lang.CustomizeRestoreCategories);",
    "CustomizeRestoreHiddenButton.Visibility = HasHiddenLayoutEntries ? Visibility.Visible : Visibility.Collapsed;",
):
    require(token in chrome, "F2 restore chrome/state contract missing: " + token)

restore_handler = method_body(shell, "private void CustomizeRestoreHidden_Click(")
require("EditLayout(RestoreHiddenLayout, RebuildLocalizedContent);" in restore_handler,
        "restore click must go through EditLayout so undo/dirty/discard/save use the existing draft boundary")
bar_layout = method_body(shell, "private void UpdateCustomizePaneBarLayout()")
require("CustomizeRestoreHiddenButton" not in bar_layout,
        "narrow-pane caption folding must never hide the restore button")
require("CustomizeRestoreHiddenButton" in chrome,
        "localized accessible name/tooltip and hidden-state visibility must be refreshed on every rebuild")

state_prop = "internal bool HasHiddenLayoutEntries =>\n        _layout.HiddenCategories.Count > 0 || _layout.HiddenSections.Count > 0;"
require(state_prop in options_layout,
        "shared hidden-state predicate for the visible entry missing")
restore_layout = method_body(options_layout, "internal void RestoreHiddenLayout()")
require("RestoreHiddenCategories();" in restore_layout and "RestoreHiddenSections();" in restore_layout,
        "RestoreHiddenLayout must reuse both original restore operations")
rebuild_nav = method_body(page_cs, "private void RebuildNavigationItems(")
require("if (_customizeMode && HasHiddenLayoutEntries)" in rebuild_nav,
        "the legacy CategoryNav footer must share the same hidden-state predicate")
require("EditLayout(RestoreHiddenLayout, RebuildLocalizedContent);" in rebuild_nav,
        "the legacy CategoryNav footer must call the same shared restore action")

print("OK: UI30b F1 empty/populated folders share stable SectionOrder and tree projection; "
      "F2 visible tree-toolbar restore is state-bound, accessible, narrow-safe and uses the draft/restore core")
