#!/usr/bin/env python3
"""UI-34 R6 A10: quick-panel filters, shader group, current-file scope and return to settings."""

from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


filters_path = APP / "Domains" / "Playback" / "QuickControlPanel.Filters.cs"
model_path = APP / "Domains" / "Playback" / "ControlState" / "ShaderChainState.cs"
require(filters_path.exists(), "quick panel has no dedicated filter page implementation")
require(model_path.exists(), "shader chain model is missing")

filters = read(filters_path)
model = read(model_path)
video = read(APP / "Domains" / "Playback" / "QuickControlPanel.Video.cs")
qc = read(APP / "Domains" / "Playback" / "QuickControlPanel.xaml.cs")
ctrl = read(APP / "Domains" / "Playback" / "PlayerControl.ControlPanel.cs")
main = read(APP / "Shell" / "MainWindow.xaml.cs")
scope = read(APP / "Domains" / "Settings" / "SettingsPage.Scope.cs")
swin = read(APP / "Domains" / "Settings" / "SettingsWindow.xaml.cs")
lang = read(APP / "Lexicon" / "Language" / "AppLang.cs")

# The panel is the temporary, current-file surface. It writes only file-local
# options, never Settings/mpv.conf persistence.
require("internal void BuildFilters(" in filters, "filter page builder moved or missing")
for forbidden in ("WriteManagedMpvConfig", "SendMpvCommand", "ApplyMpv", "AppSetting."):
    require(forbidden not in filters, f"quick filter page must not persist or edit defaults: {forbidden}")
for call in (
    'TrySetFileOption("vf"',
    'TrySetFileOption("glsl-shaders"',
    'TrySetFileOption(property',
    'TryGetPropertyString("vf"',
    'TryGetPropertyString("glsl-shaders"',
):
    require(call in filters, f"filter page misses live operation: {call}")
require(filters.count("before") >= 4 and "TrySetFileOption(\"vf\", before)" in filters
        and "TrySetFileOption(\"glsl-shaders\", before)" in filters,
        "filter writes must restore the previous raw value on failure")
require('TrySetFileOption(property, before)' in filters, "boolean filter write must restore on failure")
require("QuickFilterFailed" in filters and "QuickShaderFailed" in filters,
        "filter failures must be reported on the page")
require("QuickFilterScope" in filters and "FooterRow.Text" in filters,
        "filter page must state the current-file scope in the footer")

# Built-in effects stay; deinterlace's real auto value must not be shown as unknown.
for effect in ("sharpen", "blur", "deband", "deinterlace"):
    require(f'"{effect}"' in filters, f"filter page lost {effect}")
require('"auto"' in filters and "ParseFilterToggle" in filters,
        "deinterlace auto value must be parsed as a known enabled state")

# Shader group reads the live glsl-shaders chain and exposes per-entry switches
# plus an explicit link to the settings manager.
for token in ("ShaderChainSnapshot.Parse", "WithEnabled", "RefreshShaderToggles",
              "ShellShaderChainTitle", "QuickShaderManage", "FilterShadersSettingsRequested"):
    require(token in filters, f"shader group missing {token}")
require("ShaderToggleRow" in filters and "ToggleSwitch" in filters,
        "shader rows need a native switch")

# Pure model: parse/serialize keeps order, duplicates and unknown/external paths.
for token in ("ShaderChainEntry", "ShaderChainSnapshot", "Parse", "Compose", "WithEnabled",
              "DisplayName", "SameEntries"):
    require(token in model, f"shader chain model missing {token}")
require("StartsWith('!')" in model or "StartsWith('!')" in model, "disabled marker parsing missing")

# Navigation: panel -> settings video filters and shaders page.
require("internal event Action? FilterShadersSettingsRequested" in qc,
        "quick panel event for shader management missing")
require("_shaderRows.Clear()" in qc, "filter page state must clear on page teardown")
require("panel.FilterShadersSettingsRequested" in ctrl and "OnPanelFilterShadersRequested" in ctrl,
        "host must wire the shader management request")
require("OpenSettingWindow(showFilterShaders: true)" in ctrl,
        "host must open settings at the shader page")
require("bool showFilterShaders = false" in main and "ShowFilterShaders()" in main,
        "main window lacks the direct filter-settings parameter")
require("internal void ShowFilterShaders()" in swin, "settings window lacks the shader-page route")
require('ShowBrowseLocation("video", SettingsBrowsePages.VideoFiltersShadersGroup)' in scope,
        "settings page lacks the filters-and-shaders destination")

# Localization: authored zh-CN/en-US, restored to English defaults for other locales.
keys = ("QuickFilterScope", "QuickFilterFailed", "QuickShaderFailed", "QuickShaderEmpty",
        "QuickShaderUnknown", "QuickShaderManage")
for key in keys:
    require(f"public string {key} " in lang, f"AppLang lacks {key}")
    require(f"{key} = sampleDefaults.{key};" in lang, f"AppLang fallback restore lacks {key}")
for name in ("zh-CN.json", "en-US.json"):
    data = json.loads((APP / "Languages" / name).read_text(encoding="utf-8-sig"))
    for key in keys:
        require(isinstance(data.get(key), str) and data[key].strip(), f"{name} lacks {key}")

print("OK: UI-34 A10 filter page, shader group, file-local readback/restore and settings route")
