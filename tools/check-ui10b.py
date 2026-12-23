#!/usr/bin/env python3
"""UI-10b: wheel-safe sliders and real draggable header regression."""

from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


slider = read(APP / "Infrastructure" / "Controls" / "WheelSafeSlider.cs")
generic = read(APP / "Themes" / "Generic.xaml")
builders = read(APP / "Domains" / "Playback" / "QuickControlPanel.Builders.cs")
dlss = read(APP / "Domains" / "Playback" / "QuickControlPanel.Dlss5.cs")
qc = read(APP / "Domains" / "Playback" / "QuickControlPanel.xaml.cs")
qx = read(APP / "Domains" / "Playback" / "QuickControlPanel.xaml")
panel = read(APP / "Domains" / "Playback" / "PlayerControl.ControlPanel.cs")

require("class WheelSafeSlider : Slider" in slider
        and "protected override void OnPointerWheelChanged" in slider
        and "do not call base" in slider.lower()
        and "e.Handled" not in slider,
        "WheelSafeSlider must suppress Slider wheel modification without consuming the routed event")
require("WheelSafeSlider" in generic and "DefaultSliderStyle" in generic,
        "WheelSafeSlider must retain the stock WinUI Slider template")
require("new WheelSafeSlider" in builders and "new WheelSafeSlider" in dlss,
        "quick panel sliders do not use WheelSafeSlider")
require("new Slider" not in builders and "new Slider" not in dlss,
        "a quick panel slider still uses the stock wheel-changing Slider")
require("PointerWheelChanged" not in builders and "PointerWheelChanged" not in dlss
        and "PageScroll_PointerWheelChanged" not in qc,
        "old double-scroll/wheel interception still present")
require('x:Name="HeaderRow" Background="Transparent"' in qx,
        "blank header area is not hit-testable")
require("Header_PointerPressed" in qc and "DragMoved" in qc
        and "GetCurrentPoint(null).Position" in qc and "_headerLastPoint" in qc,
        "header drag must use fixed XamlRoot-relative coordinates")
require("new Popup" in panel and "_controlPanelX += dx" in panel
        and "OnControlPanelRootChanged" in panel,
        "Popup does not follow real drag deltas/clamp on root change")
require("_dlss5PanelRefresh = RefreshDlss5Sliders" in dlss
        and "maskToggle?.IsOn == true" in dlss
        and "Dlss5PreviewHub.RequestHostRestart" in dlss,
        "DLSS readback/mask gating/apply wiring missing")
print("OK: UI-10b WheelSafeSlider, single parent wheel scroll, fixed-reference drag and DLSS wiring")
