#!/usr/bin/env python3
"""UI-10 quick-control DLSS page, Windows-style slider rows and draggable popup."""

from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


q = read(APP / "Domains" / "Playback" / "QuickControlPanel.Dlss5.cs")
panel = read(APP / "Domains" / "Playback" / "PlayerControl.ControlPanel.cs")
qc = read(APP / "Domains" / "Playback" / "QuickControlPanel.xaml.cs")
qx = read(APP / "Domains" / "Playback" / "QuickControlPanel.xaml")
builders = read(APP / "Domains" / "Playback" / "QuickControlPanel.Builders.cs")
config = read(APP / "Domains" / "Dlss5" / "Dlss5RenoDxConfig.cs")
shell = read(APP / "Domains" / "Settings" / "Shell" / "SettingsShellSliderNumberBoxControl.xaml")
shellcs = read(APP / "Domains" / "Settings" / "Shell" / "SettingsShellSliderNumberBoxControl.xaml.cs")
factory = read(APP / "Domains" / "Settings" / "Shell" / "OptionEditorFactory.cs")

for key in ("NRAutoMask", "NRSkinStructure", "NRIntensity", "NRLocalTone", "NRLocalStructure",
            "NRTransferStrength", "NRColorStrength", "NRDetailStability", "NRPasses", "NRResolutionScale"):
    require(f'"{key}"' in q, f"quick DLSS page missing {key}")
    require(f'"{key}"' in config, f"config missing {key}")
require("BuildDlss5Settings" in q and "PanelSliderLayout" in q and "PanelExpander" in q,
        "quick DLSS page layout missing")
require("maskToggle?.IsOn == true" in q and "Dlss5RenoDxConfig.SetBool(\"NRAutoMask\"" in q,
        "skin must be gated by mask while keeping value")
require("Dlss5PreviewHub.RequestHostRestart" in q and "SettingsDlss5NextStart" in q,
        "explicit apply/next-start note missing")
require("Dlss5RenoDxConfig.ResetDefaults" in q, "quick reset missing")
video = read(APP / "Domains" / "Playback" / "QuickControlPanel.Video.cs")
tabs = panel[panel.index("if (_audioOnly)"):panel.index("panel.SetPages(pages)")]
video_tabs = tabs[tabs.index("else"):]
require(tabs.count("panel.BuildEnhancement") == 1 and "panel.BuildEnhancement" in video_tabs
        and "panel.BuildFilters" in video_tabs and "panel.BuildDlss5Settings" not in tabs,
        "video needs one enhancement tab and a separate filter tab")
require("internal void BuildEnhancement(" in video, "enhancement builder missing")
enhancement = video.split("internal void BuildEnhancement(", 1)[1].split("\n    }", 1)[0]
require("BuildEnhancementOverview(root)" in enhancement and "BuildDlss5Settings(root)" not in enhancement,
        "the enhancement tab must open a summary, not the full parameter editor")
effects = read(APP / "Domains" / "Playback" / "QuickControlPanel.Enhancement.cs")
for effect in ("Vsr", "Hdr", "Dlss5", "Rife"):
    require(f"Effect.{effect}" in effects, f"missing quick effect: {effect}")
require("Enum.GetValues<Effect>()" in effects and "ShowEffectDetail(" in effects
        and "BuildDlss5Settings(root)" in effects and "BackButton" in qx
        and "BackButton.Click" in qc and "ShowPage(_selectedPageIndex)" in qc,
        "independent quick switches and in-panel return path missing")
require("slider.Value = value" in q and "QuickGlobal" in effects and "NumberBox" in q,
        "global scope, exact numeric entry and slider readback required")
require("PanelPinButton" in qx and "PlaybackControlCloseButton" in qx
        and "dismiss.Visibility = pinned" in panel and "dismiss.PointerPressed" in panel
        and "Canvas.SetLeft" in panel and "Canvas.SetTop" in panel and "CloseQuickPanel" in panel,
        "quick controls need pin, click-away dismissal and close")
require("_controlPanelPopup" in panel
        and "new Popup" in panel and "DragMoved" in panel and "OnControlPanelRootChanged" in panel,
        "draggable popup/root clamp missing")
require("ContentDialog" not in panel, "old modal ContentDialog still hosts quick panel")
require("Header_PointerPressed" in qc and "Header_PointerMoved" in qc and "PanelDlss5DragHint" in qc,
        "header drag hint/handlers missing")
require("PanelSliderLayout" in builders and "Width = new GridLength(1, GridUnitType.Star)" in builders,
        "quick sliders are not two-row full-width")
require("LabelText" in shell and "ResetButton" in shell and "Grid.ColumnSpan=\"3\"" in shell,
        "settings continuous slider not Windows-style")
require("ResetRequested" in shellcs and "SetResetAvailable" in shellcs and "FullRow" in factory,
        "settings slider reset/full-row not wired")
print("OK: UI-10 quick DLSS page, real keys, two-row sliders and draggable Popup")
