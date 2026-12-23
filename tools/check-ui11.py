#!/usr/bin/env python3
"""UI-11 settings-window shell regression (non-GUI)."""
from __future__ import annotations
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
def read(p): return p.read_text(encoding="utf-8-sig")

def require(ok, msg):
    if not ok: raise SystemExit("FAIL: " + msg)

designs = read(APP / "Domains/Settings/Shell/SettingsShellDesigns.cs")
row = read(APP / "Domains/Settings/Shell/SettingsShellRowControl.xaml.cs")
slider = read(APP / "Domains/Settings/Shell/SettingsShellSliderNumberBoxControl.xaml")
slidercs = read(APP / "Domains/Settings/Shell/SettingsShellSliderNumberBoxControl.xaml.cs")
dlss = read(APP / "Domains/Settings/SettingsPage.Nvidia.Dlss5.cs")
factory = read(APP / "Domains/Settings/Shell/OptionEditorFactory.cs")
require("Caption = lang.ShellDlss5Name" in designs and
        "Row(tree, \"ActionDlss5Compare\"" in designs and
        "Rows(tree, canReset, \"ActionDlss5CharacterMask\", \"ActionDlss5Skin\")" in designs and
        "Rows(tree, canReset, \"ActionDlss5Strength\", \"ActionDlss5Rate\"," in designs and
        "IsExpander = true" in designs,
        "DLSS5 detail grouping is not enable/compare, mask/skin, strength/rate, advanced")
require("ResetAction" in dlss and dlss.count("ResetAction") >= 4
        and "ResetAction = () =>" in dlss,
        "DLSS5 continuous rows lack per-key reset actions")
require("DescriptionText" in slider and "ResetButton" in slider and "LabelText" in slider
        and "Grid.ColumnSpan=\"3\"" in slider,
        "shared continuous slider is not label/value/reset + full-width slider")
require("OnPointerWheelChanged" not in slider and "DefaultStyleKey" not in slider,
        "settings slider should keep the stock WinUI slider wheel behavior")
require("RowGlyph.Visibility = Visibility.Collapsed" in row and "Grid.SetColumnSpan(EditorHost, 3)" in row,
        "full-row slider still reserves glyph/does not span the card")
require("_ when option.RangeSlider => RowShape.FullRow" in factory,
        "range sliders are not using the shared full-row shape")
print("OK: UI-11 settings shell card/slider/DLSS grouping regression")
