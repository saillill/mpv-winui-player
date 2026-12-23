#!/usr/bin/env python3
"""UI-12b ordinary settings row narrow-window reflow regression."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
def read(p): return p.read_text(encoding="utf-8-sig")
def require(ok, msg):
    if not ok: raise SystemExit("FAIL: " + msg)

layout = read(APP / "Domains/Settings/Shell/SettingsShellRowLayout.cs")
row = read(APP / "Domains/Settings/Shell/SettingsShellRowControl.xaml.cs")
require("SettingsShellRowLayout" in layout and "ShouldStack" in layout
        and "Hysteresis" in layout and "InlineEditorCap" in layout,
        "pure row-layout width/hysteresis helper missing")
require("_adaptiveInline" in row and "ContentGrid.SizeChanged" in row
        and "SettingsShellRowLayout.ShouldStack(" in row and "_inlineEditorWidth" in row,
        "row does not react to real container width with saved inline editor width")
require("Grid.SetRow(EditorHost, 1)" in row and "Grid.SetColumn(EditorHost, 1)" in row
        and "Grid.SetColumnSpan(EditorHost, 2)" in row,
        "stacked placement missing")
require("Grid.SetRow(EditorHost, 0)" in row and "Grid.SetColumn(EditorHost, 2)" in row
        and "Grid.SetColumnSpan(EditorHost, 1)" in row and "EditorHost.MaxWidth = SettingsShellRowLayout.InlineEditorMaxWidth" in row,
        "wide restore alignment/cap missing")
require("setting.Type is not OptionType.Boolean" in row and "if (navigates)" in row
        and "_adaptiveInline = false;" in row,
        "compact/navigation rows must stay inline")
require("if (!_stackedInline)" in row and "if (desired > 0)" in row,
        "stacked width must not overwrite the saved inline editor width")
print("OK: UI-12b adaptive ordinary row layout/hysteresis")
