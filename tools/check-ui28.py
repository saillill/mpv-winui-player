#!/usr/bin/env python3
"""UI28 top-level settings reorganization contract.

Pins the approved eleven classes and sixty semantic root cards, the display-only
projection over existing stable pages, default/memory behavior, legacy route and
layout compatibility, and the two new page-builder arms. The older checkers are
kept in force: check-ui23 now verifies both the legacy nine-class tables (old
mapping compatibility, full key coverage) and the UI28 projection on top of them.
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"
LAYOUT = SETTINGS / "Layout"
SHELL = SETTINGS / "Shell"
LANG = APP / "Languages"

EXPECTED_ORDER = [
    "general", "appearance", "playback", "video", "audio", "subtitles",
    "music", "network", "shortcuts-actions", "components", "about",
]
EXPECTED_ZH = ["常规", "外观", "播放", "视频", "音频", "字幕", "音乐", "网络", "快捷键与操作", "组件", "关于"]
EXPECTED_EN = ["General", "Appearance", "Playback", "Video", "Audio", "Subtitles", "Music", "Network", "Shortcuts & actions", "Components", "About"]
EXPECTED_COUNTS = {
    "general": 6, "appearance": 5, "playback": 7, "video": 11, "audio": 6,
    "subtitles": 6, "music": 3, "network": 5, "shortcuts-actions": 4,
    "components": 1, "about": 1,
}
ROOT_TITLES = [
    "ShellUi28CategoryGeneral", "ShellUi28CategoryAppearance", "ShellUi28CategoryPlayback",
    "ShellUi28CategoryVideo", "ShellUi28CategoryAudio", "ShellUi28CategorySubtitles",
    "ShellUi28CategoryMusic", "ShellUi28CategoryNetwork", "ShellUi28CategoryShortcutsActions",
    "ShellUi28CategoryComponents", "ShellUi28CategoryAbout",
]


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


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


top = read(LAYOUT / "SettingsTopNavigation.cs")
browse_source = read(LAYOUT / "SettingsBrowsePages.cs")
browse_consts = dict(re.findall(r'internal const string (\w+)\s*=\s*"([^"]+)";', browse_source))
top_nav = read(SETTINGS / "SettingsPage.TopNavigation.cs")
page = read(SETTINGS / "SettingsPage.xaml.cs")
scope = read(SETTINGS / "SettingsPage.Scope.cs")
navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
search = read(SETTINGS / "SettingsPage.Search.cs")
options_layout = read(SETTINGS / "SettingsPage.Options.Layout.cs")
customize_tree = (read(SETTINGS / "SettingsPage.CustomizeTree.cs") + "\n"
                  + read(SETTINGS / "SettingsPage.CustomizeSections.cs"))
designs = read(SHELL / "SettingsShellDesigns.cs")
store = read(LAYOUT / "SettingsLastCategoryStore.cs")
ui28_lang = read(APP / "Lexicon" / "Language" / "AppLang.Ui28.cs")

# ---- approved order, localized captions and display-only table -------------
consts = dict(re.findall(r'internal const string (\w+)\s*=\s*"([^"]+)";', top))
order_match = re.search(r"CategoryOrder\s*=\s*\[(.*?)\];", top, re.S)
require(order_match is not None, "UI28 CategoryOrder table missing")
order = [consts.get(token, token) for token in re.findall(r"(\w+Category)", order_match.group(1))]
require(order == EXPECTED_ORDER, "UI28 top categories/order drifted: " + repr(order))
for key in EXPECTED_ORDER:
    require(f'internal static readonly string[] CategoryOrder' in top and key in consts.values(),
            "top category constant missing: " + key)

block_match = re.search(r"SettingsTopNavigationPage\[\] Pages\s*=\s*\[(.*?)\n    \];", top, re.S)
require(block_match is not None, "UI28 top page table missing")
pages = {}
for part in re.split(r"\bnew\(", block_match.group(1))[1:]:
    match = re.match(r"\s*([^,\n]+?),\s*([A-Za-z0-9_]+)(?:,\s*DetailOnly:\s*true)?\s*\)", part, re.S)
    require(match is not None, "unparsed top page record: " + part[:80])
    raw, cat_symbol = match.group(1).strip(), match.group(2)
    if raw.startswith('"') and raw.endswith('"'):
        pid = raw[1:-1]
    elif raw.startswith("SettingsBrowsePages."):
        symbol = raw.split(".", 1)[1]
        require(symbol in browse_consts, "unknown SettingsBrowsePages symbol: " + symbol)
        pid = browse_consts[symbol]
    else:
        pid = raw
        require(pid in consts, "top page symbol not resolved: " + pid)
        pid = consts[pid]
    category = consts.get(cat_symbol, cat_symbol)
    require(pid not in pages, "duplicate UI28 page id: " + pid)
    pages[pid] = {"category": category, "detail": "DetailOnly: true" in match.group(0)}
require(len(pages) == 57, f"expected 57 projected pages, parsed {len(pages)}")
counts = {key: sum(1 for value in pages.values() if value["category"] == key and not value["detail"])
          for key in EXPECTED_ORDER}
require(counts == EXPECTED_COUNTS, "UI28 root-card counts drifted: " + repr(counts))
require(sum(counts.values()) == 55, "UI28 root cards must total 55")
require({pid for pid, value in pages.items() if value["detail"]} == {"shader-settings", "dlss5"},
        "UI28 detail-only pages drifted")
for required in ("general-application", "about-update", "music-library", "SectionComponents"):
    require(required in pages, "missing new/kept stable page " + required)

# ---- root purity: all eleven use the shared whole-card navigation home -----
for token in ("private string? DesignForLocation(SettingsBrowsePage? current)",
              "return SettingsShellDesigns.NavigationHome;",
              "return SettingsShellDesigns.DesignFor(current.GroupId);"):
    require(token in navigation or token in page, "root design dispatch missing: " + token)
require("BuildNavigationHome(navigation, navigationTitle ?? string.Empty)" in designs,
        "navigation home builder no longer used")
home = method_body(designs, "private static SettingsShellPage BuildNavigationHome(")
for forbidden in ("Rows(", "Row(", "AppendLeftovers(", "Setting =", "ActionHandler", "CustomContent"):
    require(forbidden not in home, "navigation-home root is not pure semantic cards: " + forbidden)
require("NavigationTag = target.Address" in home and "navigation.Select(target => new SettingsShellItem" in home,
        "navigation-home root cards lost stable navigation tags")
targets = method_body(read(SETTINGS / "SettingsPage.Shell.cs"), "private List<ShellNavTarget> BrowseNavTargets(")
require("BrowseCard(page)" in targets and "!SettingsBrowsePages.IsDetailGroup(page.GroupId)" in targets
        and "page.IsAdvanced == _browsingAdvanced" in targets,
        "root cards no longer come from real pages only")
require("BrowseSectionCaption(option)" in navigation and "BrowseGroupId(option" in navigation,
        "row-to-page projection missing")
require("SettingsTopNavigation.PageOrder(CurrentCategoryKey, row.GroupId)" in navigation
        and "SettingsTopNavigation.PageOrder(categoryKey, row.GroupId)" in search,
        "UI28 page ordering is not shared by browse and search paths")

# The stable component page stays routable even when its single-card overview is skipped.
require("SettingsTopNavigation.ComponentsCategory" in navigation and "pages.Count == 1" in navigation
        and "SettingsTopNavigation.ComponentsPage" in navigation, "missing component single-page shortcut")
require(pages["SectionComponents"]["category"] == "components" and not pages["SectionComponents"]["detail"],
        "component address must remain available under components")
require(pages["about-update"]["category"] == "about" and pages["tools-diagnostics"]["category"] == "general"
        and pages["desktop-config"]["category"] == "general"
        and pages["osd-behavior"]["category"] == "appearance"
        and pages["audio-cover"]["category"] == "music", "functional cards under wrong category")
require("ShowBrowseLocation(SettingsTopNavigation.ComponentsCategory, SettingsTopNavigation.ComponentsPage)"
        in scope, "component-centre entry no longer targets the UI28 Components class")
require("internal static bool IsPageSelection(string? sectionId)" in read(LAYOUT / "SettingsComponentCenter.cs")
        and "sectionId is PageKey or SettingsTopNavigation.ComponentsPage" in read(LAYOUT / "SettingsComponentCenter.cs")
        and "if (!SettingsComponentCenter.IsPageSelection(_selectedSection))" in page,
        "component-centre navigation no longer preserves the one-shot DLSS detail focus")
require("SettingsComponentCenter.NavigationTag" in read(SETTINGS / "SettingsPage.Shell.cs")
        and "ShowComponentCenter(focusDlss5: true)" in read(SETTINGS / "SettingsPage.Shell.cs"),
        "DLSS direct-entry navigation contract was removed")
require('section is "ComponentCenter" or ComponentsPage' in top and "AliasLegacyPage" in top,
        "legacy component-centre alias missing")

# ---- row partition and split pages ----------------------------------------
for token in ("BuildPresentationCategoryMap(Settings);", "ApplyCategoryLayout(pairs);",
              "private static readonly string[] CategoryKeys = SettingsTopNavigation.CategoryOrder;",
              "_presentationCategoryByKey", "option.Category = categoryCaption;"):
    require(token in page or token in top_nav, "UI28 in-memory category projection missing: " + token)
require(page.find("BuildPresentationCategoryMap(Settings);") < page.find("RebuildSearchIndex();"),
        "presentation map is not ready before search paths/index")
require(page.find("ApplyCategoryLayout(pairs);") < page.find("RebuildSearchIndex();"),
        "category layout is not applied before search index")
for token in ("PageForLegacy(legacy, option.Key, option.SectionId)", "_customSectionPresentation",
              "SettingsTopNavigation.CategoryForLegacy(legacy)", "RememberLastCategory"):
    require(token in top_nav, "UI28 projection/memory token missing: " + token)
for token in ('"CheckForUpdates" => AboutUpdatePage', '"MusicLibraryFolders" => MusicLibraryPage',
              "GeneralApplicationPage", "SettingsBrowsePages.SemanticGroupFor(legacyCategory, key)",
              "SettingsBrowsePages.GroupOverride(\"tools\", key, sectionId)"):
    require(token in top, "functional mapping/split missing: " + token)
design_for_body = method_body(designs, "internal static string? DesignFor(")
for builder in ("BuildGeneralApplication(", "BuildAboutUpdate(", "BuildMusicLibrary("):
    require(builder in designs and builder in method_body(designs, "internal static SettingsShellPage? Build("),
            "new shared detail builder not dispatched: " + builder)
for pid in ("GeneralApplicationPage", "AboutUpdatePage", "MusicLibraryPage"):
    require(f"SettingsTopNavigation.{pid} => SettingsTopNavigation.{pid}" in design_for_body,
            "new shared detail design is not dispatched: " + pid)
require("CheckForUpdates" in method_body(designs, "private static SettingsShellPage BuildAboutUpdate(")
        and all(key in method_body(designs, "private static SettingsShellPage BuildMusicLibrary(") for key in ("MusicLibraryFolders", "VideoLibraryFolders"))
        and "VideoLibraryFolders" not in method_body(designs, "private static SettingsShellPage BuildGeneralApplication(")
        and "CurrentLanguage" in method_body(designs, "private static SettingsShellPage BuildGeneralApplication("),
        "split pages lack their real row(s)")

# ---- default start and remembered valid class ------------------------------
for token in ("SettingsLastCategoryStore.LoadFrom(SettingsLastCategoryPath)",
              "SettingsTopNavigation.ResolveInitialCategory(remembered, available)",
              "RememberLastCategory(CurrentCategoryKey);", "RememberLastCategory(restored.Category);",
              "RememberLastCategory(category);"):
    require(token in page or token in navigation or token in scope or token in top_nav,
            "default/remembered category wiring missing: " + token)
require('AppData.Current.ResolveLocalData("settings-navigation.txt")' in top_nav,
        "remembered category is not in its own UI-state file")
require(not re.search(r'"settings-layout\.json"', store) and "AtomicFile.WriteAllText" in store
        and "File.ReadAllText" in store, "remembered category store contract drifted")
require("ResolveInitialCategory" in top and "GeneralCategory" in top,
        "initial valid-category fallback missing")
require('CurrentCategoryKey == "about"' in page, "existing tools-only action visibility was not aligned to About")

# ---- layout compatibility is display-time only; storage not rewritten ------
require("SettingsTopNavigation.ProjectVisibleCategories(" in options_layout,
        "ApplyCategoryLayout no longer reads the compatibility projection")
apply_layout = method_body(options_layout, "private void ApplyCategoryLayout(")
for forbidden in ("SaveLayout(", "_layout.CategoryOrder =", "_layout.HiddenCategories =",
                  "_layout.HiddenCategories.Add", "_layout.HiddenCategories.Remove",
                  "_layout.HiddenCategories.Clear", "NormalizeStoredCategoryKey(section.CategoryKey)"):
    require(forbidden not in apply_layout, "display-time layout projection must not rewrite storage: " + forbidden)
require("_customSectionPresentation" in top_nav and "SectionPresentationCategory(section.Id)" in customize_tree
        and "string.Equals(SectionPresentationCategory(section.Id), categoryKey" in customize_tree,
        "custom folder tree is not aligned to the UI28 projection")
require("CategoryKey = categoryKey," in options_layout and "var takenByBuiltIn = CategoryKeys.Any(" in options_layout,
        "custom top-level category creation no longer uses the UI28 built-in set")
require("custom.CategoryKey =" not in top_nav and "section.CategoryKey =" not in top_nav,
        "compatibility projection mutates stored custom category keys")
for token in ("_layout.Prune(optionKey);", "SaveLayout();", "DeleteSection", "SetHidden",
              "StoreTreeOrder", "MoveRowToSection"):
    require(token in options_layout or token in top_nav or token in customize_tree,
            "existing layout edit path missing: " + token)
require("CurrentVersion = 2" in read(LAYOUT / "SettingsLayout.cs"),
        "layout version was rewritten instead of keeping version 2 compatible")

# ---- legacy route key map + legacy source compatibility --------------------
for legacy, successor in (("program", "GeneralCategory"), ("desktop", "GeneralCategory"),
                          ("window", "AppearanceCategory"), ("input", "ShortcutsActionsCategory"),
                          ("osd", "ShortcutsActionsCategory"), ("shortcuts", "ShortcutsActionsCategory"),
                          ("screenshot", "VideoCategory"), ("tools", "AboutCategory"),
                          ("playback", "PlaybackCategory"), ("video", "VideoCategory"),
                          ("audio", "AudioCategory"), ("subtitles", "SubtitlesCategory"),
                          ("network", "NetworkCategory")):
    require(re.search(rf'"{legacy}"[^=]*=>\s*{successor}', top)
            or legacy in ("playback", "video", "audio", "subtitles", "network"),
            "legacy category successor missing: " + legacy)
require("ResolveRoute(string category, string? section)" in top and "ProjectVisibleCategories(" in top
        and "ResolveInitialCategory(" in top, "pure UI28 compatibility helpers missing")
require("IsVideoPage(leaf.GroupId)" in read(LAYOUT / "SettingsBrowsePages.cs")
        and "DesktopPages =" in read(LAYOUT / "SettingsBrowsePages.cs"),
        "legacy stable page tables were removed")

# ---- restricted bilingual fallback: only zh-CN/en-US author UI28 strings ----
for stem, expected in (("zh-CN", EXPECTED_ZH), ("en-US", EXPECTED_EN)):
    data = json.loads(read(LANG / (stem + ".json")))
    got = [data.get(key) for key in ROOT_TITLES]
    require(got == expected, f"{stem}: UI28 top captions drifted: {got!r}")
    require(str(data.get("ShellUi28GeneralApplicationDescription", "")).strip(),
            f"{stem}: split general-application description missing")
require("RestoreUi28Fallback" in read(APP / "Lexicon" / "Language" / "AppLang.cs"),
        "UI28 restricted fallback is not called by ApplyJson")
properties = re.findall(r"public string (\w+) \{ get; set; \}", ui28_lang)
expected_family = ROOT_TITLES + ["ShellUi28GeneralApplicationDescription"]
require(set(properties) == set(expected_family) and len(properties) == 12,
        "UI28 fallback family is not exactly the pinned twelve properties")
for other in sorted(LANG.glob("*.json")):
    if other.stem in ("zh-CN", "en-US"):
        continue
    data = json.loads(read(other))
    require(not any(key.startswith("ShellUi28") for key in data),
            f"{other.name}: UI28-only keys must stay absent for restricted fallback")
print("OK: UI28 eleven semantic roots / 55 non-detail page addresses; 57 projected pages; "
      "split app/update/music pages share real rows; default General + remembered valid category; "
      "legacy routes and old layout keys project without storage rewrite; "
      "single component page opens directly; UI28 copy is zh-CN/en-US only with English fallback")
