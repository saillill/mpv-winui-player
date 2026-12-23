#!/usr/bin/env python3
"""UI-12 settings shell reset/layout/NVIDIA regression (non-GUI)."""
from __future__ import annotations
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
def read(p): return p.read_text(encoding="utf-8-sig")

def require(ok, msg):
    if not ok: raise SystemExit("FAIL: " + msg)

slider_xaml = read(APP / "Domains/Settings/Shell/SettingsShellSliderNumberBoxControl.xaml")
slider_cs = read(APP / "Domains/Settings/Shell/SettingsShellSliderNumberBoxControl.xaml.cs")
row = read(APP / "Domains/Settings/Shell/SettingsShellRowControl.xaml.cs")
designs = read(APP / "Domains/Settings/Shell/SettingsShellDesigns.cs")
dlss = read(APP / "Domains/Settings/SettingsPage.Nvidia.Dlss5.cs")
require('Visibility="Collapsed"' in slider_xaml and "ResetButton" in slider_xaml,
        "reset button is not hidden by default")
require("SetResetAvailable" in slider_cs and "ResetRequested" in slider_cs
        and "ResetButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed" in slider_cs,
        "slider reset visibility is not driven by real availability")
require("range.SetResetAvailable(Item?.CanReset == true || setting.ResetAction is not null)" in row,
        "row does not route only real reset actions to the slider")
require("DescriptionText" in slider_xaml and "TextWrapping=\"Wrap\"" in slider_xaml,
        "full-width slider description hierarchy missing")
require("ResetAction" in dlss and "NRIntensity" in dlss,
        "DLSS reset actions missing")
require("NvidiaEnhanceStatus" in designs and "HdrAutoLog" in designs
        and "IsExpander" not in designs[designs.find("private static SettingsShellPage BuildNvidia"):
                                             designs.find("private static SettingsShellPage BuildDlss5")],
        "NVIDIA status/log must stay visible cards, not an expander")
require("ActionDlss5CharacterMask" in designs and "ActionDlss5Strength" in designs
        and "ActionDlss5RenoDxTone" in designs,
        "DLSS grouping keys missing")
print("OK: UI-12 slider reset visibility, wrapping hierarchy and visible NVIDIA diagnostics")
