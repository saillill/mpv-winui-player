#!/usr/bin/env python3
"""UI-19b component-centre search contract.

The component centre remains one real option and one search hit. Its search
text is extended only with the page's existing zh-CN/en-US labels, and its
search row is a pure navigation card: selecting it opens the ordinary page and
never invokes re-check, catalog refresh, download, install or DLSS direct-entry
focus. This checker reads the real source, the real AppLang partials, all nine
language files and the live settings inventory; parsing zero items is a fail.
"""
from __future__ import annotations

import json
import re
import subprocess
import sys
import tempfile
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
LEXICON = APP / "Lexicon" / "Language"
LANGUAGES = APP / "Languages"
NON_TARGET = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")
TOOLS_KEYS = {
    "ComponentCenter", "EnableDebugLog", "TestMpvCommandLog",
    "ActionExportConfig", "ActionImportConfig", "ActionOpenMpvConf", "InputIpcServer",
}
ALLOWED_RESOURCES = {
    "SettingsComponentCenterTitle", "SectionComponents", "SectionDescComponents",
    "FiltersOpenComponentCenter", "ShellUi19CatalogTitle", "ComponentsRefreshCatalog",
    "ComponentsCheck", "ComponentsDlss5LocalGroup", "ComponentsDlss5Manage",
    "ComponentsDlss5Reprobe", "ShellUi19GroupComponents", "ShellUi19Notes",
}
FORBIDDEN_ACTION_TOKENS = (
    "ApplySavedAsync", "RefreshCatalogAsync", "RefreshAsync", "InstallAsync",
    "UninstallAsync", "Cancel(", "SaveSourceAsync", "ChangePreferenceAsync",
    "MoveAsync", "ReprobeAsync", "PickFolderAsync", "UseDefaultFolderAsync",
    "ComponentRuntime", "SettingsDlss5Actions",
)


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def normalized(path: Path) -> str:
    return read(path).replace("\r\n", "\n")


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


search = normalized(SETTINGS / "Layout" / "ComponentCenterSearch.cs")
page = normalized(SETTINGS / "SettingsPage.xaml.cs")
scope = normalized(SETTINGS / "SettingsPage.Scope.cs")
navigation = normalized(SETTINGS / "SettingsPage.Navigation.cs")
shell = normalized(SETTINGS / "SettingsPage.Shell.cs")
option_list = normalized(CONTROLS / "OptionListControl.xaml.cs")

# ---- one stable ordinary destination; no DLSS direct tag ----
require('internal static class ComponentCenterSearch' in search,
        "ComponentCenterSearch helper is missing")
require('internal const string ResultAddress = "search:component-center";' in search,
        "component search result address drifted")
require('ResultTitle(AppLang lang) => lang.SettingsComponentCenterTitle' in search,
        "search result title no longer reuses the existing component-centre title")
require('ResultDescription(AppLang lang) => lang.SectionDescComponents' in search,
        "search result description no longer reuses the existing component description")
require('internal const string ResultGlyph =' in search, "search result glyph is missing")
require("centre" in search and "center" in search and "SpellingVariant" in search,
        "English centre/center spelling normalization was removed")

# ---- only real page labels from existing resources; no new AppLang key ----
used_resources = set(re.findall(r"\bsource\.([A-Za-z_][A-Za-z0-9_]*)", search))
require(used_resources == ALLOWED_RESOURCES,
        "component-centre search resource set drifted: " + str(sorted(used_resources ^ ALLOWED_RESOURCES)))
applang_sources = "\n".join(read(p) for p in sorted(LEXICON.glob("AppLang*.cs")))
declared = set(re.findall(r"public string ([A-Za-z_][A-Za-z0-9_]*) \{ get; set; \}", applang_sources))
require(ALLOWED_RESOURCES <= declared,
        "search resource properties missing from AppLang: " + str(sorted(ALLOWED_RESOURCES - declared)))
en = json.loads(read(LANGUAGES / "en-US.json"))
zh = json.loads(read(LANGUAGES / "zh-CN.json"))
for key in sorted(ALLOWED_RESOURCES):
    require(isinstance(en.get(key), str) and en[key].strip(), f"en-US missing search resource {key}")
    require(isinstance(zh.get(key), str) and zh[key].strip(), f"zh-CN missing search resource {key}")
require(en["ComponentsCheck"] == "Check again", "en-US ComponentsCheck must remain Check again")
require("Component centre" in en["SettingsComponentCenterTitle"],
        "en-US component-centre title no longer carries the real Component centre name")
require(zh["ComponentsCheck"] == "重新检查" and zh["SettingsComponentCenterTitle"] == "组件中心",
        "zh-CN real component-centre names drifted")
require("ShellUi19b" not in read(LANGUAGES / "en-US.json") and "ShellUi19b" not in read(LANGUAGES / "zh-CN.json"),
        "UI19b must not add a new localized copy key for search aliases")
for code in NON_TARGET:
    data = json.loads(read(LANGUAGES / (code + ".json")))
    require(not any(k.startswith("ShellUi19b") for k in data),
            f"{code}: unexpected UI19b localized key")
    require(data.get("ComponentsCheck") == en["ComponentsCheck"] or data.get("ComponentsCheck") is not None,
            f"{code}: existing component resource vanished")

# ---- BuildSearchEntry extends only ComponentCenter, keeping one option/hit ----
build = method_body(page, "private OptionSearchEntry BuildSearchEntry(Option option)")
require(build.count("ComponentCenterSearch.SearchText(") == 1,
        "component-centre aliases must be added in exactly one place in BuildSearchEntry")
require('if (option.Key == SettingsComponentCenter.PageKey)' in build,
        "the extended search text is not restricted to the component-centre option")
require("ChineseSearchVocabulary.Value" in build and 'ResolveFilePath("zh-CN")' in page,
        "the authored zh-CN names are not loaded for bilingual component search")
for token in ("option.Label", "option.Description", "option.Descriptor?.MpvName",
              "option.Section", "option.Choices", "CheckItems"):
    require(token in build, "existing option search field was removed: " + token)
require("ShowScopedOptions(RankedSearchMatches(query), searchResults: true);" in page,
        "the search branch does not mark its list as search results")
require("ShowScopedOptions(RankedSearchMatches(query), searchResults: true);" not in method_body(page, "private void UpdateOptions()").replace(
    "ShowScopedOptions(RankedSearchMatches(query), searchResults: true);", "", 1),
        "search result mode must be set in one query branch only")

# ---- result list: one navigation card replaces the live component control ----
show = method_body(scope, "private void ShowScopedOptions(")
require("bool searchResults = false" in show and "OptionsControl.IsSearchResultList = searchResults;" in show,
        "ShowScopedOptions does not apply the search-result mode flag")
require(show.find("OptionsControl.IsSearchResultList = searchResults;") < show.find("OptionsControl.OptionList = options;"),
        "search-result mode must be set before replacing OptionList")
browse = method_body(navigation, "private void UpdateBrowseNavigation()")
require("OptionsControl.IsSearchResultList = false;" in browse,
        "leaving search does not restore ordinary list rendering")
require("public bool IsSearchResultList { get; set; }" in option_list,
        "OptionListControl lost its explicit search-result mode flag")
require("var componentSearchResults = IsSearchResultList && !CustomizeMode;" in option_list,
        "search-result mode is not restricted to the non-customize flat list")
require("var componentNavigation = componentSearchResults\n                && string.Equals(option.Key, SettingsComponentCenter.PageKey, StringComparison.Ordinal);" in option_list,
        "only the component-centre option may become a navigation search result")
require("if (!componentNavigation && !string.IsNullOrEmpty(section) && introduced.Add(section))" in option_list,
        "the redundant component section heading is back above the navigation result")
branch_match = re.search(r"if \(componentNavigation\)\s*\{(?P<body>.*?)\n\s*continue;\s*\n\s*\}", option_list, re.S)
require(branch_match is not None, "component search result navigation branch is missing")
branch = branch_match.group("body")
for token in ("new SectionCardItem", "SectionId = ComponentCenterSearch.ResultAddress",
              "Caption = ComponentCenterSearch.ResultTitle(lang)",
              "Description = ComponentCenterSearch.ResultDescription(lang)",
              "Icon = ComponentCenterSearch.ResultGlyph"):
    require(token in branch, "component navigation result lost: " + token)
require("continue;" in branch_match.group(0), "component navigation result does not stop before the live option row")
for token in FORBIDDEN_ACTION_TOKENS:
    require(token not in branch, "search result rendering must not run component action: " + token)
require(option_list.count("new SectionCardItem") == 1,
        "expected exactly one SectionCardItem construction for the search navigation card")
require("OptionListView.Items.Any(item => ReferenceEquals(item, row))" in option_list,
        "Enter-to-scroll no longer skips the navigation card that is not an Option row")

# ---- click router: normal open only; DLSS direct tag unchanged ----
click = method_body(page, "private void OnSectionCardClicked(string sectionId)")
result_match = re.search(r"if \(sectionId == ComponentCenterSearch\.ResultAddress\)\s*\{(?P<body>.*?)\n\s*\}", click, re.S)
require(result_match is not None, "component search result click route is missing")
result_branch = result_match.group("body")
require("ShowComponentCenter(focusDlss5: false);" in result_branch and "return;" in result_branch,
        "search result selection must open the ordinary component centre and return")
require("focusDlss5: true" not in result_branch, "search result selection must not request DLSS 5 direct-entry focus")
for token in FORBIDDEN_ACTION_TOKENS:
    require(token not in result_branch, "search result click must not trigger a component action: " + token)
require("case string tag when tag == SettingsComponentCenter.NavigationTag:\n                ShowComponentCenter(focusDlss5: true);" in shell,
        "the DLSS 5 detail's direct-entry special behavior changed")
require("PendingComponentCenterFocus = SettingsComponentCenter.FocusId(focusDlss5)" in method_body(scope, "internal void ShowComponentCenter("),
        "ordinary/DLSS one-shot focus plumbing changed")
require("if (_pendingDlss5Focus)" in normalized(CONTROLS / "ComponentCenterControl.xaml.cs"),
        "DLSS one-shot focus consumption changed")

# ---- no fake settings: live inventory still exactly the UI19 tools rows ----
with tempfile.TemporaryDirectory() as temp:
    inventory_path = Path(temp) / "inventory.json"
    subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                    "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
    inventory = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
tools = [row for row in inventory["rows"] if row.get("browse_category") == "tools"]
require(len(inventory["rows"]) == 708, f"inventory rows changed: {len(inventory['rows'])}")
require({row["key"] for row in tools} == TOOLS_KEYS and len(tools) == 7,
        "tools inventory gained/lost a fake or real option: " + str(sorted(row["key"] for row in tools)))
require(sum(1 for row in tools if row["type"] == "Components") == 1,
        "component centre is no longer exactly one Components row")

print("UI19b OK: component-centre search reuses existing zh/en labels "
      "(Component Center / Component centre / Check again / 组件中心 / 重新检查), "
      "keeps one option/hit rendered as one navigation card, opens ordinary page without actions, "
      "and leaves tools inventory at 7 rows with DLSS direct-entry untouched")
