#!/usr/bin/env python3
"""UI25 customize-exit contract: one guarded flow, persistence failures retryable.

The semantic state machine, draft snapshot and store round-trip are exercised by
tests/conf/SettingsUi25Tests.cs. This checker pins the WinUI wiring around them:
every real exit gesture reaches the same prompt/save/discard path, cancel keeps
the draft, write failures keep the session alive, concurrent dialogs and closes
are serialized, and the existing browsing/search contracts remain untouched.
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
LAYOUT = SETTINGS / "Layout"
LANG = APP / "Lexicon" / "Language"
LANGUAGES = APP / "Languages"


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


def before(body: str, first: str, second: str, label: str) -> None:
    a = body.find(first)
    b = body.find(second)
    require(a >= 0, label + " missing: " + first)
    require(b >= 0, label + " missing: " + second)
    require(a < b, label + " order must be: " + first + " before " + second)


shell = read(SETTINGS / "SettingsPage.CustomizeShell.cs")
customize = read(SETTINGS / "SettingsPage.Customize.cs")
options_layout = read(SETTINGS / "SettingsPage.Options.Layout.cs")
page_code = read(SETTINGS / "SettingsPage.xaml.cs")
page_xaml = read(SETTINGS / "SettingsPage.xaml")
navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
customize_tree = read(SETTINGS / "SettingsPage.CustomizeTree.cs")
settings_window = read(SETTINGS / "SettingsWindow.xaml.cs")
main_window = read(APP / "Shell" / "MainWindow.xaml.cs")
main_aspect = read(APP / "Shell" / "MainWindow_Aspect.cs")
applang = read(LANG / "AppLang.cs")
ui25_lang = read(LANG / "AppLang.Ui25.cs")
flow = read(LAYOUT / "CustomizeExitFlow.cs")
draft = read(LAYOUT / "LayoutDraft.cs")
store = read(LAYOUT / "SettingsLayout.cs")
localization = read(ROOT / "tools" / "check-localization.py")

# ---- pure exit state machine -------------------------------------------------
for token in (
    "internal enum CustomizeExitTrigger", "Toggle,", "ExitButton,", "Escape,",
    "WindowClose,", "internal sealed class CustomizeExitFlow",
    "internal CustomizeExitDecision Request(",
    "internal bool BeginDirectApply(", "internal CustomizeExitCommit CompletePrompt(",
    "internal void NoteCloseRequest(", "internal bool CommitSucceeded(",
    "internal void CommitFailed(", "internal void Reset()",
):
    require(token in flow, "exit state machine contract missing: " + token)
for forbidden in ("Microsoft.UI.Xaml", "ContentDialog", "System.IO"):
    require(forbidden not in flow, "exit state machine must stay UI/IO free: " + forbidden)
require("if (_exiting || _promptOpen)" in flow, "re-entry guard missing")
require("if (!active || _exiting || _promptOpen)" in flow, "direct-apply re-entry guard missing")

# ---- snapshots and the real store -------------------------------------------
for token in (
    "internal SettingsLayout? CreateBaselineCopy()",
    "internal static void CopyInto(SettingsLayout target, SettingsLayout source)",
    "internal void Reset()", "_baseline = Empty;", "_current = Empty;",
    "_undo.Clear();", "_redo.Clear();",
):
    require(token in draft, "draft lifecycle missing: " + token)
for token in (
    "internal static SettingsLayout LoadFrom(string path)",
    "internal static bool TrySave(SettingsLayout layout, string path, out string? error)",
    "AtomicFile.WriteAllText(", "error = ex.Message;", "return false;",
    "File.Delete(path);",
):
    require(token in store, "layout store failure contract missing: " + token)
save_layout = method_body(options_layout, "internal bool SaveLayout()")
for token in (
    "SettingsLayoutStore.TrySave(_layout, out var error)",
    "_customizeSaveFailed = true;", "_customizeSaveFailed = false;",
    "ShowCustomizeSaveFailed();", "RefreshCustomizeStatus();", "return false;",
):
    require(token in save_layout, "page SaveLayout failure handling missing: " + token)
require("SettingsLayoutStore.Save(_layout)" not in save_layout,
        "page still calls the swallowing Save entry point")

# ---- one exit path from toggle / footer / Esc / window close ----------------
begin = method_body(shell, "private void BeginCustomizeSession()")
for token in ("_exitFlow.Reset();", "_draft.Begin(_layout);",
              "CustomizeActions.Visibility = Visibility.Visible;"):
    require(token in begin, "session begin missing: " + token)
end = method_body(shell, "private void EndCustomizeSession()")
for token in ("_draft.Reset();", "_exitFlow.Reset();", "_customizeSaveFailed = false;",
              "FolderTree.SelectedNode = null;", "_treeSelectedKey = null;",
              "_treeSelectedIsSection = false;",
              "BrowseActions.Visibility = Visibility.Visible;",
              "CustomizeActions.Visibility = Visibility.Collapsed;"):
    require(token in end, "session end missing: " + token)
for token in ("FolderTree.SelectedNode = null;", "_treeSelectedKey = null;",
              "_treeSelectedIsSection = false;"):
    before(end, token, "BrowseActions.Visibility = Visibility.Visible;",
           "session-local tree selection must be cleared before the browse footer returns")

require("private void CustomizeExit_Click" not in shell
        or "private async void CustomizeExit_Click" in shell,
        "exit click handler signature changed")
exit_click = method_body(shell, "private async void CustomizeExit_Click(")
require("await RequestCustomizeExitAsync(CustomizeExitTrigger.ExitButton);" in exit_click,
        "exit button bypasses unified request")
require("new ContentDialog" not in exit_click, "exit button builds its own dialog")

request = method_body(shell, "private async Task RequestCustomizeExitAsync(")
for token in (
    "if (!_customizeMode || _customizeDialogOpen)",
    "_exitFlow.Request(trigger, active: true, dirty: HasPendingCustomizeState)",
    "if (decision == CustomizeExitDecision.ExitImmediately)",
    "CompleteCustomizeExit();",
    "if (decision == CustomizeExitDecision.Prompt)",
    "await ShowExitPromptAsync();",
):
    require(token in request, "unified exit request missing: " + token)

prompt = method_body(shell, "private async Task ShowExitPromptAsync()")
for token in (
    "new ContentDialog", "Title = lang.CustomizeExitTitle",
    "PrimaryButtonText = lang.CustomizeExitApply",
    "SecondaryButtonText = lang.CustomizeExitDiscard",
    "CloseButtonText = lang.Cancel", "DefaultButton = ContentDialogButton.Primary",
    "await dialog.ShowAsync()", "_exitFlow.CompletePrompt(result)",
):
    require(token in prompt, "native exit prompt contract missing: " + token)
require(shell.count(".ShowAsync(") == 2,
        "only the guarded edit helper and exit prompt may call ShowAsync in the shell")

apply_click = method_body(shell, "private void CustomizeApply_Click(")
require("_exitFlow.BeginDirectApply(_customizeMode)" in apply_click
        and "ApplyCustomizeExit();" in apply_click,
        "Apply & exit must use the shared direct-apply path")
apply_exit = method_body(shell, "private void ApplyCustomizeExit()")
before(apply_exit, "if (!SaveLayout())", "_draft.AcceptBaseline();",
       "apply must persist before accepting baseline")
require("_exitFlow.CommitFailed();" in apply_exit,
        "failed apply must release the exit gate")
before(apply_exit, "_exitFlow.CommitFailed();", "_draft.AcceptBaseline();",
       "failed apply must not accept baseline")

discard = method_body(shell, "private void DiscardCustomizeExit()")
before(discard, "var baseline = _draft.CreateBaselineCopy();",
       "SettingsLayoutStore.TrySave(baseline, out error)", "discard baseline")
before(discard, "SettingsLayoutStore.TrySave(baseline, out error)",
       "_exitFlow.CommitFailed();", "discard failure gate")
before(discard, "_exitFlow.CommitFailed();", "LayoutDraft.CopyInto(_layout, baseline);",
       "discard must not mutate live layout before persistence succeeds")
before(discard, "LayoutDraft.CopyInto(_layout, baseline);", "CompleteCustomizeExit();",
       "discard must copy baseline before leaving")
require("ShowCustomizeSaveFailed();" in discard, "discard failure must be visible")

complete = method_body(shell, "private void CompleteCustomizeExit()")
require("_exitFlow.CommitSucceeded()" in complete
        and "ExitCustomizeMode();" in complete
        and "CloseAfterCustomizeExit();" in complete,
        "complete exit must honor deferred window close")

escape = method_body(shell, "internal bool TryHandleEscape()")
for token in (
    "if (!_customizeMode || _customizeDialogOpen || _customizeAddMenuOpen)",
    "if (_exitFlow.IsBusy)", "RequestCustomizeExitAsync(CustomizeExitTrigger.Escape)",
    "return true;",
):
    require(token in escape, "Esc routing missing: " + token)

closing = method_body(shell, "internal bool HandleWindowClosing()")
for token in (
    "if (!_customizeMode)", "if (_customizeDialogOpen)", "if (_exitFlow.IsBusy)",
    "_exitFlow.NoteCloseRequest();",
    "_exitFlow.Request(\n            CustomizeExitTrigger.WindowClose, active: true, dirty: HasPendingCustomizeState)",
    "DispatcherQueue.TryEnqueue(() => _ = ShowExitPromptAsync())",
    "CompletePrompt(CustomizePromptResult.Cancel)", "return false;",
):
    require(token in closing, "window-close guard missing: " + token)

dialog_helper = method_body(shell, "private async Task<ContentDialogResult> ShowCustomizeDialogAsync(")
require("if (_customizeDialogOpen || _exitFlow.IsBusy)" in dialog_helper
        and "await dialog.ShowAsync();" in dialog_helper
        and "_customizeDialogOpen = false;" in dialog_helper,
        "customize edit dialogs are not serialized")
require(customize.count("ShowAsync(") == 0,
        "Customize.cs still calls ContentDialog.ShowAsync outside the guard")
require(customize.count("ShowCustomizeDialogAsync(dialog)") == 5
        and shell.count("ShowCustomizeDialogAsync(dialog)") == 1,
        "expected six customize edit dialogs to use the single-dialog guard")

status = method_body(shell, "private void ShowCustomizeSaveFailed()")
require("CustomizeSaveFailedNotice" in status
        and "SystemFillColorCriticalBrush" in status,
        "save failure must be a visible critical footer message")
refresh_status = method_body(shell, "private void RefreshCustomizeStatus()")
before(refresh_status, "if (_customizeSaveFailed)", "ShowCustomizeStatus(",
       "save failure must not be overwritten by dirty/none status")
require("RefreshCustomizeStatus();" in method_body(page_code, "private void RebuildLocalizedContent()"),
        "language/rebuild pass would overwrite save failure")

# ---- toggle is a real exit, enter keeps its navigation context --------------
toggle = method_body(customize, "private async void OnCustomizeToggleClick(")
for token in (
    "if (CustomizeToggle.IsChecked == true)",
    "if (_exitFlow.IsBusy)", "EnterCustomizeMode();",
    "await RequestCustomizeExitAsync(CustomizeExitTrigger.Toggle);",
    "if (_customizeMode)", "CustomizeToggle.IsChecked = true;",
):
    require(token in toggle, "customize toggle exit path missing: " + token)
require("EndCustomizeSession()" not in toggle,
        "toggle still bypasses the dirty confirmation")
enter = method_body(customize, "private void EnterCustomizeMode()")
for token in (
    "_customizeMode = true;", "BeginCustomizeSession();", "ApplyCustomizeChrome();",
    "SettingsWindow.Instance?.UpdateNavigationState(CanGoBack);",
    "SetSidebarCollapsed(false);", "RebuildLocalizedContent();",
):
    require(token in enter, "customize enter missing: " + token)
require("_draft.Reset" not in enter, "entering a session must not clear its baseline")

# ---- Back / category switch / language rebuild must not drop the draft -------
require("internal bool CanGoBack => !_customizeMode && (_componentDetail is not null || _navigationHistory.CanGoBack);" in navigation,
        "Back must not navigate away while customizing")
go_back = method_body(navigation, "internal void GoBack()")
require("if (!CanGoBack || _navigationHistory.Back() is not { } previous) return;" in go_back,
        "GoBack guard missing")
for name, source in (
    ("GoBack", go_back),
    ("OnLanguageChanged", method_body(page_code, "public void OnLanguageChanged()")),
    ("CategoryNav_SelectionChanged", method_body(page_code, "private void CategoryNav_SelectionChanged(")),
    ("FolderTree_SelectionChanged", method_body(customize_tree, "private void FolderTree_SelectionChanged(")),
):
    require("ExitCustomizeMode" not in source and "RequestCustomizeExit" not in source
            and "_draft.Reset" not in source,
            name + " must not end editing or discard the draft")
require("RebuildLocalizedContent();" in method_body(page_code, "public void OnLanguageChanged()"),
        "language rebuild must stay in place")
on_lang = method_body(page_code, "public void OnLanguageChanged()")
require("RebuildLocalizedContent();" in on_lang and len(on_lang) < 180,
        "language handler must only rebuild localized content")

# ---- window close and window-scoped Esc -------------------------------------
require("AppWindow.Closing += SettingsWindow_Closing;" in settings_window
        and "AppWindow.Closing -= SettingsWindow_Closing;" in settings_window,
        "SettingsWindow must hook/unhook AppWindow.Closing")
window_close = method_body(settings_window, "private void SettingsWindow_Closing(")
for token in (
    "if (_allowCloseFromCustomize)", "page.HandleWindowClosing()", "args.Cancel = true;",
):
    require(token in window_close, "window close guard missing: " + token)
close_after_exit = method_body(settings_window, "internal void CloseAfterCustomizeExit()")
require("_allowCloseFromCustomize = true;" in close_after_exit and "Close();" in close_after_exit,
        "explicit post-exit close helper missing")
shutdown = method_body(settings_window, "internal void CloseForShutdown(bool systemShutdown)")
for token in (
    "if (!systemShutdown",
    "PageFrame.Content is SettingsPage page",
    "!page.PrepareForOwnerClose()",
    "return;",
    "_allowCloseFromCustomize = true;",
    "Close();",
):
    require(token in shutdown, "owner-close handoff missing: " + token)
before(shutdown, "!page.PrepareForOwnerClose()", "_allowCloseFromCustomize = true;",
       "normal owner close must resolve customize work before bypassing Closing")
require("_settingsWindow?.CloseForShutdown(_systemShutdownRequested);" in main_window
        and "_settingsWindow?.Close();" not in main_window,
        "owner close must pass the real system-shutdown flag")
for token in (
    "private bool _systemShutdownRequested;",
    "const uint WM_QUERYENDSESSION = 0x0011;",
    "const uint WM_ENDSESSION = 0x0016;",
    "owner._systemShutdownRequested = uMsg == WM_QUERYENDSESSION || wParam.Value != 0;",
):
    require(token in read(APP / "Shell" / "MainWindow_Aspect.cs"),
            "system-shutdown detection contract missing: " + token)
shutdown_observe = main_aspect.split("if (uMsg == WM_QUERYENDSESSION", 1)[1].split(
    "// The frame WinUI 3 exposes", 1)[0]
require("return" not in shutdown_observe and "args.Cancel" not in shutdown_observe
        and main_aspect.count("return PInvoke.DefSubclassProc(hWnd, uMsg, wParam, lParam);") == 1,
        "session-end observation must not cancel or block system shutdown")

owner_close = method_body(shell, "internal bool PrepareForOwnerClose()")
for token in (
    "if (!_customizeMode)", "if (_customizeDialogOpen)", "if (_exitFlow.IsBusy)",
    "_exitFlow.NoteCloseRequest();", "if (!HasPendingCustomizeState)",
    "_ = RequestCustomizeExitAsync(CustomizeExitTrigger.WindowClose);",
):
    require(token in owner_close, "owner-close customize handoff missing: " + token)
for forbidden in ("SaveLayout(", "_draft.Reset", "_draft.CopyInto", "EndCustomizeSession",
                  "LayoutDraft.CopyInto", "ExitCustomizeMode"):
    require(forbidden not in owner_close,
            "owner-close handoff must keep the draft and reuse the exit flow: " + forbidden)

keydown = method_body(settings_window, "private void SearchFlyout_KeyDown(")
before(keydown, "_searchFlyout?.IsOpen == true", "page.TryHandleEscape()",
       "search flyout Esc must consume before customize exit")

# ---- toolbar visibility, narrow layout, browse footer stays hidden -----------
update_options = method_body(page_code, "private void UpdateOptions()")
require("var showTools = !_customizeMode && CurrentCategoryKey == \"about\";" in update_options,
        "customize toggle visibility rule changed")
require("FooterBorder.Visibility = _customizeMode ? Visibility.Visible : Visibility.Collapsed;"
        in update_options,
        "ordinary browsing must not keep a footer toolbar")
width = method_body(page_code, "private void UpdateFooterStatusWidth()")
require("Math.Max(BrowseActions.ActualWidth, CustomizeActions.ActualWidth)" in width
        and "SaveStatusText.MaxWidth" in width,
        "narrow footer status width contract changed")
for token in (
    'x:Name="CustomizeActions"', 'x:Name="CustomizeUndoButton"',
    'x:Name="CustomizeRedoButton"', 'x:Name="CustomizeApplyButton"',
    'x:Name="CustomizeExitButton"', 'x:Name="SaveStatusText"', 'TextWrapping="Wrap"',
):
    require(token in page_xaml, "customize toolbar/narrow wrap contract missing: " + token)
require("Click=\"CustomizeUndo_Click\"" in page_xaml
        and "Click=\"CustomizeRedo_Click\"" in page_xaml
        and "Click=\"CustomizeApply_Click\"" in page_xaml
        and "Click=\"CustomizeExit_Click\"" in page_xaml,
        "a customize toolbar action lost its click handler")

# ---- UI25 localized fallback, only en-US / zh-CN author it -------------------
for token in (
    "public string CustomizeSaveFailedNotice { get; set; } =",
    "internal void RestoreUi25Fallback()",
    "CustomizeSaveFailedNotice = defaults.CustomizeSaveFailedNotice;",
):
    require(token in ui25_lang, "UI25 bilingual partial missing: " + token)
apply_json = method_body(applang, "internal void ApplyJson(JsonElement root)")
before(apply_json, "RestoreUi25Fallback();", "var map = WritablePropertyMap();",
       "UI25 English fallback must restore before overlay")
for token in (
    "UI25_BILINGUAL_KEYS = frozenset({",
    '"CustomizeSaveFailedNotice",',
    "AppLang.Ui25.cs differs from the pinned UI25 bilingual fallback contract",
    "allowed_fallback_keys |= declared_ui25_contract & UI25_BILINGUAL_KEYS",
):
    require(token in localization, "pinned UI25 localization check missing: " + token)

for code in ("en-US", "zh-CN"):
    data = json.loads((LANGUAGES / (code + ".json")).read_text(encoding="utf-8-sig"))
    require(data.get("CustomizeSaveFailedNotice", "").strip() != "",
            code + " must author the UI25 message")
for code in ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW"):
    data = json.loads((LANGUAGES / (code + ".json")).read_text(encoding="utf-8-sig"))
    require("CustomizeSaveFailedNotice" not in data,
            code + " must remain byte-for-byte out of the UI25 bilingual key")

print("OK: UI25 customize-exit flow, persistent retry, window close and limited fallback contracts hold")
