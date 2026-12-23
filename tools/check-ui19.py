#!/usr/bin/env python3
"""UI-19 configuration & tools secondary pages contract.

Pins the three secondary pages of the 配置与工具 category without changing the
shared navigation-only overview:

  * 配置 keeps all four original rows (export, import, mpv.conf edit + reveal,
    mpv IPC server) on one shared Shell page, one uncaptioned group, no
    artificial split;
  * 诊断 keeps both original switches on one shared Shell page, one uncaptioned
    group, no artificial split;
  * both use stable non-localized browse ids, while the component centre keeps
    its existing key route and classic ComponentCenterControl path;
  * the component centre is a single-layer Windows-Settings card layout: no
    nested SettingsCard/SettingsExpander, wrapping action rows, live progress,
    visible errors, no persistent Installed/Uninstalled success sentence, no
    green success button, folded technical details, and the DLSS 5 one-shot
    expand/reveal/focus + Back path preserved.

The checker reads the real C# builders, the component controls, the real AppLang
partial, all nine language files and the live inventory. Parsing zero items in
any section is a failure, never a pass.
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
SHELL = SETTINGS / "Shell"
CONTROLS = SETTINGS / "Controls"
LEXICON = APP / "Lexicon" / "Language"
LANGUAGES = APP / "Languages"
NON_TARGET_LANGUAGES = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")

UI19_CAPTIONS = {
    "ShellUi19ConfigImportHelp": (
        "Restore settings from a file; matching saved values are replaced.",
        "从设置文件恢复设置；导入会覆盖对应的已保存值。",
    ),
    "ShellUi19ConfigMpvConfHelp": (
        "Lines written here take precedence over the settings window.",
        "手写的配置行优先于设置界面。",
    ),
    "ShellUi19CatalogTitle": ("Component catalog", "组件目录"),
    "ShellUi19GroupComponents": ("Components & models", "组件与模型"),
    "ShellUi19Details": ("Details", "详细信息"),
    "ShellUi19Notes": ("Notes", "说明"),
}

TOOLS_KEYS = {
    "ComponentCenter", "EnableDebugLog", "TestMpvCommandLog",
    "ActionExportConfig", "ActionImportConfig", "ActionOpenMpvConf", "InputIpcServer",
}
CONFIG_KEYS = ["ActionExportConfig", "ActionImportConfig", "ActionOpenMpvConf", "InputIpcServer"]
DIAGNOSTIC_KEYS = ["EnableDebugLog", "TestMpvCommandLog"]


def read(path):
    return path.read_text(encoding="utf-8-sig")


def require(ok, message):
    if not ok:
        raise SystemExit("FAIL: " + message)


def strip_comments(text):
    out = []
    i = 0
    n = len(text)
    while i < n:
        ch = text[i]
        if ch == '"':
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == '"':
                    j += 1
                    break
                j += 1
            out.append(text[i:j])
            i = j
        elif ch == "/" and i + 1 < n and text[i + 1] == "/":
            j = text.find("\n", i)
            i = n if j < 0 else j
        elif ch == "/" and i + 1 < n and text[i + 1] == "*":
            j = text.find("*/", i + 2)
            i = n if j < 0 else j + 2
        else:
            out.append(ch)
            i += 1
    return "".join(out)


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


browse = strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
designs = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
row_control = strip_comments(read(SHELL / "SettingsShellRowControl.xaml.cs"))
component_card = strip_comments(read(CONTROLS / "ComponentCard.cs"))
centre = strip_comments(read(CONTROLS / "ComponentCenterControl.xaml.cs"))
centre_xaml = read(CONTROLS / "ComponentCenterControl.xaml")
dlss_panel = strip_comments(read(CONTROLS / "Dlss5ComponentPanel.xaml.cs"))
dlss_xaml = read(CONTROLS / "Dlss5ComponentPanel.xaml")
ui_model = strip_comments(read(SETTINGS / "ComponentCenterUiModel.cs"))
flow_panel = strip_comments(read(SHELL / "SettingsFlowPanel.cs"))
flow_layout = strip_comments(read(SHELL / "FlowLayout.cs"))
scope = strip_comments(read(SETTINGS / "SettingsPage.Scope.cs"))

# ---- stable ids and routing ----
require('internal const string ToolsConfigPage = "tools-config";' in browse,
        "stable UI19 configuration page id is missing or changed")
require('internal const string ToolsDiagnosticsPage = "tools-diagnostics";' in browse,
        "stable UI19 diagnostics page id is missing or changed")
require('"tools" when key == SettingsComponentCenter.PageKey => "SectionComponents"' in browse,
        "component centre lost its stable non-config GroupOverride address")
require('"tools" when key is "EnableDebugLog" or "TestMpvCommandLog" => ToolsDiagnosticsPage' in browse,
        "diagnostics rows are no longer routed to the stable diagnostics page")
require('"tools" => ToolsConfigPage' in browse,
        "remaining tools rows are no longer routed to the stable configuration page")
require('SettingsBrowsePages.ToolsConfigPage => SettingsBrowsePages.ToolsConfigPage' in designs
        and 'SettingsBrowsePages.ToolsDiagnosticsPage => SettingsBrowsePages.ToolsDiagnosticsPage' in designs,
        "DesignFor no longer maps both UI19 pages to designed shell builders")
require('SettingsBrowsePages.ToolsConfigPage => BuildToolsConfig(lang, tree, leafRows, canReset)' in designs
        and 'SettingsBrowsePages.ToolsDiagnosticsPage => BuildToolsDiagnostics(lang, tree, leafRows, canReset)' in designs,
        "Build dispatch for UI19 pages is missing")

# ---- short pages keep all original rows, one group, no forced split ----
config_body = method_body(designs, "private static SettingsShellPage BuildToolsConfig(")
diag_body = method_body(designs, "private static SettingsShellPage BuildToolsDiagnostics(")
for key in CONFIG_KEYS:
    require(f'"{key}"' in config_body, f"configuration builder lost row {key}")
require(len(re.findall(r"\bGroup\(", config_body)) == 1
        and "expander: true" not in config_body and "IsExpander = true" not in config_body,
        "the four-row configuration page was artificially split into multiple/folded groups")
require(config_body.count('Title = lang.SectionProgramConfig') == 1
        and "AppendLeftovers(groups, leafRows, canReset)" in config_body,
        "configuration builder lost its title or leftovers guard")
require("description: lang.ShellUi19ConfigImportHelp" in config_body
        and "description: lang.ShellUi19ConfigMpvConfHelp" in config_body,
        "configuration page no longer uses the shortened UI19 descriptions")
for key in DIAGNOSTIC_KEYS:
    require(f'"{key}"' in diag_body, f"diagnostics builder lost row {key}")
require(len(re.findall(r"\bGroup\(", diag_body)) == 1
        and "expander: true" not in diag_body and "IsExpander = true" not in diag_body,
        "the two-row diagnostics page was artificially split into multiple/folded groups")
require("Rows(tree, canReset, \"EnableDebugLog\", \"TestMpvCommandLog\")" in diag_body,
        "diagnostics page lost its original order (EnableDebugLog then TestMpvCommandLog)")
require("Title = lang.SettingsDiagnosticsSection" in diag_body
        and "AppendLeftovers(groups, leafRows, canReset)" in diag_body,
        "diagnostics builder lost its title or leftovers guard")

# ---- shared shell action rows: both mpv.conf buttons, disabled state, wrapping ----
for token in ("setting.SecondaryActionLabel", "setting.SecondaryActionHandler",
              "_secondaryActionButton", "ApplyActionEnabled(setting)",
              "nameof(Option.IsEnabled)", "_actionButtonsPanel"):
    require(token in row_control, "shared shell action row lost: " + token)
require(row_control.count("CreateActionButton(") >= 3,
        "mpv.conf's secondary action is not built as a second real button")
require("SystemFillColorSuccessBrush" not in row_control,
        "shared shell rows reintroduced a green action status")
require("_adaptiveInline = true;" in method_body(row_control, "private void AddActionEditor(")
        and "_actionButtonsPanel?.DesiredSize.Width" in row_control,
        "action rows do not participate in the narrow-width stack rule")
require("HorizontalAlignment.Left" in row_control and "_actionStatusText.HorizontalAlignment" in row_control,
        "action rows do not re-align when stacked")
require(scope.count("ShowComponentCenter") >= 1
        and "SettingsComponentCenter.FocusId(focusDlss5)" in scope
        and "WithRowControl<ComponentCenterControl>" in scope
        and "control.ApplyPendingFocus()" in scope,
        "DLSS 5 one-shot focus plumbing through the classic component control was removed")
for token in ('option.Type == OptionType.Components) return lang.SettingsComponentCenterTitle',
              'when option.Key is "EnableDebugLog" or "TestMpvCommandLog"'):
    require(token in read(SETTINGS / "SettingsPage.Scope.cs"),
            "existing tools caption routing was removed: " + token)

# ---- component centre single-layer layout ----
for name, text in (("ComponentCenterControl", centre), ("ComponentCard", component_card),
                   ("Dlss5ComponentPanel", dlss_panel)):
    require("new SettingsExpander" not in text and "new SettingsCard" not in text
            and "new SettingsExpander" not in text,
            f"{name}: nested SettingsExpander/SettingsCard returned")
    require("new SettingsExpander" not in text, f"{name}: SettingsExpander is back")
card_style = read(APP / "Styles" / "SettingsShell.xaml").split('x:Key="MpvShellCardStyle"', 1)[-1].split("</Style>", 1)[0]
for token in ("{ThemeResource CardBackgroundFillColorDefaultBrush}", "{ThemeResource CardStrokeColorDefaultBrush}",
              "{StaticResource MpvShellCardCornerRadius}"):
    require(token in card_style, "shared component surface lost its theme binding: " + token)
require("CardBackgroundFillColorDefaultBrush" not in component_card
        and "TextFillColorSecondaryBrush" not in component_card,
        "component card resolved a theme brush at app scope instead of following the settings window")
for token in ("MpvShellCardStyle", "MpvShellRowPadding", "SettingsFlowPanel",
              "NarrowHeaderWidth", "SetProgress"):
    require(token in component_card, "ComponentCard lost the shared single-layer token: " + token)
require("_actionsPanel.Children.Count > 0" in component_card
        and "Grid.SetRow(_actionsPanel, 1)" in component_card,
        "component card actions do not move under the text at narrow widths")
require('Style = (Style)resources["BodyStrongTextBlockStyle"]' in component_card
        and 'Style = (Style)resources["MpvShellRowDescriptionStyle"]' in component_card
        and '"MpvShellGroupCaptionStyle"' in centre,
        "component-centre title hierarchy no longer matches the shell styles")
require("private const double NarrowHeaderWidth" in component_card,
        "component card narrow threshold is not declared")

# ---- component centre operations all still wired to the same runtime ----
for token in ("_runtime.GetRowsAsync()", "_runtime.RefreshCatalogAsync()", "_runtime.ApplySavedAsync()",
              "_runtime.InstallAsync(definition.Id)", "_runtime.UninstallAsync(definition.Id)",
              "_runtime.Cancel(definition.Id)", "_runtime.SaveSourceAsync(definition.Id, mirror.Text)",
              "_runtime.ChangePreferenceAsync(definition.Id", "_runtime.MoveAsync(definition.Id, -1)",
              "_runtime.MoveAsync(definition.Id, 1)", "ComponentAdapters.GetPresets",
              "ComponentsUninstall", "ComponentsInstall", "ComponentsUpdate", "ComponentsRepair",
              "ComponentsRetry", "ComponentEnable_", "ComponentPreset_", "ComponentsMirror",
              "ComponentsSaveSource", "ComponentsOfficial"):
    require(token in centre, "component centre lost operation/token: " + token)
for token in ("ChoiceFolder" if False else "Dlss5ChooseFolder", "Dlss5UseDefault", "Dlss5Reprobe",
              "PickFolderAsync", "UseDefaultFolderAsync", "ReprobeAsync", "Dlss5ComponentText.Status",
              "Dlss5ComponentText.Location", "Dlss5ComponentText.Diagnostics"):
    require(token in dlss_panel, "DLSS 5 local component panel lost token: " + token)
require("IsCustomFolder ? Visibility.Visible : Visibility.Collapsed" in dlss_panel
        and "UseDefaultHelp" in dlss_panel,
        "the custom-folder-only restore default button/help was removed")
require("RefreshCatalog_Click" in centre and "Check_Click" in centre,
        "catalog refresh / re-check handlers were removed")

# ---- live progress, errors, no persistent success / green / nested ----
for token in ("_runtime.ProgressChanged += OnProgress", "ComponentCenterUiModel.ProgressStatus(",
              "ComponentCenterUiModel.ProgressPercent(", "card.SetProgress("):
    require(token in centre, "component centre lost live progress: " + token)
require("ComponentCenterUiModel.VisibleJobMessage(job.Message, job.NeedsRetry)" in centre,
        "job success messages are not filtered by needsRetry")
require("VisibleJobMessage" in ui_model and "needsRetry ? message : null" in ui_model,
        "the pure success-message filter was removed")
require("_feedback.Message = ex.Message" in centre and "InfoBarSeverity.Error" in centre
        and "_feedback.IsOpen = true" in centre,
        "component operation errors are no longer kept in the error InfoBar")
require("StatusChanged" in dlss_panel and "_dlss5Panel.StatusChanged" in centre,
        "DLSS 5 panel status is no longer surfaced in the card header")
for name, text in (("ComponentCenterControl", centre), ("ComponentCard", component_card),
                   ("Dlss5ComponentPanel", dlss_panel)):
    require("SystemFillColorSuccessBrush" not in text,
            f"{name}: a green success brush was reintroduced")
require("_notesExpander" not in centre and "ComponentsChainHelp" in centre
        and "ComponentCenterUiModel.ActionsFor(" in centre and "ComponentMore_" in centre
        and "new MenuFlyout" in centre and "OpenFolder" in centre
        and "ContentDialogButton.Close" in centre and "ComponentInstallStatus.Installed" in centre,
        "component list must expose capability-based actions, verified paths and safe uninstall")
require("_diagnosticsToggle" in dlss_panel and "Visibility.Collapsed" in dlss_panel,
        "DLSS 5 technical diagnostics are no longer folded by default")
require("new InfoBar" in centre and "IsClosable = true" in centre,
        "the component-centre error InfoBar was dropped")
require('_statusText.Style = (Style)Application.Current.Resources[' in component_card
        and 'critical ? "MpvShellCriticalDescriptionStyle" : "MpvShellRowDescriptionStyle"' in component_card
        and 'x:Key="MpvShellRowDescriptionStyle" BasedOn="{StaticResource CaptionTextBlockStyle}"'
        in read(APP / "Styles" / "SettingsShell.xaml"),
        "component card status has no caption style")
require("UpdateCardStatus(card, row, job, reason)" in centre,
        "catalog card status/progress/note updater is missing")

# ---- focus / reveal / return path ----
for token in ("PendingComponentCenterFocus = null", "ShowDetails(SettingsComponentCenter.Dlss5EntryId)",
              "StartBringIntoView", "Focus(FocusState.Programmatic)"):
    require(token in centre, "DLSS 5 focus path lost token: " + token)
require("if (!_pendingDlss5Focus)" in centre and "OpenedFromDlss5 = true" in centre,
        "a normal component-centre open can still force DLSS 5 expanded")
require("if (_pendingDlss5Focus)" in centre and "ApplyPendingFocus();" in centre,
        "DLSS 5 one-shot focus is not consumed on load")
require("IsExpanded" not in component_card and "ToggleButton" not in component_card
        and "ComponentDetailHost" in centre and "BuildDetails(" in centre
        and "ReturnToList()" in centre and "ComponentListBack" in centre,
        "component details must use the separate view and preserve list navigation")

# ---- pure flow layout contract ----
for token in ("FlowLayout.Arrange(", "MeasureOverride", "ArrangeOverride", "VisibleChildren()"):
    require(token in flow_panel, "SettingsFlowPanel lost token: " + token)
for token in ("internal static FlowResult Arrange(", "availableWidth", "widest", "verticalSpacing"):
    require(token in flow_layout, "FlowLayout lost token: " + token)
require("double.IsInfinity(availableWidth)" in flow_layout,
        "flow layout does not handle unconstrained measurement")

# ---- localization: pinned six-key UI19 family, seven non-target files omit it ----
partial = read(LEXICON / "AppLang.Ui19.cs")
declared = set(re.findall(r"public string (\w+) \{ get; set; \}", partial))
require(declared == set(UI19_CAPTIONS),
        "AppLang.Ui19.cs differs from the pinned UI19 family: " + str(sorted(declared ^ set(UI19_CAPTIONS))))
for key, (english, chinese) in UI19_CAPTIONS.items():
    require(f'public string {key} {{ get; set; }} =' in partial or key in partial,
            "missing UI19 property default: " + key)
    require(f'{key} = defaults.{key};' in partial, "missing UI19 fallback restore: " + key)
    require(f'public string {key}' in partial and english.replace("&", "&") in partial,
            "UI19 English default text drifted from the pinned contract: " + key)
require("RestoreUi19Fallback();" in read(LEXICON / "AppLang.cs"),
        "ApplyJson no longer calls the UI19 fallback restore")
applang = read(LEXICON / "AppLang.cs")
require(applang.find("RestoreUi18GroupFallback();") < applang.find("RestoreUi19Fallback();"),
        "UI19 fallback must restore after UI18 so the newest family is not overwritten")

en = json.loads(read(LANGUAGES / "en-US.json"))
zh = json.loads(read(LANGUAGES / "zh-CN.json"))
for key, (english, chinese) in UI19_CAPTIONS.items():
    require(en.get(key) == english, f"en-US {key} differs from pinned UI19 copy")
    require(zh.get(key) == chinese, f"zh-CN {key} differs from pinned UI19 copy")
    require(chinese != english, f"{key} is not translated")
for code in NON_TARGET_LANGUAGES:
    data = json.loads(read(LANGUAGES / (code + ".json")))
    leaked = sorted(set(UI19_CAPTIONS) & set(data))
    require(not leaked, f"{code}: UI19 keys must be omitted for fallback, found {leaked}")

# ---- live inventory: tools category still exactly the same seven rows ----
with tempfile.TemporaryDirectory() as temp:
    inventory_path = Path(temp) / "inventory.json"
    subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                    "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
    inventory = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
tools = [row for row in inventory["rows"] if row.get("browse_category") == "tools"]
require(len(inventory["rows"]) == 708, f"inventory rows changed: {len(inventory['rows'])}")
require({row["key"] for row in tools} == TOOLS_KEYS,
        "tools inventory changed: " + str(sorted(row["key"] for row in tools)))
require(len(tools) == 7 and sum(1 for row in tools if row["type"] == "Components") == 1,
        "tools category lost its seven rows / one component-centre tool")
require({row["key"] for row in tools if row["section_id"] == "SectionComponents"} == {"ComponentCenter"},
        "component-centre tool is no longer alone in SectionComponents")

print("UI19 OK: 3 tools secondary pages / 7 rows (config 4, diagnostics 2, component centre 1); "
      "stable ids, shared single-layer cards, component centre progress/errors/ops/one-shot focus, "
      "6 bilingual captions, seven non-target languages fall back")
