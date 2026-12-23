#!/usr/bin/env python3
"""Check the optional DLSS 5 host's ReShade/RenoDX UI configuration.

The DLSS 5 host is an optional component installed beside the player, not an
output of build.ps1. Its ReShade.ini is therefore easy to forget when the
payload is refreshed, and the visible symptoms are third-party overlays and
hotkey prompts over the picture. This checker keeps the keys the app expects
in one place, and prints the payload hashes so a deploy can prove the engine
and add-ons were not replaced.

Usage:
    python tools/check-dlss5-host-config.py
    python tools/check-dlss5-host-config.py --host-dir D:\\mpvw\\dlss5-host
    python tools/check-dlss5-host-config.py --host-dir . --json

Exit code 0 when every required key has the expected value, 1 otherwise.
"""

import argparse
import hashlib
import json
import os
import pathlib
import re
import sys


REQUIRED = {
    "INSTALL": {
        "MaxEffectRuntimes": "1",
    },
    "INPUT": {
        "KeyOverlay": "0,0,0,0",
        "KeyScreenshot": "0,0,0,0",
    },
    "OVERLAY": {
        "ShowFPS": "0",
        "ShowPresetTransitionMessage": "0",
        "ShowScreenshotMessage": "0",
        "ShowForceLoadEffectsButton": "0",
        # A hidden host has no way to click through ReShade's first-run
        # tutorial; leaving TutorialProgress at 0 makes the splash permanent.
        "TutorialProgress": "4",
    },
    "RenoDX.DLSS5": {
        # "Do not disturb": hides the status pill, toasts and issue notes the
        # add-on draws over the picture. UiIssueNotice alone did not hide the
        # ENGAGED toast measured in UI-04; this key did.
        "UiDoNotDisturb": "1",
        # The add-on's own corner notice and its F6/F5/F7 hotkeys. These are
        # third-party UI, not the app's notification service.
        "UiIssueNotice": "0",
        "NRToggleKey": "0",
        "NRScreenshotKey": "0",
        "NRShotKey": "0",
        # The add-on's own cost meter is a status HUD over the picture.
        "NRCostMeter": "0",
        "NRPresentGuides": "0",
        "NRDiagnostics": "0",
    },
}

# Files that make up the optional payload. They are hashed, never required to
# be a particular version: the point is to compare before/after a deploy.
PAYLOAD = (
    "dxgi.dll",
    "dlss5-feed.addon64",
    "renodx-dlss5.addon64",
    "dlss5-host.exe",
)


def parse_ini(path: pathlib.Path) -> dict[str, dict[str, str]]:
    sections: dict[str, dict[str, str]] = {}
    current = ""
    for raw in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        line = raw.strip()
        if not line or line.startswith(("#", ";")):
            continue
        if line.startswith("[") and line.endswith("]"):
            current = line[1:-1].strip()
            sections.setdefault(current, {})
            continue
        m = re.match(r"^([^=]+?)\s*=\s*(.*)$", line)
        if m and current:
            sections.setdefault(current, {})[m.group(1).strip()] = m.group(2).strip()
    return sections


def sha256(path: pathlib.Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument(
        "--host-dir",
        default=os.environ.get("MPVW_DLSS5_HOST_DIR", r"C:\Apps\mpvw\dlss5-host"),
        help="folder containing ReShade.ini and the optional payload",
    )
    ap.add_argument("--json", action="store_true")
    args = ap.parse_args()

    host = pathlib.Path(args.host_dir)
    ini = host / "ReShade.ini"
    errors: list[str] = []
    values: dict[str, dict[str, str]] = {}
    if not ini.is_file():
        errors.append(f"missing {ini}")
    else:
        values = parse_ini(ini)
        for section, wanted in REQUIRED.items():
            for key, expected in wanted.items():
                actual = values.get(section, {}).get(key)
                if actual is None:
                    errors.append(f"[{section}] {key} is missing (expected {expected})")
                elif actual != expected:
                    errors.append(f"[{section}] {key}={actual!r} (expected {expected!r})")

    hashes = {}
    for name in PAYLOAD:
        path = host / name
        if path.is_file():
            hashes[name] = sha256(path)
        else:
            errors.append(f"missing payload file {path}")

    # The player's own folder must not contain an injected dxgi.dll: the
    # optional component lives in its own subfolder on purpose.
    player_dxgi = host.parent / "dxgi.dll"
    if player_dxgi.exists():
        errors.append(f"unexpected injected proxy beside the player: {player_dxgi}")

    if args.json:
        print(json.dumps({"ok": not errors, "errors": errors, "hashes": hashes}, ensure_ascii=False, indent=2))
    else:
        for name, digest in hashes.items():
            print(f"{name}  {digest}")
        if errors:
            for error in errors:
                print(f"FAIL: {error}")
        else:
            print(f"OK: DLSS 5 host UI configuration in {host}")
    return 0 if not errors else 1


if __name__ == "__main__":
    raise SystemExit(main())
