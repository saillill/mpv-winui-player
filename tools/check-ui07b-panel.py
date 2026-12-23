#!/usr/bin/env python3
"""UI-07b targeted regression: on-demand probe, short DLSS status and stable height."""

from __future__ import annotations

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app" / "Domains" / "Playback"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


video = read(APP / "QuickControlPanel.Video.cs")
panel = read(APP / "PlayerControl.ControlPanel.cs")
xaml = read(APP / "QuickControlPanel.xaml")

# Fresh session: first video page owns the on-demand trigger and the shared
# SettingsDlss5Actions.ReprobeAsync is the only probe it may call.
require("EnsurePanelProbe()" in video, "video card must start EnsurePanelProbe")
require("SettingsDlss5Actions.ReprobeAsync()" in video,
        "panel must use the shared deduplicated probe")
require("_panelProbeRequested" in video and "_panelProbeInFlight" in video,
        "panel probe needs request/in-flight dedupe")
require("Dlss5NgxStatus.Unknown" in video and "Dlss5VerificationState.NotAttempted" in video,
        "probe must skip existing probe/verification state")
require("Dlss5HostFolder.Probe" not in video and "new Dlss5" not in video,
        "panel must not introduce a second probe")
require(not re.search(r"(?<!Try)BeginPreview\s*\(", video),
        "panel must not bypass the media gate")

# Short, user-facing states; no feature-18 technical sentence.
for key in ("PanelDlss5Probing", "PanelDlss5Available", "PanelDlss5Check",
            "PanelDlss5Starting", "SettingsDlss5NeedsVideo"):
    require(key in video, f"missing DLSS status {key}")
require("SettingsDlss5UseBlocked" not in video,
        "technical feature-18 status leaked into the panel")
require("OnContent = string.Empty" in video and "OffContent = string.Empty" in video,
        "switch must not repeat On/Off text")

# Standard system settings glyph: the gear must not use the Fluent icon font.
gear_start = video.index('Glyph = "\\uE713"')
gear_start = video.rfind("Content = new FontIcon", 0, gear_start)
gear_end = video.index("},", gear_start)
require("FontFamily" not in video[gear_start:gear_end],
        "DLSS gear still uses the panel/house icon font")

# One fixed panel height with a single page scroll; title is the higher ramp.
require("PanelPreferredContentHeight" in panel and "panel.Height" in panel,
        "host must set one stable panel height")
require("PanelMinContentHeight" in panel and "PanelChromeAllowance" in panel,
        "low-window shrink constants missing")
require('x:Name="PageScroll"' in xaml and 'x:Name="PageHost"' in xaml,
        "single scrolling page host missing")
require('x:Name="HeaderScope"' not in xaml,
        "redundant header description still present")
require('SubtitleTextBlockStyle' in xaml,
        "title hierarchy was not raised")

print("OK: UI-07b on-demand DLSS probe, short status, gear and stable panel height")
