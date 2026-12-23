#!/usr/bin/env python3
"""UI32 settings-reset contract.

Reads the real settings reset production files, localization and temporary
reset-policy tests. It pins the behavior that a reset:

  * only targets value settings (not Action rows, not hand-written mpv.conf
    owned rows) and still requires a reliable shortcut default;
  * is scoped by the current stable page/key set, includes folded rows, and
    never becomes a page/category/section reset while searching or customizing;
  * uses one guarded native confirmation with the exact scope label and a
    non-destructive default button; cancel returns before apply/persist;
  * routes failures to visible error feedback instead of silent success;
  * keeps the new confirmation string bilingual only (zh-CN/en-US) with the
    English default fallback in AppLang and the checker's pinned exemption.
"""

from pathlib import Path
import json
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"
SHELL = SETTINGS / "Shell"
LAYOUT = SETTINGS / "Layout"
LANG = APP / "Languages"
LEXICON = APP / "Lexicon" / "Language"


def read(path):
    return path.read_text(encoding="utf-8-sig")


def require(ok, message):
    if not ok:
        raise SystemExit("FAIL: " + message)


def method_body(source, signature):
    start = source.find(signature)
    require(start >= 0, f"missing method: {signature}")
    brace = source.find("{", start)
    require(brace >= 0, f"missing method body: {signature}")
    depth = 0
    for index in range(brace, len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[start:index + 1]
    raise SystemExit("FAIL: unbalanced method body: " + signature)


def main():
    scope = read(SETTINGS / "SettingsPage.Scope.cs")
    shell = read(SETTINGS / "SettingsPage.Shell.cs")
    page = read(SETTINGS / "SettingsPage.xaml.cs")
    reset = read(LAYOUT / "SettingsReset.cs")
    settings = read(SHELL / "SettingsShellRowControl.xaml.cs")
    applang = read(LEXICON / "AppLang.cs")
    ui32_lang = read(LEXICON / "AppLang.Ui32.cs")
    check_loc = read(ROOT / "tools" / "check-localization.py")
    test = read(ROOT / "tests" / "settings-layout" / "Ui32ResetTests.cs")
    layout_proj = read(ROOT / "tests" / "settings-layout" / "mpv-settings-layout-test.csproj")

    # ---- policy ---------------------------------------------------------
    program_options = read(SETTINGS / "SettingsPage.Options.Program.cs")
    recall_options = read(SETTINGS / "SettingsPage.Options.MusicRecognition.cs")
    app_setting = read(APP / "Domains" / "SettingsModel" / "AppSettings.cs")
    app_music = read(APP / "Domains" / "SettingsModel" / "AppSettings.Music.cs")
    require("public bool TestOsdMessage" in app_setting
            and "public string MusicFingerprintTool" in app_music,
            "the stored-property collision fixture for UI32 changed")
    require(re.search(
        r"Key = nameof\(AppContext\.AppSetting\.TestOsdMessage\).*?Type = OptionType\.Action",
        program_options, re.S) is not None,
            "TestOsdMessage is no longer an Action row in Program options")
    require(re.search(
        r"Key = nameof\(AppContext\.AppSetting\.MusicFingerprintTool\).*?Type = OptionType\.Action",
        recall_options, re.S) is not None,
            "MusicFingerprintTool is no longer an Action row in Music recognition options")
    require("!decision.IsAction" in reset
            and "decision.IsStoredProperty && !decision.IsOverriddenByConfigFile" in reset
            and "decision.IsKeyCaptureEditable && decision.HasKeyCaptureReset" in reset
            and "&& decision.HasKeyCaptureDefault" in reset,
            "SettingsResetPolicy widened eligibility beyond value settings / reliable defaults")
    require("SettingsResetPolicy.CanReset(ResetDecisionFor(option))" in scope
            and "option.Type == OptionType.Action" in scope
            and "option.KeyCaptureReset is not null" in scope
            and "!string.IsNullOrWhiteSpace(option.KeyCaptureDefault)" in scope,
            "CanResetOption no longer delegates to the Action/default-aware policy")
    require("ActionHandler" not in scope,
            "the reset path must never invoke an Option action handler")

    # ---- scope ----------------------------------------------------------
    require("SettingsResetScopes.Build(" in scope
            and "var blocked = _customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text);" in scope
            and "blocked,\n            lang.Reset," in scope,
            "AddResetItems no longer passes search/customize blocking and stable page scope to the planner")
    require("if (blockedBySearchOrCustomize)" in reset
            and "SettingsBrowsePages.Find(pages, selectedSection) is { } page" in reset
            and "page.Keys.Contains(keyOf(o), StringComparer.Ordinal)" in reset
            and "rows.Where(isAdvanced)" in reset
            and "rows.GroupBy(sectionCaptionOf)" in reset
            and "var targets = scope.Where(canReset).ToList();" in reset,
            "SettingsResetScopes no longer keeps page/category/section scopes narrow and key-stable")
    page_menu = method_body(shell, "private void PageMenu_Opening(")
    require("if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))" in page_menu
            and "menu.Items.Clear();" in page_menu,
            "PageMenu_Opening can still build a settings-reset menu in search/customize state")
    require("if (reset.Items.Count > 0)" in page_menu
            and "menu.Items.Add(reset);" in page_menu,
            "PageMenu_Opening still adds an empty Reset submenu when no reset scope is available")
    modal_open = method_body(scope, "private async System.Threading.Tasks.Task<ContentDialogResult> ShowResetDialogAsync(")
    require("_resetDialogOpen || _customizeDialogOpen || _shaderDialogOpen" in modal_open
            and "_resetDialogOpen = true;" in modal_open
            and "finally" in modal_open
            and "_resetDialogOpen = false;" in modal_open,
            "reset confirmation is not guarded against overlapping dialogs")

    # ---- confirmation / feedback ----------------------------------------
    reset_section = method_body(scope, "private async System.Threading.Tasks.Task ResetOptionsAsync(")
    reset_all = method_body(page, "private async void OnResetAllClick(")
    require("setting.Type == OptionType.Action" in settings,
            "the shared row no longer distinguishes Action rows before building an editor")
    require("SettingsResetScopeConfirm" in reset_section
            and "string.Format(lang.SettingsResetScopeConfirm, label)" in reset_section,
            "scoped reset confirmation no longer uses the scope-neutral formatted string")
    require("XamlRoot = XamlRoot" in reset_section
            and reset_section.index("XamlRoot = XamlRoot") < reset_section.index("SettingsResetScopeConfirm"),
            "reset confirmation no longer roots the ContentDialog before setting its content")
    require(reset_section.count("DefaultButton = ContentDialogButton.Close") == 1
            and reset_all.count("DefaultButton = ContentDialogButton.Close") == 1,
            "a reset confirmation lost its non-destructive default button")
    require("ShowResetDialogAsync(dialog)" in reset_section
            and "ShowResetDialogAsync(dialog)" in reset_all,
            "reset paths bypass the guarded confirmation helper")
    require("SettingsResetRunner.RunAsync(" in reset_section
            and "SettingsResetRunner.RunAsync(" in reset_all,
            "reset paths bypass the ordered cancel/apply/persist runner")
    require("ShowPageError(lang.SettingsResetFailed)" in reset_section
            and "ShowResetStatus(lang.SettingsResetFailed, isError: true)" in reset_all,
            "a failed reset no longer surfaces visible error feedback")
    require("SettingsResetConfirm" not in reset_section and "SettingsResetConfirm" not in reset_all,
            "scoped/category resets still use the page-only confirmation copy")
    require("SaveLayout" not in reset_section and "SaveLayout" not in reset_all
            and "_layout." not in reset_section and "_layout." not in reset_all,
            "settings reset touches the layout/visibility model instead of only stored values")
    require("SettingsResetConfirm" not in page,
            "OnResetAllClick still uses the page-only confirmation copy")

    # ---- bilingual copy and fallback ------------------------------------
    require('public string SettingsResetScopeConfirm { get; set; }' in ui32_lang
            and '"Reset the settings in {0} to their defaults?"' in ui32_lang
            and "RestoreUi32Fallback" in ui32_lang
            and "SettingsResetScopeConfirm = defaults.SettingsResetScopeConfirm;" in ui32_lang,
            "UI32 AppLang default/fallback property is missing or weakened")
    require("RestoreUi32Fallback();" in applang
            and applang.find("RestoreUi28Fallback();") < applang.find("RestoreUi32Fallback();")
            < applang.find("var map = WritablePropertyMap();"),
            "AppLang.ApplyJson no longer restores the UI32 English fallback before overlay")
    lang_data = {}
    for path in sorted(LANG.glob("*.json")):
        lang_data[path.stem] = json.loads(path.read_text(encoding="utf-8-sig"))
    require("SettingsResetScopeConfirm" in lang_data["en-US"]
            and lang_data["en-US"]["SettingsResetScopeConfirm"] == "Reset the settings in {0} to their defaults?",
            "en-US.json lacks the scope-neutral reset confirmation")
    require("SettingsResetScopeConfirm" in lang_data["zh-CN"]
            and "SettingsResetScopeConfirm" in lang_data["zh-CN"]
            and lang_data["zh-CN"]["SettingsResetScopeConfirm"] != lang_data["en-US"]["SettingsResetScopeConfirm"],
            "zh-CN.json lacks the authored UI32 confirmation")
    for name in ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW"):
        require("SettingsResetScopeConfirm" not in lang_data[name],
                f"{name}.json was changed; UI32 copy must fall back from its English default")
    require("UI32_BILINGUAL_KEYS" in check_loc
            and '"SettingsResetScopeConfirm"' in check_loc
            and "declared_ui32_contract" in check_loc,
            "check-localization no longer pins the exact UI32 bilingual exemption")

    # ---- real fixture test wiring ----------------------------------------
    require("SettingsReset.cs" in layout_proj
            and (ROOT / "tests" / "settings-layout" / "Ui32ResetTests.cs").exists(),
            "the UI32 reset tests are not part of the layout host project")
    for marker in (
        "SplitUi28PagesResetOnlyTheirOwnStableKeys",
        "FoldedPageRowsAreIncludedWhileNeighbourPagesAndActionsStayOut",
        "OverviewOffersCategoryAndEachSectionWithTheirOwnTargetsAndLabels",
        "SearchOrCustomizeStateNeverProducesAPageCategoryOrSectionReset",
        "ActionRowsOverriddenSettingsAndShortcutsWithoutAReliableDefaultAreNotResettable",
        "ResetKeySelectionTouchesOnlyTheChosenStoredKeysAndLeavesEverythingElse",
        "CancelledConfirmationNeverRunsTheResetOrPersistence",
        "AppliedResetRunsInOrderAndFailureIsReportedInsteadOfSuccess",
    ):
        require(marker in test, f"missing UI32 regression case: {marker}")

    print("UI32 OK: policy excludes Action/overridden/unreliable-shortcut rows; "
          "page/category/section scopes stay key-stable and block search/customize; "
          "scope-neutral guarded confirmation with close default, order-safe cancel/failure feedback; "
          "bilingual fallback only; 8 real reset-host cases wired")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
