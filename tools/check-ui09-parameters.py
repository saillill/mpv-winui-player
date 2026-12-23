#!/usr/bin/env python3
"""Static regression for UI-09: HDR visibility bug, compare mode and RenoDX keys."""

from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


settings = read(APP / "Domains" / "Settings" / "SettingsPage.Nvidia.Dlss5.cs")
designs = read(APP / "Domains" / "Settings" / "Shell" / "SettingsShellDesigns.cs")
browse = read(APP / "Domains" / "Settings" / "Layout" / "SettingsBrowsePages.cs")
card = read(APP / "Domains" / "Playback" / "QuickControlPanel.Video.cs")
page = read(APP / "Domains" / "Playback" / "MpvPlayerPage_Dlss5.cs")
controller = read(APP / "Domains" / "Dlss5" / "Dlss5PreviewController.cs")
hub = read(APP / "Domains" / "Dlss5" / "Dlss5PreviewHub.cs")
config = read(APP / "Domains" / "Dlss5" / "Dlss5RenoDxConfig.cs")
zh = read(APP / "Languages" / "zh-CN.json")
for expected in (
    '"SettingsDlss5RenoDxNote": "更改后，关闭再开启 DLSS 5 即可生效。"',
    '"SettingsDlss5NrIntensityDesc": "值越高，增强效果越明显。"',
    '"SettingsDlss5Compare": "查看原画"',
    '"SettingsDlss5CompareDesc": "关闭后返回增强画面。暂停视频可对比同一帧。"',
):
    require(expected in zh, "UI09 copy drifted: " + expected)
for banned in ("受管键", "旧版桥接器", "NRIntensity", "NRAutoMask", "NRSkinStructure",
               "NRLocal", "NRTransfer", "NRColor", "NRDetail", "NRPasses", "NRResolution"):
    require(banned not in zh, "implementation jargon leaked into Chinese DLSS UI: " + banned)

for key in ("NRIntensity", "NRAutoMask", "NRSkinStructure", "NRLocalTone",
            "NRLocalStructure", "NRTransferStrength", "NRColorStrength",
            "NRDetailStability", "NRPasses", "NRResolutionScale"):
    require(f'"{key}"' in config, f"missing actual RenoDX key {key}")
require('new("NRIntensity", 1.0, 0.0, 1.0)' in config,
        "v10.8 NRIntensity must stop at 1")
require('new("NRSkinStructure", -1.0, -1.0, 1.0)' in config,
        "NRSkinStructure range is wrong")
require('new("NRAutoMask", 1.0, 0.0, 1.0)' in config,
        "NRAutoMask default/range is wrong")
require("SetStrength" not in settings,
        "old app bridge strength must not pretend to drive the host plugin")
for needle in ("Dlss5RenoDxConfig.GetDouble(\"NRIntensity\")",
               "Dlss5RenoDxConfig.SetDouble(\"NRIntensity\"",
               "Dlss5RenoDxConfig.GetBool(\"NRAutoMask\")",
               "Dlss5RenoDxConfig.SetBool(\"NRAutoMask\"",
               "Dlss5RenoDxConfig.GetDouble(\"NRSkinStructure\")",
               "Dlss5RenoDxConfig.SetDouble(\"NRSkinStructure\""):
    require(needle in settings, f"settings page lacks {needle}")
require("ActionDlss5Compare" in settings and "ShowOriginal" in settings,
        "settings comparison toggle missing")
require("ActionDlss5RenoDxReset" in settings and "ResetDefaults()" in settings,
        "RenoDX defaults restore missing")
require('IsExpander = true' in designs and 'SettingsDlss5AdvancedGroup' in designs,
        "advanced RenoDX group is not collapsed behind an expander")
require("ActionDlss5CharacterMask" in browse and "ActionDlss5RenoDxResolution" in browse,
        "new DLSS rows are not in the browse leaf")

require("Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Visible" in page,
        "HDR present bug: every enhanced frame must reassert panel visibility")
require("Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed" in page,
        "HDR hide path missing")
require("ShowOriginal" in controller and "Hide()" in controller,
        "comparison mode does not keep host alive while hiding overlay")
require("ShowOriginal" in hub, "hub comparison state missing")
require("PlaybackDlss5Compare" in card and "ShowOriginal" in card,
        "quick control panel comparison button missing")
require("ReShade.ini" in config and "PatchIniText" in config,
        "ReShade.ini target-key patch missing")

print("OK: UI-09 HDR visible-frame fix, compare toggle, and real RenoDX parameter wiring")
