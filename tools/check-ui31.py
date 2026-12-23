#!/usr/bin/env python3
"""UI31 narrow-window keyboard-focus contract.

The collapsed customize sidebar reveals its inverse control while hiding the
button that was just activated. Both click handlers must hand keyboard focus
to that reciprocal header button in the sidebar itself. Without this handoff
WinUI falls through to the first focusable control in the right pane
(CustomizeShowHiddenToggle), skipping every newly revealed sidebar control.

This is the fast source contract for that state transition; the isolated UIA
run in evidence/2026-12-17-ui31 records the real focus handoff.
"""
from __future__ import annotations

import sys
from pathlib import Path

for stream in (sys.stdout, sys.stderr):
    try:
        stream.reconfigure(encoding="utf-8", errors="replace")
    except (AttributeError, ValueError):
        pass

ROOT = Path(__file__).resolve().parents[1]
SETTINGS = ROOT / "src" / "mpvw-app" / "Domains" / "Settings"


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


shell = read(SETTINGS / "SettingsPage.CustomizeShell.cs")
page_xaml = read(SETTINGS / "SettingsPage.xaml")

# The buttons stay real visible header buttons; no synthetic key handling is needed.
sidebar = page_xaml[page_xaml.index('x:Name="SidebarPanel"'):page_xaml.index('x:Name="ExpandSidebarButton"')]
require('x:Name="CollapseSidebarButton"' in sidebar, "collapse control must stay in the visible sidebar header")
expand = page_xaml[page_xaml.index('x:Name="ExpandSidebarButton"'):page_xaml.index('<!-- Right: the editing pane')]
require('Click="ExpandSidebar_Click"' in expand and 'Width="32"' in expand and 'Height="32"' in expand,
        "expand rail control must stay the real 32 DIP button in the 44 DIP slot")

collapse_handler = method_body(shell, "private void CollapseSidebar_Click(")
expand_handler = method_body(shell, "private void ExpandSidebar_Click(")
require("SetSidebarCollapsed(true);" in collapse_handler
        and "ExpandSidebarButton.Focus(FocusState.Programmatic);" in collapse_handler
        and collapse_handler.index("SetSidebarCollapsed(true);") < collapse_handler.index("ExpandSidebarButton.Focus(FocusState.Programmatic);"),
        "collapsing must reveal and hand focus to the expand rail button")
require("SetSidebarCollapsed(false);" in expand_handler
        and "CollapseSidebarButton.Focus(FocusState.Programmatic);" in expand_handler
        and expand_handler.index("SetSidebarCollapsed(false);") < expand_handler.index("CollapseSidebarButton.Focus(FocusState.Programmatic);"),
        "expanding must reveal and hand focus to the reciprocal collapse button in the sidebar header")

setter = method_body(shell, "private void SetSidebarCollapsed(")
for token in (
    "SidebarPanel.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;",
    "ExpandSidebarButton.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;",
    "new GridLength(44)",
    "new GridLength(272)",
):
    require(token in setter, "sidebar collapse geometry/state token changed: " + token)
require("Focus(" not in setter,
        "SetSidebarCollapsed is also called during fresh session setup; focus repair belongs to explicit click gestures only")

print("OK: UI31 collapse/expand gestures hand focus to the reciprocal visible header button; 44/272 DIP geometry untouched")
