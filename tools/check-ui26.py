#!/usr/bin/env python3
"""UI26 customize-layout editor contract.

The customize mode was already a complete layout editor; this round makes the
editing surface read as one WinUI settings system without changing what the
editor can do. The checker pins the structural decisions that are easy to
regress in a later XAML/C# edit:

  * the pane toolbar (title, show-hidden, new column, new folder) is a fixed
    row of the pane, outside the cards' ScrollViewer, and the sidebar header
    stays outside the tree scroll;
  * one shared WinUI surface vocabulary (card metrics, group heading, hidden
    badge, toolbar divider) replaces the per-template cards and ad-hoc values;
  * hidden state is named (badge on tree nodes, folder headings and cards)
    instead of only fading a whole row, and selection stays legible;
  * navigation (selecting a tree node) and actions (the node's trailing menu,
    the card's pencil / more buttons) are separate controls, and every node
    type reaches its actions (rename, new folder, move, hide, delete);
  * the low-frequency/duplicative copy is removed: no stale sidebar hint, no
    pane title repeated as the first group heading, no second toolbar owner;
  * narrow panes stay usable: captions drop to icon-only (glyphs, tooltips and
    UIA names stay), long text wraps instead of clipping, and a narrow window
    opens the editor with the sidebar on its arrow rail;
  * the four new captions stay a restricted bilingual fallback family and no
    earlier exemption is widened.

The existing UI25 exit/save-failure contract and the UI23/UI24 route/search
checkers remain the authority for those behaviours; this file only adds the
UI26 surface contract on top of them.
"""
from __future__ import annotations

import json
import re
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
LANG = APP / "Lexicon" / "Language"
LANGUAGES = APP / "Languages"
STYLES = APP / "Styles"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit("FAIL: " + message)


def between(text: str, start: str, end: str, label: str) -> str:
    a = text.find(start)
    require(a >= 0, label + " start marker missing: " + start)
    b = text.find(end, a + len(start))
    require(b >= 0, label + " end marker missing: " + end)
    return text[a:b]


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


def before(body: str, first: str, second: str, label: str) -> None:
    a = body.find(first)
    b = body.find(second)
    require(a >= 0, label + " missing: " + first)
    require(b >= 0, label + " missing: " + second)
    require(a < b, label + " order must be: " + first + " before " + second)


page_xaml = read(SETTINGS / "SettingsPage.xaml")
page_cs = read(SETTINGS / "SettingsPage.xaml.cs")
customize = read(SETTINGS / "SettingsPage.Customize.cs")
shell = read(SETTINGS / "SettingsPage.CustomizeShell.cs")
tree = read(SETTINGS / "SettingsPage.CustomizeTree.cs")
tree_helpers = read(SETTINGS / "TreeHelpers.cs")
node_content = read(SETTINGS / "TreeViewNodeContent.cs")
options_layout = read(SETTINGS / "SettingsPage.Options.Layout.cs")
list_xaml = read(CONTROLS / "OptionListControl.xaml")
list_cs = read(CONTROLS / "OptionListControl.xaml.cs")
edit_text = read(CONTROLS / "OptionEditText.cs")
option_cs = read(CONTROLS / "Option.cs")
header_cs = read(CONTROLS / "SectionHeaderItem.cs")
shell_styles = read(STYLES / "SettingsShell.xaml")
applang = read(LANG / "AppLang.cs")
ui26_lang = read(LANG / "AppLang.Ui26.cs")
localization = read(ROOT / "tools" / "check-localization.py")

# ---- 1. Fixed actions vs scrolling content ---------------------------------
require('x:Name="CustomizePane"' in page_xaml, "fixed pane host missing")
require('x:Name="CustomizePaneBar"' in page_xaml, "pane toolbar missing")
require('x:Name="CustomizePaneScroll"' in page_xaml, "pane scroll host missing")
require('SizeChanged="CustomizePane_SizeChanged"' in page_xaml, "responsive pane hook missing")
require(page_xaml.index('x:Name="CustomizePaneBar"') < page_xaml.index('x:Name="CustomizePaneScroll"'),
        "pane toolbar must be declared above the scrolling surface")
scroll_block = between(page_xaml, 'x:Name="CustomizePaneScroll"', "</ScrollViewer>", "pane scroll block")
require('x:Name="CustomizeOptionsControl"' in scroll_block,
        "the card list must be the scrolling content of the pane")
require('x:Name="CustomizePaneBar"' not in scroll_block,
        "pane toolbar must not sit inside the scrolling content")
bar_block = between(page_xaml, 'x:Name="CustomizePaneBar"', "<!-- The one scrolling surface", "pane bar block")
require('x:Name="CustomizePaneTitleText"' in bar_block, "pane title missing from fixed bar")
for name in ("CustomizeShowHiddenToggle", "CustomizeNewColumnButton", "CustomizeNewSectionButton"):
    require('x:Name="%s"' % name in bar_block, "pane action missing from fixed bar: " + name)
require('x:Name="CustomizeOptionsControl"' not in bar_block, "pane bar must not own the list")

# Sidebar: header fixed, only the tree scrolls.
require(page_xaml.index('x:Name="AddCategoryButton"') < page_xaml.index('x:Name="FolderTree"'),
        "sidebar header must precede the tree scroll")
tree_scroll = between(page_xaml, '<ScrollViewer Grid.Row="1" Padding="4,0,4,8">', "</ScrollViewer>", "tree scroll block")
require('x:Name="FolderTree"' in tree_scroll, "FolderTree must live in its own scroller")
require('x:Name="AddCategoryButton"' not in tree_scroll, "sidebar add button must not scroll with the tree")

# The list control renders rows only now: no second toolbar owner.
for forbidden in ("CustomizeBar", "NewColumnButton", "NewSectionButton", "ShowHiddenToggle", "PaneTitleText"):
    require(forbidden not in list_xaml, "OptionListControl.xaml still owns customize toolbar part: " + forbidden)
for forbidden in ("CustomizeBar", "NewColumnButton", "NewSectionButton", "ShowHiddenToggle",
                  "PaneTitleText", "HeaderText", "CreateSectionRequested", "CreateColumnRequested"):
    require(forbidden not in list_cs, "OptionListControl.xaml.cs still references removed toolbar part: " + forbidden)
require('Grid.Row="1"' not in list_xaml, "OptionListControl root still has a second toolbar row")
require('x:Name="OptionListView"' in list_xaml, "OptionListView missing from list control")

# ---- 2. One WinUI surface vocabulary ---------------------------------------
for key in ("MpvCustomizeCardStyle", "MpvCustomizeGroupHeaderStyle",
            "MpvCustomizeHiddenBadgeStyle", "MpvCustomizeHiddenBadgeTextStyle",
            "MpvCustomizeToolbarDividerStyle", "MpvCustomizeCardMargin",
            "MpvCustomizeCardPadding", "MpvCustomizeCardMinHeight",
            "MpvCustomizePaneBarMargin", "MpvCustomizeGroupHeaderMargin",
            "MpvCustomizeSplitterMargin"):
    require('x:Key="%s"' % key in shell_styles, "shared customize style token missing: " + key)
card_style = between(shell_styles, 'x:Key="MpvCustomizeCardStyle"', "</Style>", "customize card style")
for token in ("CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush",
              "MpvCustomizeCardPadding", "MpvCustomizeCardMinHeight", 'Value="1"'):
    require(token in card_style, "customize card style missing token: " + token)
group_style = between(shell_styles, 'x:Key="MpvCustomizeGroupHeaderStyle"', "</Style>", "group header style")
require("BodyStrongTextBlockStyle" in group_style and 'TextWrapping" Value="Wrap"' in group_style,
        "group heading style must derive from the WinUI BodyStrong ramp and wrap")
badge_style = between(shell_styles, 'x:Key="MpvCustomizeHiddenBadgeStyle"', "</Style>", "hidden badge style")
require("SubtleFillColorSecondaryBrush" in badge_style, "hidden badge must use a WinUI theme brush")
divider_style = between(shell_styles, 'x:Key="MpvCustomizeToolbarDividerStyle"', "</Style>", "toolbar divider style")
require("DividerStrokeColorDefaultBrush" in divider_style, "toolbar divider must use the theme divider brush")

customize_tpl = between(list_xaml, 'x:Key="CustomizeTemplate"', "</DataTemplate>", "CustomizeTemplate")
section_tpl = between(list_xaml, 'x:Key="CustomizeSectionTemplate"', "</DataTemplate>", "CustomizeSectionTemplate")
splitter_tpl = between(list_xaml, 'x:Key="CustomizeSplitterTemplate"', "</DataTemplate>", "CustomizeSplitterTemplate")
require('Style="{StaticResource MpvCustomizeCardStyle}"' in customize_tpl,
        "customize card must use the shared WinUI card style")
require('Style="{StaticResource BodyTextBlockStyle}"' in customize_tpl and 'FontWeight="SemiBold"' not in customize_tpl,
        "customize card label must use the body ramp, not a heavier ad-hoc weight")
require(customize_tpl.count('Opacity="{x:Bind CardOpacity, Mode=OneWay}"') == 2,
        "only the drag handle and text content may fade for hidden rows; actions/badge stay crisp")
require('Style="{StaticResource MpvCustomizeGroupHeaderStyle}"' in section_tpl,
        "pane folder heading must use the shared group heading style")
require("CardBackgroundFillColorSecondaryBrush" not in section_tpl and "CornerRadius" not in section_tpl,
        "pane folder heading must be a flat group heading, not another card")
require("MpvCustomizeHiddenBadgeStyle" in section_tpl and "MpvCustomizeHiddenBadgeStyle" in customize_tpl,
        "folder heading and card must share the hidden badge style")
require("DividerStrokeColorDefaultBrush" in splitter_tpl,
        "unfiled splitter must use the theme divider brush")
require('Style="{StaticResource MpvCustomizeToolbarDividerStyle}"' in page_xaml,
        "footer history/commit groups must share the toolbar divider style")
apply_btn = between(page_xaml, 'x:Name="CustomizeApplyButton"', "</Button>", "CustomizeApplyButton")
require('Style="{StaticResource AccentButtonStyle}"' in apply_btn,
        "Apply & exit must use the WinUI accent button style")
require('x:Name="CustomizeHistoryDivider"' in page_xaml,
        "footer customize actions must separate history from commit")

# ---- 3. Explicit state; navigation vs actions ------------------------------
require("public Microsoft.UI.Xaml.Visibility HiddenBadgeVisibility" in option_cs,
        "Option hidden badge visibility property missing")
require("nameof(HiddenBadgeVisibility)" in option_cs,
        "Option must notify HiddenBadgeVisibility when the hidden state changes")
require("public string HiddenBadge" in edit_text and "HiddenBadge = lang.CustomizeHiddenBadge;" in edit_text,
        "row edit text must carry the localized hidden badge caption")
require('Visibility="{x:Bind HiddenBadgeVisibility, Mode=OneWay}"' in customize_tpl
        and 'Text="{x:Bind Edit.HiddenBadge, Mode=OneWay}"' in customize_tpl,
        "customize card must bind hidden state to the named badge")
require("public Microsoft.UI.Xaml.Visibility HiddenBadgeVisibility" in header_cs
        and "public string HiddenBadgeText" in header_cs
        and "AppContext.AppLang.CustomizeHiddenBadge" in header_cs,
        "folder heading must expose hidden badge state and text")
require("HiddenBadgeVisibility, Mode=OneTime" in section_tpl and "HiddenBadgeText, Mode=OneTime" in section_tpl,
        "folder heading must bind hidden badge state and text")
for helper in ("public static Visibility HiddenVisibility", "public static string HiddenBadgeText",
               "public static string MoreNameFor", "0.6"):
    require(helper in tree_helpers, "tree helpers missing UI26 helper: " + helper)
require("IsHidden ? $\"{Text} ({AppContext.AppLang.CustomizeHiddenBadge})\" : Text" in node_content,
        "tree node accessible fallback must include the hidden state")

tree_tpl = between(page_xaml, '<DataTemplate x:DataType="TreeViewNode">', "</DataTemplate>", "tree node template")
require("local:TreeHelpers.HiddenVisibility(Content)" in tree_tpl
        and "local:TreeHelpers.HiddenBadgeText(Content)" in tree_tpl,
        "tree node must show the hidden badge through helpers")
require('TextWrapping="Wrap"' in tree_tpl and "CharacterEllipsis" not in tree_tpl,
        "tree node labels must wrap instead of clipping long names")
require('Click="TreeNodeMore_Click"' in tree_tpl and 'Tag="{x:Bind}"' in tree_tpl,
        "every tree node must expose its action menu from a dedicated button")
require("local:TreeHelpers.MoreNameFor(Content)" in tree_tpl,
        "tree node more button must carry an accessible name/tooltip")
require("EditVisibility" not in tree_tpl and "EditTreeNode_Click" not in tree_tpl,
        "the custom-folder-only inline pencil must be replaced by the per-node action button")
require('ContextFlyout="{x:Bind local:TreeHelpers.MenuFor(Content), Mode=OneWay}"' in tree_tpl,
        "right-click action menu must remain available on tree nodes")
require("EditTreeNode_Click" not in shell, "removed inline pencil handler still present")
more_handler = method_body(shell, "private void TreeNodeMore_Click(")
require("content.Edit.Menu.ShowAt(anchor)" in more_handler
        and "Tag: TreeViewNode { Content: TreeViewNodeContent content }" in more_handler,
        "tree node more button must open the same menu as right-click")
require("private void CustomizeShowHiddenToggle_Click(" in shell
        and "CustomizeOptionsControl.SetShowHidden(CustomizeShowHiddenToggle.IsChecked == true)" in shell,
        "show-hidden toggle must drive the list control state")
# UI26 review guard: the always-visible trailing buttons (tree node, card, folder
# heading) and right-click menus open flyouts. Escape while any customize action
# flyout is open must dismiss only the flyout, never also start the exit flow.
escape_body = method_body(shell, "internal bool TryHandleEscape()")
require("if (_openTreeNodeMenus > 0 || _optionListMenuOpen)" in escape_body,
        "Esc on an open customize flyout must be consumed before exit")
require(escape_body.index("_openTreeNodeMenus > 0") < escape_body.index("RequestCustomizeExitAsync(CustomizeExitTrigger.Escape)"),
        "open-flyout Esc guard must precede the exit request")
restore_selection = method_body(tree, "private void RestoreTreeSelection()")
require("RememberTreeNode(target);" in restore_selection
        and "UpdateCustomizePane();" in restore_selection
        and restore_selection.index("RememberTreeNode(target);") > restore_selection.index("FolderTree.SelectedNode = target;"),
        "narrow collapsed tree must record the initial selection and fill the pane explicitly")
require("TrackTreeNodeMenu(edit.Menu);" in tree
        and "menu.Opening += (_, _) => _openTreeNodeMenus++;" in shell
        and "if (_openTreeNodeMenus > 0) _openTreeNodeMenus--;" in shell,
        "tree-node flyout open state must be tracked for the Escape guard")
require("public event Action<bool>? MenuOpenChanged;" in edit_text
        and "menu.Opening += (_, _) => MenuOpenChanged?.Invoke(true);" in edit_text
        and "menu.Closed += (_, _) => MenuOpenChanged?.Invoke(false);" in edit_text
        and "RowMenu = menu;\n        TrackMenu(menu);" in edit_text
        and "        TrackMenu(Menu);" in edit_text,
        "OptionEditText row/node flyouts must report open/closed")
require('Opening="CustomizeInlineMenu_Opening" Closed="CustomizeInlineMenu_Closed"' in list_xaml
        and list_xaml.count('Opening="CustomizeInlineMenu_Opening"') == 2,
        "both inline customize flyouts must report open/closed")
require("public event Action<bool>? CustomizeMenuOpenChanged;" in list_cs
        and "edit.MenuOpenChanged += NoteEditMenuState;" in list_cs
        and "TrackEditMenu(option.Edit);" in list_cs
        and "CustomizeMenuOpenChanged?.Invoke(isOpen);" in list_cs
        and "list.CustomizeMenuOpenChanged += open => _optionListMenuOpen = open;" in customize,
        "customize list flyout open state must be tracked for the Escape guard")
require("public void SetShowHidden(bool showHidden)" in list_cs, "list control SetShowHidden missing")
require("if (ShowHidden == showHidden)" in list_cs and "ShowHidden = showHidden;" in list_cs,
        "SetShowHidden must be idempotent and keep state on the control")

# Every node reaches its actions; folder move stays on both tree and heading.
menu_build = method_body(edit_text, "public void BuildMenu(")
for token in ("Action? moveUp = null", "Action? moveDown = null", "MoveUpCaption", "MoveDownCaption",
              "RenameCaption", "HideSectionCaption", "DeleteSectionCaption", "CustomizeNewSubmenu"):
    require(token in menu_build or token in edit_text, "node menu contract missing: " + token)
require("if (moveUp is not null)" in menu_build and "if (moveDown is not null)" in menu_build,
        "node menu must add move entries only when a folder supplies them")
require("moveUp: categoryKey is null ? null : () => EditLayout(" in tree
        and "MoveSection(sectionId!, -1, CategoryCaptionForKey(categoryKey))" in tree
        and "MoveSection(sectionId!, 1, CategoryCaptionForKey(categoryKey))" in tree,
        "tree folder menu must move the folder in its own category")
require("internal void MoveSection(string sectionId, int delta, string? categoryCaption = null)" in options_layout
        and "var category = categoryCaption ?? CurrentCategory;" in options_layout,
        "MoveSection must accept the tree node's category instead of relying on stale selection")

# ---- 4. Less duplicate copy / fewer redundant layers -----------------------
require("TreeHintText" not in page_xaml and "TreeHintText" not in customize,
        "stale sidebar hint must be removed, not left as dead copy")
chrome = method_body(customize, "private void ApplyCustomizeChrome()")
for token in ("TreeTitleText.Text = lang.CustomizeTreeTitle;",
              "AddCategoryButtonText.Text = lang.CustomizeTreeAdd;",
              "ToolTipService.SetToolTip(AddCategoryButton, lang.CustomizeTreeAddHint);",
              "CustomizeShowHiddenText.Text = lang.CustomizeShowHidden;",
              "CustomizeNewColumnText.Text = lang.CustomizeNewColumn;",
              "CustomizeNewSectionText.Text = lang.CustomizeNewSubmenu;"):
    require(token in chrome, "customize chrome copy missing: " + token)
require("CustomizeAddTopLevel" not in chrome,
        "sidebar header must no longer use the misleading add-category caption/hint")
require("UpdateCustomizePaneBarLayout();" in chrome, "chrome pass must re-assert compact bar layout")
for name in ("AddCategoryButton", "CollapseSidebarButton", "ExpandSidebarButton", "CustomizeShowHiddenToggle",
             "CustomizeNewColumnButton", "CustomizeNewSectionButton"):
    require("AutomationProperties.SetName(%s," % name in chrome,
            "UIA name missing for customize control: " + name)
for name in ("CustomizeShowHiddenToggle", "CustomizeNewColumnButton", "CustomizeNewSectionButton",
             "AddCategoryButton", "CollapseSidebarButton", "ExpandSidebarButton"):
    require("ToolTipService.SetToolTip(%s," % name in chrome,
            "tooltip missing for customize control: " + name)
require("CustomizeShowHiddenToggle.IsChecked = CustomizeOptionsControl.ShowHidden;" in chrome,
        "toggle must re-assert the list control's ShowHidden state on every rebuild")
require("CustomizeOptionsControl.HeaderText" not in tree and "CustomizePaneTitleText.Text = title;" in tree,
        "pane title must come from the fixed pane bar, not the list control")
require("CustomizeOptionsControl.SuppressSectionHeaderId = _treeSelectedIsSection ? _treeSelectedKey : null;" in tree,
        "pane must suppress the selected folder's duplicate group heading")
require("public string? SuppressSectionHeaderId { get; set; }" in list_cs,
        "list control must expose the heading suppression id")
require("if (!string.Equals(option.SectionId, SuppressSectionHeaderId, StringComparison.Ordinal))" in list_cs,
        "list control must skip only the suppressed folder's heading")
require("editLastSection = option.SectionId;" in list_cs,
        "suppression must still advance the section tracking so later rows stay grouped")
require("TreeTitleText.Text = AppContext.AppLang.CustomizeTreeTitle;" in tree,
        "tree rebuild must keep the new sidebar title")

# ---- 5. Narrow panes stay usable --------------------------------------------
bar_layout = method_body(shell, "private void UpdateCustomizePaneBarLayout()")
require("CustomizePaneCompactThreshold = 560" in shell, "pane compact threshold missing")
for token in ("var width = CustomizePane.ActualWidth;", "width < CustomizePaneCompactThreshold",
              "Visibility.Collapsed : Visibility.Visible",
              "CustomizeShowHiddenText.Visibility = visibility;",
              "CustomizeNewColumnText.Visibility = visibility;",
              "CustomizeNewSectionText.Visibility = visibility;"):
    require(token in bar_layout, "responsive pane bar logic missing: " + token)
size_handler = method_body(shell, "private void CustomizePane_SizeChanged(")
require("UpdateCustomizePaneBarLayout()" in size_handler,
        "pane bar must update when its width changes")
for handler, call in (("CustomizeNewColumn_Click", "CreatePaneColumnInteractiveAsync()"),
                      ("CustomizeNewSection_Click", "CreateSectionInteractiveAsync()")):
    body = method_body(shell, "private async void " + handler)
    require("await " + call in body, handler + " must call the existing page method " + call)
require("private void CustomizePane_SizeChanged" in shell, "pane SizeChanged handler missing")

enter = method_body(customize, "private void EnterCustomizeMode()")
before(enter, "SetSidebarCollapsed(false);", "RebuildLocalizedContent();", "customize entry order")
require("XamlRoot?.Size.Width is > 0 and < 680" in enter and "SetSidebarCollapsed(true);" in enter,
        "narrow window must start customize mode with the sidebar on its arrow rail")
require("SetSidebarCollapsed(false);" in enter,
        "customize entry must still keep the expanded default path for wide windows")
for label, body in (("CustomizeTemplate", customize_tpl), ("CustomizeSectionTemplate", section_tpl)):
    require('TextWrapping="Wrap"' in body or "MpvCustomizeGroupHeaderStyle" in body,
            label + " must wrap long copy instead of clipping it")
require("MpvCustomizeGroupHeaderStyle" in page_xaml, "pane title/sidebar title must wrap through the shared group style")
require('Value="NoWrap"' in between(shell_styles, 'x:Key="MpvCustomizeHiddenBadgeTextStyle"', "</Style>", "badge text style"),
        "hidden badge caption is a short label and stays on one line")

# ---- 6. Existing customize capabilities survive -----------------------------
wire = method_body(customize, "private void WireCustomizeEvents(")
for token in ("list.HideRequested", "list.UnhideRequested", "list.OrderChanged", "list.SectionMoveRequested",
              "list.SectionHiddenChanged", "list.SectionDeleteRequested", "list.MoveRowRequested",
              "list.PaneJoinRequested", "list.RenameRowRequested", "list.RenameSectionRequested"):
    require(token in wire, "existing customize capability wiring lost: " + token)
for token in ('CanDragItems="True"', 'CanReorderItems="True"', 'AllowDrop="True"'):
    require(token in list_xaml, "list drag/reorder capability missing: " + token)
tree_view = between(page_xaml, 'x:Name="FolderTree"', "</TreeView>", "FolderTree block")
for token in ('AllowDrop="True"', 'CanDragItems="True"', 'CanReorderItems="True"'):
    require(token in tree_view, "tree drag/reorder capability missing: " + token)
for token in ("DragItemsCompleted=\"FolderTree_DragItemsCompleted\"", "SelectionChanged=\"FolderTree_SelectionChanged\"",
              "ItemInvoked=\"FolderTree_ItemInvoked\""):
    require(token in tree_view, "tree interaction wiring missing: " + token)
for handler in ("RenameSection_Click", "SectionMoveUp_Click", "SectionMoveDown_Click", "SectionHide_Click",
                "SectionDelete_Click", "RenameRow_Click", "ToggleRowHidden_Click", "EditRowInline_Click"):
    require(("private void " + handler + "(") in list_cs, "existing list action handler lost: " + handler)
    require(('Click="' + handler + '"') in list_xaml, "existing list action menu entry lost: " + handler)
for token in ("_ = ShowExitPromptAsync()", "CloseAfterCustomizeExit()", "SaveLayout()"):
    require(token in shell, "UI25 exit/save path token missing: " + token)
update_options = method_body(page_cs, "private void UpdateOptions()")
require('FooterBorder.Visibility = _customizeMode ? Visibility.Visible : Visibility.Collapsed;' in update_options,
        "browsing must still never show the edit footer")
require('var showTools = !_customizeMode && CurrentCategoryKey == "about";' in update_options,
        "customize toggle visibility rule changed")

# ---- 7. Restricted bilingual fallback for the UI26 captions -----------------
ui26_expected = {"CustomizeTreeTitle", "CustomizeTreeAdd", "CustomizeTreeAddHint", "CustomizeHiddenBadge"}
declared = set(re.findall(r"public string (\w+) \{ get; set; \}", ui26_lang))
require(declared == ui26_expected, "AppLang.Ui26.cs differs from pinned UI26 family: " + str(sorted(declared ^ ui26_expected)))
restore = method_body(ui26_lang, "internal void RestoreUi26Fallback()")
for name in sorted(ui26_expected):
    require("defaults.%s" % name in restore and "%s = defaults.%s;" % (name, name) in restore,
            "RestoreUi26Fallback must reset " + name)
apply_json = method_body(applang, "internal void ApplyJson(JsonElement root)")
before(apply_json, "RestoreUi25Fallback();", "RestoreUi26Fallback();", "UI26 fallback after UI25")
before(apply_json, "RestoreUi26Fallback();", "var map = WritablePropertyMap();", "UI26 fallback before overlay")
for token in ("UI26_BILINGUAL_KEYS = frozenset({", '"CustomizeTreeTitle", "CustomizeTreeAdd", "CustomizeTreeAddHint",',
              '"CustomizeHiddenBadge",', "AppLang.Ui26.cs differs from the pinned UI26 bilingual fallback contract",
              "allowed_fallback_keys |= declared_ui26_contract & UI26_BILINGUAL_KEYS"):
    require(token in localization, "pinned UI26 localization contract missing: " + token)
require("UI25_BILINGUAL_KEYS = frozenset({" in localization and '"CustomizeSaveFailedNotice",' in localization,
        "the earlier UI25 pinned fallback family must stay in place")
for code in ("en-US", "zh-CN"):
    data = json.loads((LANGUAGES / (code + ".json")).read_text(encoding="utf-8-sig"))
    for key in sorted(ui26_expected):
        require(isinstance(data.get(key), str) and data[key].strip(), code + " must author " + key)
for code in ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW"):
    data = json.loads((LANGUAGES / (code + ".json")).read_text(encoding="utf-8-sig"))
    for key in sorted(ui26_expected):
        require(key not in data, code + " must stay byte-clean of the UI26-only key " + key)

print("OK: UI26 customize editor surface (fixed pane bar, WinUI card/heading/badge, explicit hidden state, "
      "node action menu, narrow-width bar, bilingual fallback) contracts hold")
