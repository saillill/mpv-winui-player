#!/usr/bin/env python3
"""UI-14 desktop/playback semantic grouping, routing and localization checks."""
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


def method_body(source, name):
    marker = "private static SettingsShellPage " + name + "("
    start = source.find(marker)
    require(start >= 0, name + " is missing")
    brace = source.find("{", start)
    require(brace >= 0, name + " has no body")
    depth = 0
    for index in range(brace, len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[brace:index + 1]
    raise SystemExit("FAIL: " + name + " body is not balanced")


designs = read(SETTINGS / "Shell" / "SettingsShellDesigns.cs")
browse = read(SETTINGS / "Layout" / "SettingsBrowsePages.cs")
navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
shell = read(SETTINGS / "SettingsPage.Shell.cs")
desktop_text = read(SETTINGS / "SettingsDesktopText.cs")
playback_options = read(SETTINGS / "SettingsPage.Options.Playback.cs")
setting_descriptor = read(SETTINGS / "Layout" / "SettingDescriptor.cs")
shell_row = read(SETTINGS / "Shell" / "SettingsShellRowControl.xaml.cs")

require("return SettingsShellDesigns.NavigationHome;" in navigation,
        "category roots are not routed to the shared navigation overview")
require("NavigationHome => BuildNavigationHome(" in designs,
        "shared navigation overview build case is missing")
require("_ when SettingsBrowsePages.IsSemanticPage(design) =>" in designs
        and "BuildSemanticDetail(design, tree, leafRows, canReset)" in designs,
        "playback semantic detail dispatch is missing")
require("SettingsShellDesigns.NavigationHome => CurrentCategoryRows()"
        in shell, "overview roots do not pass their scoped rows to reset state")
require("SettingsShellDesigns.NavigationHome => BrowseNavTargets()" in shell,
        "shared overview does not receive its navigation entries")
topnav = read(SETTINGS / "Layout" / "SettingsTopNavigation.cs")
require("SettingsBrowsePages.DesktopPageOrder(row.GroupId)" not in navigation
        and "SettingsTopNavigation.PageOrder(CurrentCategoryKey, row.GroupId)" in navigation
        and "internal static int PageOrder(" in topnav,
        "overview entries are not ordered by the UI28 page table (legacy tables stay for compatibility)")
require("IsDesktopPage(page.GroupId)" in navigation
        and "SettingsDesktopText.Glyph(page.GroupId)" in navigation
        and "SettingsDesktopText.Description(page.GroupId)" in navigation,
        "overview lost desktop table names or runtime fallback")
scope = read(SETTINGS / "SettingsPage.Scope.cs")
require("SettingsBrowsePages.SemanticGroupFor(legacy, option.Key)" in scope
        and "SettingsSemanticText.Caption(semantic)" in scope,
        "semantic pages no longer publish their breadcrumb caption")

home = method_body(designs, "BuildNavigationHome")
require("NavigationTag = target.Address" in home and "navigation.Select" in home,
        "shared overview stopped being whole-card navigation")
require("Rows(" not in home and "Row(" not in home and "AppendLeftovers(" not in home,
        "shared overview renders parameter rows directly instead of semantic entry cards")
require("Setting =" not in home, "shared overview constructs an inline setting editor")

ids = dict(re.findall(
    r'internal const string (Desktop\w+Page)\s*=\s*"([^"]+)";', browse))
expected_order = [
    "DesktopAppearancePage", "DesktopWindowPage", "DesktopPipPage", "DesktopInputPage",
    "DesktopSystemPage", "DesktopApplicationPage", "DesktopPlaybackPage",
    "DesktopMediaPage", "DesktopEncodingPage", "DesktopColourGpuPage", "DesktopConfigPage",
]
require(list(ids) == expected_order, "desktop page address table is not the expected 11-entry order")
table_match = re.search(r"DesktopPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
require(table_match is not None, "DesktopPages table is missing")
table = {}
for symbol, body in re.findall(
        r"new\((Desktop\w+Page),\s*\"[^\"]+\",\s*\[(.*?)\]\),", table_match.group(1), re.S):
    require(symbol not in table, "desktop page appears twice in DesktopPages: " + symbol)
    table[symbol] = re.findall(r'"([A-Za-z0-9_]+)"', body)
require(list(table) == expected_order, "DesktopPages entries do not follow the stable display order")
require(all(len(keys) == len(set(keys)) for keys in table.values()),
        "a desktop page table entry contains duplicate keys")

methods = {
    "DesktopAppearancePage": "BuildDesktopAppearance",
    "DesktopWindowPage": "BuildDesktopWindow",
    "DesktopPipPage": "BuildDesktopPip",
    "DesktopInputPage": "BuildDesktopInput",
    "DesktopSystemPage": "BuildDesktopSystem",
    "DesktopApplicationPage": "BuildDesktopApplication",
    "DesktopPlaybackPage": "BuildDesktopPlayback",
    "DesktopMediaPage": "BuildDesktopMedia",
    "DesktopEncodingPage": "BuildDesktopEncoding",
    "DesktopColourGpuPage": "BuildDesktopColourGpu",
    "DesktopConfigPage": "BuildDesktopConfig",
}
for symbol, method in methods.items():
    mapping = f"SettingsBrowsePages.{symbol} => SettingsBrowsePages.{symbol}"
    require(mapping in designs,
            f"DesignFor does not map the desktop page {symbol}")
    body = method_body(designs, method)
    rendered = re.findall(r'"([A-Za-z0-9_]+)"', body)
    require(len(rendered) == len(set(rendered)), method + " renders a key twice")
    require(set(rendered) == set(table[symbol]) and len(rendered) == len(table[symbol]),
            f"{method}: design keys differ from the DesktopPages table")
    require("AppendLeftovers(" in body or "DesktopPage(" in body,
            method + " does not preserve the append-leftovers guard")
    require(symbol in desktop_text,
            symbol + " has no label/description/glyph mapping")

with tempfile.TemporaryDirectory() as temp:
    inventory_path = Path(temp) / "inventory.json"
    subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                    "--json", str(inventory_path)],
                   check=True, stdout=subprocess.DEVNULL)
    inventory = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
rows = inventory["rows"]
desktop_rows = [row["key"] for row in rows if row["browse_category"] == "desktop"]
playback_rows = [row["key"] for row in rows if row["browse_category"] == "playback"]
require(len(desktop_rows) == 166 and len(set(desktop_rows)) == 166,
        f"inventory desktop rows changed: {len(desktop_rows)} rows, {len(set(desktop_rows))} unique")
require(len(playback_rows) == 31 and len(set(playback_rows)) == 31,
        f"inventory playback rows changed: {len(playback_rows)} rows, {len(set(playback_rows))} unique")
require("FileAssociationCheckListKey" not in desktop_rows and "FileAssociationCheckList" in desktop_rows,
        "inventory did not resolve FileAssociationCheckListKey to its actual option key")

# The inventory includes generated mpv-backed and compatibility rows. The page
# is only really reachable if those rows survive the graphical Settings filter;
# without this explicit exception the UI showed five desktop cards and lost the
# playback track group at runtime.
require('SettingsBrowsePages.IsDesignedSettingKey(Key) => SettingDestination.SettingsPage'
        in setting_descriptor,
        "designed desktop/playback rows are not exempted from the graphical-row filter")
descriptor_exception = setting_descriptor.find("IsDesignedSettingKey(Key)")
descriptor_compatibility = setting_descriptor.find('"TestSignal" => SettingDestination.Compatibility')
descriptor_mpv_filter = setting_descriptor.find('Key.StartsWith("Mpv_"')
require(0 <= descriptor_exception < descriptor_compatibility < descriptor_mpv_filter,
        "graphical-row exception must precede the legacy TestSignal/Mpv_ filters")
require("item.Setting?.IsVisible is false ? Visibility.Collapsed : Visibility.Visible" in shell_row
        and "e.PropertyName == nameof(Option.IsVisible)" in shell_row,
        "designed rows no longer honor Option.IsVisible or react to applicability changes")

desktop_rendered = [key for symbol in expected_order for key in table[symbol]]
require(len(desktop_rendered) == len(set(desktop_rendered)) == 166,
        "desktop page table does not cover 166 unique rows")
require(set(desktop_rendered) == set(desktop_rows),
        "desktop page table differs from the live inventory key set")

playback_ids = dict(re.findall(
    r'internal const string (Playback\w+Page)\s*=\s*"([^"]+)";', browse))
playback_table_match = re.search(r"PlaybackPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
require(playback_table_match is not None, "PlaybackPages table is missing")
playback_pages = []
for symbol, body in re.findall(
        r"new\((\w+),\s*\[(.*?)\]\),", playback_table_match.group(1), re.S):
    require(symbol in playback_ids, "PlaybackPages references unknown constant " + symbol)
    keys = re.findall(r'"([A-Za-z0-9_]+)"', body)
    require(len(keys) >= 2 and len(keys) == len(set(keys)),
            f"PlaybackPages.{symbol} must be a non-trivial page without duplicate keys")
    playback_pages.append((symbol, keys))
expected_playback_order = [
    "PlaybackControlsPage", "PlaybackSeekingPage", "PlaybackPreviewPage",
    "PlaybackPlaylistPage", "PlaybackStoragePage", "PlaybackReversePage", "PlaybackTracksPage",
]
require([symbol for symbol, _ in playback_pages] == expected_playback_order,
        "playback semantic pages/order changed")
playback_rendered = [key for _, keys in playback_pages for key in keys]
require(len(playback_rendered) == len(set(playback_rendered)) == 31,
        f"PlaybackPages owns {len(playback_rendered)} rows / {len(set(playback_rendered))} unique, expected 31")
require(set(playback_rendered) == set(playback_rows),
        "PlaybackPages differs from the inventory playback key set")
semantic_text = read(SETTINGS / "SettingsSemanticText.cs")
semantic_captions = re.findall(
    r"SettingsBrowsePages\.(\w+Page) => lang\.(\w+)", semantic_text)
playback_captions = [caption for symbol, caption in semantic_captions if symbol in playback_ids]
require(playback_captions == [
    "SettingsPlaybackControlsSection", "SectionPlaybackSeeking", "SectionPlaybackSeekPreview",
    "SectionDemuxerPlaylist", "SectionWatchLaterStorage", "SectionReversePlayback", "SectionGenTracks",
], "playback semantic groups/order changed")
playback_detail = method_body(designs, "BuildSemanticDetail")
require("SettingsBrowsePages.SemanticPageFor(design)" in playback_detail
        and "Rows(tree, canReset, page.Keys)" in playback_detail,
        "playback detail is no longer built from its semantic table")
require("AppendLeftovers(" in playback_detail, "semantic detail lost its append-leftovers guard")
require(re.search(r"PlaybackKeys\s*=\s*PlaybackPages\.SelectMany\(page => page\.Keys\)\.ToArray\(\);", browse),
        "PlaybackKeys is no longer derived from PlaybackPages")

for dynamic in ("FileAssociationCheckList", "ActionUnassociateFiles"):
    require(dynamic in desktop_rendered, "desktop lost the real row/action " + dynamic)
require("LoopPlaylist" in playback_options and "RangeSlider = true" in playback_options,
        "playback source was not readable")
slider_blocks = [match.group(0) for match in re.finditer(
    r"new Option\s*\{(.*?)\n            \}", playback_options, re.S)
    if "RangeSlider = true" in match.group(1)]
require(len(slider_blocks) == 2, "expected the two reviewed continuous sliders only")
for block in slider_blocks:
    require("Type = OptionType.Double" in block,
            "an integer or non-continuous playback option was forced onto a slider")
for key in ("WindowPiPOpacity", "Speed"):
    require(any(key in block for block in slider_blocks), key + " lost its shared slider")

applang = read(APP / "Lexicon" / "Language" / "AppLang.Shell.cs")
new_props = sorted(set(re.findall(r"public string (ShellDesktop\w+) \{ get; set; \}", applang)))
require(len(new_props) == 14, f"expected 14 new desktop strings, found {len(new_props)}")
language_files = sorted((APP / "Languages").glob("*.json"))
require(len(language_files) == 9, f"expected 9 language files, found {len(language_files)}")
for language_file in language_files:
    language = json.loads(read(language_file))
    missing = [name for name in new_props if not language.get(name)]
    require(not missing, f"{language_file.name}: missing desktop strings {', '.join(missing)}")
for name in new_props:
    require(name in desktop_text, "a new desktop label is not mapped in SettingsDesktopText: " + name)

print("OK: UI-14/15 desktop 166 keys on 11 cards; playback 31 keys on 7 detail pages; 9 languages")
