#!/usr/bin/env python3
"""UI-06 static wiring check: the no-video gate must stay on every enable path.

The gate is easy to bypass during a refactor: a new caller can reach
Dlss5PreviewHub.BeginPreview directly, the player page can forget to install
its media probe, or the controller can go back to a stale width/height fallback.
This checker reads the source, not the report, and fails when any of those
wiring facts disappears.
"""

from __future__ import annotations

import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
APP = REPO / "src" / "mpvw-app"

CHECKS = {
    "Domains/Settings/SettingsPage.Nvidia.Dlss5.cs": (
        "Dlss5PreviewHub.TryBeginPreview",
        "ShowDlss5NeedsVideoHint",
        "PageStatusBar",
    ),
    "Domains/Dlss5/Dlss5PreviewHub.cs": (
        "MediaProbe",
        "TryBeginPreview",
        "BeginPreviewCore",
    ),
    "Domains/Playback/MpvPlayerPage.xaml.cs": (
        "Dlss5PreviewHub.MediaProbe = ProbeDlss5Media",
        "Dlss5PreviewHub.MediaProbe = null",
    ),
    "Domains/Playback/MpvPlayerPage_Dlss5.cs": (
        "ProbeDlss5Media",
        "GetCurrentPath",
        "GetVideoTracks",
        "current-tracks/video/albumart",
    ),
    "Domains/Dlss5/Dlss5PreviewController.cs": (
        "Dlss5MediaGate.HasCurrentFrame",
        "ProcessingSizeOf",
    ),
    "Domains/Dlss5/Dlss5MediaGate.cs": (
        "HasCurrentFrame",
        "AudioCover",
    ),
}


def main() -> int:
    problems: list[str] = []
    for relative, tokens in CHECKS.items():
        path = APP / relative
        if not path.exists():
            problems.append(f"{relative}: missing")
            continue
        text = path.read_text(encoding="utf-8-sig")
        for token in tokens:
            if token not in text:
                problems.append(f"{relative}: missing '{token}'")

    # The shared switch path must not call the ungated compatibility entry.
    settings = (APP / "Domains/Settings/SettingsPage.Nvidia.Dlss5.cs").read_text(
        encoding="utf-8-sig")
    if "Dlss5PreviewHub.BeginPreview()" in settings:
        problems.append("SettingsPage.Nvidia.Dlss5.cs: shared switch bypasses TryBeginPreview")

    # A real command failure must still be a failure after the gate. This is a
    # source-level guard against "map every -12 to no video".
    support = (APP / "Domains/Playback/ControlState/Dlss5BridgeSupport.cs").read_text(
        encoding="utf-8-sig")
    if 'text.Contains("error running command"' in support:
        problems.append("Dlss5BridgeSupport.cs: a generic command error was reclassified as a media gate")

    if problems:
        for problem in problems:
            print(f"FAIL: {problem}", file=sys.stderr)
        return 1

    print(f"OK: UI-06 media gate wiring present in {len(CHECKS)} files")
    return 0


if __name__ == "__main__":
    sys.exit(main())
