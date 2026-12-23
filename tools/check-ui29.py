#!/usr/bin/env python3
"""UI29 legacy-layout compatibility and edit round-trip contracts.

Pins the three minimal production fixes against UI28's eleven-class projection
(and the test host that compiles the real projection code):

  D1  restoring one UI28 class clears every legacy hidden key projecting to it;
  D2  re-creating a projected old folder in its new class is the same folder;
  D3  an explicit sidebar reorder keeps hidden user-category ids in the order.

Also checks that the host compiles the real TopNavigation projection and that
the UI29 regression suites / old-format JSON fixture are present.
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SETTINGS = ROOT / "src" / "mpvw-app" / "Domains" / "Settings"
LAYOUT = SETTINGS / "Layout"
TESTS = ROOT / "tests"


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


options_layout = read(SETTINGS / "SettingsPage.Options.Layout.cs")

# ---- D1: restore clears every legacy key that projects to the same class ----
hidden = method_body(options_layout, "internal void SetCategoryHidden(")
for token in (
    "var normalized = SettingsTopNavigation.NormalizeStoredCategoryKey(key) ?? key;",
    "_layout.HiddenCategories.RemoveAll(existing =>",
    "SettingsTopNavigation.NormalizeStoredCategoryKey(existing) ?? existing",
    "normalized,",
    "_layout.HiddenCategories.Add(normalized);",
    "SaveLayout();",
):
    require(token in hidden, "D1 SetCategoryHidden restore contract missing: " + token)
require("_layout.HiddenCategories.Remove(key);" not in hidden,
        "D1 SetCategoryHidden still only removes the raw passed key")
require("_layout.HiddenCategories.Clear()" not in hidden,
        "D1 a single restore must not clear unrelated hidden classes")

# ---- D2: same-name check uses the folder's projected class -------------------
create = method_body(options_layout, "internal void CreateSection(")
for token in (
    "var targetCategory = SettingsTopNavigation.NormalizeStoredCategoryKey(categoryKey) ?? categoryKey;",
    "SectionPresentationCategory(existing.Id)",
    "SettingsTopNavigation.NormalizeStoredCategoryKey(existing.CategoryKey)",
    "targetCategory,",
    "_layout.CustomSections.FirstOrDefault(section =>",
    "string.Equals(section.Name, trimmed, StringComparison.Ordinal)",
    "SectionPresentationCategory(section.Id)",
    "id = baseId + \"#\" + suffix;",
    "while (_layout.FindSection(id) is not null);",
    "CategoryKey = categoryKey,",
    "PaneOnly = paneOnly,",
):
    require(token in create, "D2 CreateSection projected-class contract missing: " + token)
require("existing.CategoryKey, categoryKey" not in create,
        "D2 CreateSection still compares the raw legacy CategoryKey")
require("_layout.CustomSections.RemoveAll(" not in create,
        "D2 CreateSection must not replace a same-name folder")

# ---- D3: explicit full-order writes keep hidden custom category ids ---------
helper = method_body(options_layout, "private IEnumerable<string> AllCategoryKeys(")
require("CategoryKeys.Concat(_layout.CustomCategories.Select(category => category.Id))" in helper,
        "D3 AllCategoryKeys must include built-ins and user-created categories")
require(options_layout.count(".Concat(AllCategoryKeys().Where(") == 3,
        "D3 AllCategoryKeys must be used by MoveCategory, MoveCategoryTo and StoreTreeOrder")
for marker in ("internal void MoveCategory(int index, int delta)",
               "internal void MoveCategoryTo(int from, int to)",
               "internal void StoreTreeOrder("):
    body = method_body(options_layout, marker)
    require("AllCategoryKeys()" in body and ".Distinct(StringComparer.Ordinal)" in body,
            "D3 explicit order writer missing custom-category preservation: " + marker)
require(".Concat(CategoryKeys.Where(" not in options_layout,
        "D3 an explicit order writer still drops user-created category ids")

# ---- the host compiles the REAL UI28 projection code ------------------------
host_csproj = read(TESTS / "settings-layout" / "mpv-settings-layout-test.csproj")
for token in (
    "SettingsPage.TopNavigation.cs",
    "Layout\\SettingsLastCategoryStore.cs",
    "Layout\\SettingDescriptor.cs",
    "fixtures\\ui29-old-mixed-settings-layout.json",
):
    require(token in host_csproj, "layout host no longer compiles/carries: " + token)
test_host = read(TESTS / "settings-layout" / "TestHost.cs")
for token in (
    "internal List<Option> HostRebuildProjected(",
    "BuildPresentationCategoryMap(Settings);",
    "ApplyCategoryLayout(pairs);",
    "option.Category = categoryCaption;",
    "RememberLastCategory(",
):
    require(token in test_host, "layout host projection harness missing: " + token)

ui29_tests = read(TESTS / "settings-layout" / "Ui29LegacyLayoutTests.cs")
for name in (
    "OldWorldRowsLandInEveryUi28ClassThroughRealTopNavigationTables",
    "OldFoldersMoveAsOneUnitToTheirMajorityClassWithoutTouchingStorage",
    "RestoringOneLegacyHiddenClassThroughItsUi28KeyRemovesTheEffectiveHideOnly",
    "CreatingAProjectedOldFolderAgainInItsNewClassIsNotADuplicate",
    "ReEnteringSameNameInSuffixedClassDoesNotStackAnotherFolder",
    "SuffixedSameNameFolderSurvivesRecreationAfterBaseIdDeleted",
    "SameNamedNewFoldersInTwoNewClassesGetDistinctIdsAndAcceptOnlyTheirOwnRows",
    "OldFolderRowAndCategoryEditsRoundTripThroughTheRealJsonFile",
    "TreeReorderOfOldLayoutPersistsNewKeysAndReopensIdentically",
    "UndoRedoAndDiscardOnOldLayoutRestoreExactLegacyStorageAndProjection",
    "EmptyAndSingleRowFoldersNeverCreateAStandaloneTopLevelClassOrLoseKeys",
    "UserCategoryCreatedAroundAnEmptyFolderStaysOneNavigationEntry",
    "EmptyingSingleRowOldFolderKeepsItVisibleAndDeletingItRestoresTheRow",
    "ReorderingRootsKeepsAHiddenUserCategoryKeyForLaterRestore",
    "HidingAndRestoringOldProjectedFoldersAndRowsKeepsTheirClassAndMembers",
    "OldFormatJsonFixtureFromDiskProjectsExactlyLikeTheInMemoryOldWorld",
):
    require(f"public void {name}(" in ui29_tests, "UI29 layout regression missing: " + name)
require("class Ui29LegacyWorld" in read(TESTS / "settings-layout" / "Ui29LegacyWorld.cs"),
        "UI29 legacy option world fixture missing")

routing = read(TESTS / "conf" / "SettingsUi29RoutingTests.cs")
for name in (
    "MovedOldRowResolvesOnlyThroughItsProjectedCustomFolderAndReturnsThere",
    "CustomCategoryFolderAnchorIsKeptIntactForReturnNavigation",
    "OldDetailAddressesNormalizeToTheirUi28ClassAndStayStable",
):
    require(f"public void {name}(" in routing, "UI29 search-path/routing regression missing: " + name)

# ---- the old-format on-disk fixture -----------------------------------------
fixture_path = TESTS / "settings-layout" / "fixtures" / "ui29-old-mixed-settings-layout.json"
require(fixture_path.exists(), "UI29 old-format settings-layout.json fixture missing")
fixture = json.loads(fixture_path.read_text(encoding="utf-8-sig"))
require(fixture.get("version") == 2, "fixture must remain a version-2 old-format layout")
require({"osd", "video", "tools", "desktop", "cat:mine", "appearance"}
        .issubset(set(fixture.get("categoryOrder", []))),
        "fixture must mix legacy categories, new class and a custom category")
require({"desktop", "tools", "osd", "video", "cat:mine"}
        .issubset({s.get("CategoryKey") for s in fixture.get("customSections", [])}),
        "fixture must carry old-key custom folders across classes")
require(fixture.get("hiddenCategories") == ["audio"], "fixture legacy hidden class drifted")
require("category-label:desktop" in fixture.get("entries", {}), "fixture legacy rename missing")

# ---- checker continuity ------------------------------------------------------
check27 = read(ROOT / "tools" / "check-ui27.py")
require("SectionPresentationCategory(existing.Id)" in check27
        and "existing.CategoryKey, categoryKey" not in check27,
        "check-ui27.py still pins the raw pre-UI29 same-name comparison")

print("OK: UI29 legacy layout compatibility: D1 restore clears projected hidden aliases; "
      "D2 same-name old folder re-create follows projected class; D3 reorder keeps hidden custom "
      "category ids; real TopNavigation compile host + UI29 host/routing/fixture present")
