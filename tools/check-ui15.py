#!/usr/bin/env python3
"""UI-15 settings overview contract: navigation-only roots and semantic details.

This checker deliberately combines the pure projection (parsed from the C#
tables) with the real inventory emitted by settings-inventory.py. It refuses
unknown/empty input instead of reporting success on a stale regex.
"""
from pathlib import Path
import json
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"


def read(path):
    return path.read_text(encoding="utf-8-sig")


def require(ok, message):
    if not ok:
        raise SystemExit("FAIL: " + message)


def method_body(source, marker):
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


browse = read(SETTINGS / "Layout" / "SettingsBrowsePages.cs")
designs = read(SETTINGS / "Shell" / "SettingsShellDesigns.cs")
navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
shell = read(SETTINGS / "SettingsPage.Shell.cs")
scope = read(SETTINGS / "SettingsPage.Scope.cs")
semantic_text = read(SETTINGS / "SettingsSemanticText.cs")
descriptor = read(SETTINGS / "Layout" / "SettingDescriptor.cs")
routing = read(SETTINGS / "Layout" / "SettingsRouting.cs")

# ---- the shared overview cannot render a setting or flatten a singleton ----
build_start = browse.index("internal static List<SettingsBrowsePage> Build(")
build_body = browse[build_start:browse.index("internal static string? GroupOverride", build_start)]
require("const bool direct = false;" in build_body and "keys.Count == 1" not in build_body,
        "SettingsBrowsePages.Build can still promote a one-row group to a direct setting")
require("internal const string NavigationHome = \"settings-navigation-home\";" in designs
        and "NavigationHome => BuildNavigationHome(navigation, navigationTitle ?? string.Empty)" in designs,
        "the shared navigation homepage design is missing")
home = method_body(designs, "private static SettingsShellPage BuildNavigationHome(")
require("navigation.Select(target => new SettingsShellItem" in home
        and "NavigationTag = target.Address" in home,
        "the shared overview no longer makes every entry a navigation row")
for forbidden in ("Setting =", "Rows(", "Row(", "AppendLeftovers("):
    require(forbidden not in home, "the shared overview can render settings directly: " + forbidden)
require("SettingsBrowsePages.IsSemanticPage(design)" in designs
        and "BuildSemanticDetail(design, tree, leafRows, canReset)" in designs,
        "semantic detail dispatch missing")
detail = method_body(designs, "private static SettingsShellPage BuildSemanticDetail(")
require("SettingsBrowsePages.SemanticPageFor(design)" in detail
        and "Rows(tree, canReset, page.Keys)" in detail
        and "AppendLeftovers(" in detail,
        "semantic details no longer render every table row with the leftovers guard")

design_for = method_body(navigation, "private string? DesignForLocation(")
require("if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))" in design_for
        and "return null;" in design_for,
        "search/customize bypass was removed from the browse-home selection")
require("return SettingsShellDesigns.NavigationHome;" in design_for,
        "a category root can still fall back to category-specific or classic walls")
require('category is not ("desktop" or "network" or "osd" or "shortcuts")' in navigation,
        "generated OSD/shortcut rows are pushed behind an Advanced Settings card again")
for old_home in ("DesktopHome", "VideoHome", "PlaybackHome", "AudioHome", "SubtitlesHome"):
    require(old_home not in designs and old_home not in navigation and old_home not in shell,
            "an old category-specific overview still exists: " + old_home)

update = method_body(navigation, "private void UpdateBrowseNavigation(")
require("cards.Add(BrowseCard(page));" in update,
        "overview card loop no longer adds whole navigation cards only")
require("CurrentCategoryRows().Single" not in update and "page.IsDirect ?" not in update,
        "overview still has a direct-setting branch")
require("ShowDesignedPage(design, current)" in update,
        "designed overview bypass was removed")
require("var rows = CurrentCategoryRows().Where(option => current.Keys.Contains(option.Key)).ToList();" in update
        and "ShowScopedOptions(rows);" in update,
        "classic detail fallback lost the exact current-page key scope")

require("SettingsShellDesigns.NavigationHome => CurrentCategoryRows()" in shell
        and "SettingsShellDesigns.NavigationHome => BrowseNavTargets()" in shell
        and "CurrentCategory ?? string.Empty" in shell,
        "overview reset scope, navigation targets or accessible category title is missing")
targets = method_body(shell, "private List<ShellNavTarget> BrowseNavTargets(")
require("BrowsePages()" in targets and "BrowseCard(page)" in targets
        and "!SettingsBrowsePages.IsDetailGroup(page.GroupId)" in targets,
        "navigation targets are not projected from every browse page/metadata")
require("CurrentCategoryKey" not in targets and '"desktop"' not in targets and '"video"' not in targets,
        "the shared overview still has a category allowlist")
require("AdvancedNavigationTag" in targets and "page.IsAdvanced == _browsingAdvanced" in targets,
        "the advanced branch is not navigation-only through the same target builder")

# ---- preserved functional paths + UI28 top-level presentation ----
require("[\"desktop\", \"playback\", \"video\", \"audio\", \"subtitles\", \"osd\", \"network\", \"shortcuts\", \"tools\"];"
        in descriptor, "legacy browse category order was lost instead of kept for compatibility")
page_code = read(SETTINGS / "SettingsPage.xaml.cs")
topnav = read(SETTINGS / "Layout" / "SettingsTopNavigation.cs")
top_order_match = re.search(r"CategoryOrder\s*=\s*\[(.*?)\];", topnav, re.S)
top_consts = dict(re.findall(r'internal const string (\w+Category)\s*=\s*"([^"]+)";', topnav))
top_tokens = re.findall(r"(\w+Category)", top_order_match.group(1)) if top_order_match else []
require(bool(top_tokens) and [top_consts.get(token) for token in top_tokens]
        == ["general", "appearance", "playback", "video", "audio", "subtitles", "music", "network", "shortcuts-actions", "components", "about"],
        "UI28 eleven-class sidebar order is missing or changed")
require("private static readonly string[] CategoryKeys = SettingsTopNavigation.CategoryOrder;" in page_code,
        "sidebar no longer consumes the UI28 presentation order")
require("SettingsTopNavigation.ProjectVisibleCategories(" in read(SETTINGS / "SettingsPage.Options.Layout.cs"),
        "sidebar no longer reads the display-time layout compatibility projection")
require("BrowseSectionCaption(option)" in navigation and "CurrentCategoryRows()" in navigation,
        "all-row category projection was removed")
require("QuickControlPanel" not in navigation and "MpvPlayerPage" not in designs,
        "settings root work reached into the main player")
for marker in ("ShowDlss5Detail", "ShowBrowseLocation(\"video\", SettingsBrowsePages.VideoDlss5Group)",
               "ShowComponentCenter(bool focusDlss5 = false)",
               "ShowBrowseLocation(SettingsTopNavigation.ComponentsCategory, SettingsTopNavigation.ComponentsPage)"):
    require(marker in scope, "DLSS 5 / component-centre deep link was removed: " + marker)
require('ShowBrowseLocation("tools", SettingsComponentCenter.PageKey)' not in scope
        and 'section is "ComponentCenter" or ComponentsPage' in topnav,
        "legacy component-centre address alias was dropped")
require("SettingsComponentCenter.NavigationTag" in shell and "ShowComponentCenter(focusDlss5: true)" in shell,
        "the DLSS 5 detail's gear/card route to the component centre was removed")
require("page.Keys.Contains(SettingsComponentCenter.PageKey" in shell
        and "ShowComponentCenter(focusDlss5: false)" in shell,
        "a normal component-centre card no longer uses the existing tool route without DLSS focus")
require("SettingsRouting.BreadcrumbTarget(current, _browsingAdvanced, args.Index)" in navigation
        and "SettingsRouting.ParentOf(pages, current)?.Address" in navigation
        and "_navigationHistory.Visit(" in navigation and "_navigationHistory.Back()" in navigation,
        "breadcrumb or back history routing was removed")
require("optionKey is null" in browse and "page.Address, optionKey, StringComparison.Ordinal" in browse
        and "page.Keys.Contains(optionKey, StringComparer.Ordinal)" in browse,
        "stable page-address/legacy-key lookup was removed")
require("options.AddRange(BuildShortcutOptions(shortcuts));" in read(SETTINGS / "SettingsPage.Options.cs")
        and 'Key = $"Shortcut:{index++}"' in read(SETTINGS / "SettingsPage.Actions.Shortcuts.cs"),
        "dynamic shortcut rows were removed")
require("_ when SettingsBrowsePages.IsDesignedSettingKey(Key) => SettingDestination.SettingsPage" in descriptor,
        "UI14 graphical-filter exception for designed keys was weakened")
designed_key = method_body(browse, "internal static bool IsDesignedSettingKey(")
require('key.StartsWith("Mpv_", StringComparison.Ordinal)' in designed_key,
        "UI15 generated mpv rows are filtered out at runtime instead of reaching their designed card")

# ---- no new copy: the text helper uses existing AppLang properties only ----
require("public string" not in semantic_text and "AppLang" not in semantic_text.replace("AppContext.AppLang", ""),
        "the new semantic text helper declares copy instead of reusing existing AppLang properties")
require(all(re.fullmatch(r"[A-Za-z0-9_]+", name) for name in
            re.findall(r"=> lang\.(\w+)", semantic_text)),
        "the semantic text helper has an invalid AppLang reference")
semantic_props = sorted(set(re.findall(r"=> lang\.(\w+)", semantic_text)))
for stem in ("en-US", "zh-CN"):
    translations = json.loads(read(APP / "Languages" / (stem + ".json")))
    require(all(str(translations.get(prop, "")).strip() for prop in semantic_props),
            f"{stem}: an existing semantic caption/description property is empty")

# ---- projection tables parsed from the real source ----
ids = dict(re.findall(r'internal const string (\w+Page)\s*=\s*"([^"]+)";', browse))


def parse_semantic_table(name):
    match = re.search(name + r"\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(match is not None, name + " table is missing")
    pages = []
    for symbol, body in re.findall(r"new\((\w+),\s*\[(.*?)\]\),", match.group(1), re.S):
        require(symbol in ids, name + " references unknown page constant " + symbol)
        keys = re.findall(r'"([A-Za-z0-9_]+)"', body)
        require(len(keys) >= 2 and len(keys) == len(set(keys)),
                f"{name}.{symbol} must own at least two unique rows")
        pages.append((ids[symbol], symbol, keys))
    require(bool(pages), name + " parsed to zero pages")
    require(len({p[0] for p in pages}) == len(pages), name + " has duplicate page ids")
    return pages


playback_pages = parse_semantic_table("PlaybackPages")
audio_pages = parse_semantic_table("AudioPages")
subtitle_pages = parse_semantic_table("SubtitlesPages")

# Desktop table (kept here as well as check-ui14 so this checker is self-contained).
desktop_match = re.search(r"DesktopPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
require(desktop_match is not None, "DesktopPages table is missing")
desktop_pages = []
for symbol, body in re.findall(
        r"new\((Desktop\w+Page),\s*\"[^\"]+\",\s*\[(.*?)\]\),", desktop_match.group(1), re.S):
    require(symbol in ids, "DesktopPages references unknown constant " + symbol)
    desktop_pages.append((ids[symbol], symbol, re.findall(r'"([A-Za-z0-9_]+)"', body)))

video_match = re.search(r"VideoPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
require(video_match is not None, "VideoPages table is missing")
video_roots = []
for entry in re.finditer(r"new\((Video\w+),\s*\"[^\"]+\",\s*\[(.*?)\]([^\n]*)\),", video_match.group(1), re.S):
    if "DetailOnly: true" not in entry.group(3):
        video_roots.append(ids.get(entry.group(1), entry.group(1)))
require(len(video_roots) == 10, f"video overview must own 10 cards, parsed {len(video_roots)}")
hdr = re.search(r"new\(VideoHdrPage,\s*\"[^\"]+\",\s*\[(.*?)\]\),", video_match.group(1), re.S)
require(hdr is not None
        and '"SectionColorManagement"' in hdr.group(1)
        and '"SectionGenColourManagement"' in hdr.group(1),
        "the colliding 色彩管理 section ids are not both collected by the HDR card")

with tempfile.TemporaryDirectory() as temp:
    inventory_path = Path(temp) / "inventory.json"
    subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                    "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
    inventory = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
rows = inventory["rows"]
require(len(rows) == 708, f"inventory rows changed: {len(rows)}")
settings_rows = [row for row in rows if row.get("browse_category")]
require(len(settings_rows) == 707, f"settings rows changed: {len(settings_rows)}")
by_category = {}
for row in settings_rows:
    by_category.setdefault(row["browse_category"], []).append(row)
expected_counts = {"desktop": 166, "playback": 31, "video": 214, "audio": 59,
                   "subtitles": 91, "osd": 62, "network": 73, "shortcuts": 4, "tools": 7}
require({k: len(v) for k, v in by_category.items()} == expected_counts,
        "inventory category counts changed")

expected_audio_actions = ["ActionMusicOnlineLastFmKey", "ActionMusicOnlineCache",
                          "ActionMusicRecognitionAppKey", "ActionMusicRecognitionUserKey"]


def check_table(pages, category, extras=()):
    defined = [key for _, _, keys in pages for key in keys]
    actual = [row["key"] for row in by_category[category]] + list(extras)
    require(len(defined) == len(set(defined)) and len(actual) == len(set(actual)),
            category + ": duplicate key in source or inventory")
    require(set(defined) == set(actual),
            category + ": detail tables differ from inventory"
            + (f" missing={sorted(set(actual)-set(defined))[:3]}" if set(actual) != set(defined) else ""))
    return defined


desktop_rendered = check_table(desktop_pages, "desktop")
require(len(desktop_rendered) == 166 and len(desktop_pages) == 11, "desktop coverage is not 166/11")
playback_rendered = check_table(playback_pages, "playback")
require(len(playback_rendered) == 31 and len(playback_pages) == 7, "playback coverage is not 31/7")
audio_rendered = check_table(audio_pages, "audio", expected_audio_actions)
require(len(audio_rendered) == 63 and len(audio_pages) == 6, "audio coverage is not 63/6")
subtitle_rendered = check_table(subtitle_pages, "subtitles")
require(len(subtitle_rendered) == 91 and len(subtitle_pages) == 6, "subtitles coverage is not 91/6")

# Network: the five semantic groups must include both explicit hand rows and
# the generated rows that share their section. A leftover "section:*" group is
# exactly the duplicate-card bug UI15 closes.
network_block = browse[browse.index('"network" => key switch'):]
network_block = network_block[:network_block.index("_ => null,")]
explicit_network = {}
for arm in re.finditer(r'((?:"[A-Za-z0-9_]+"\s*(?:or\s*)?)+)\s*=>\s*"([^"]+)"', network_block, re.S):
    for key in re.findall(r'"([A-Za-z0-9_]+)"', arm.group(1)):
        explicit_network[key] = arm.group(2)
require(bool(explicit_network), "network override table parsed to zero explicit keys")


def network_group(row):
    if row["key"] in explicit_network:
        return explicit_network[row["key"]]
    return {"SectionGenStreamCache": "cache", "SectionGenStreamNetwork": "stream",
            "SectionGenStreamDemuxer": "demuxer"}.get(row["section_id"], "section:" + str(row["section_id"]))


network_groups = {}
for row in by_category["network"]:
    network_groups.setdefault(network_group(row), []).append(row["key"])
require(set(network_groups) == {"cache", "http", "connection", "stream", "demuxer"},
        "network overview is not the five purpose groups: " + repr(sorted(network_groups)))
require(all(len(keys) >= 2 for keys in network_groups.values()),
        "a network group collapsed to one switch")
require(sum(len(keys) for keys in network_groups.values()) == 73, "network rows were dropped/duplicated")

# OSD: every production row remains in one of the six purpose sections and none
# of those groups is a single switch.
osd_groups = {}
for row in by_category["osd"]:
    osd_groups.setdefault(row["section_id"], []).append(row["key"])
require(len(osd_groups) == 6 and all(len(keys) >= 2 for keys in osd_groups.values()),
        "OSD sections no longer form six non-trivial cards: " + repr({k: len(v) for k, v in osd_groups.items()}))
require(sum(len(v) for v in osd_groups.values()) == 62, "OSD rows were dropped/duplicated")

# Tools: the special component-centre whole-page tool, configuration actions
# and diagnostics. The special tool is intentionally a one-row page, but it
# is still a navigation card and is opened through its real tool route.
tools = {row["key"]: row for row in by_category["tools"]}
require(set(tools) == {"InputIpcServer", "ComponentCenter", "TestMpvCommandLog", "EnableDebugLog",
                       "ActionExportConfig", "ActionImportConfig", "ActionOpenMpvConf"},
        "tools inventory changed")
require("option.Type == OptionType.Components) return lang.SettingsComponentCenterTitle" in scope
        and 'when option.Key is "EnableDebugLog" or "TestMpvCommandLog"' in scope,
        "tool purpose routing was removed")
require(tools["ComponentCenter"]["type"] == "Components", "component centre is no longer the special tool row")

# Report data is written next to the checker's stdout by the harness, not here.
summary = {
    "categories": [],
}
caption_names = {
    "desktop": [p[0] for p in desktop_pages],
    "video": video_roots,
    "playback": [p[0] for p in playback_pages],
    "audio": [p[0] for p in audio_pages],
    "subtitles": [p[0] for p in subtitle_pages],
    "network": sorted(network_groups),
    "osd": sorted(osd_groups),
    "tools": ["SectionComponents", "SettingsDiagnosticsSection", "SectionProgramConfig"],
    "shortcuts": ["SectionGenWindowInput (static) + up to 3 dynamic groups"],
}
for cat in ["desktop", "playback", "video", "audio", "subtitles", "osd", "network", "shortcuts", "tools"]:
    summary["categories"].append({"category": cat, "pages": caption_names[cat]})

print("OK: UI-15 roots navigation-only; "
      f"desktop {len(desktop_pages)}/{len(desktop_rendered)}, video {len(video_roots)}/214, "
      f"playback {len(playback_pages)}/{len(playback_rendered)}, audio {len(audio_pages)}/{len(audio_rendered)}, "
      f"subtitles {len(subtitle_pages)}/{len(subtitle_rendered)}, network {len(network_groups)}/73, "
      f"osd {len(osd_groups)}/62, tools 3/7, shortcuts static+dynamic; no singletons auto-flattened")
