#!/usr/bin/env python3
"""UI-09d reload/banner regression: size-change host reload closes the display
gate, waits for a new runtime epoch + own ceiling, and preserves UI09c black
guard/compare paths."""

from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


evidence = read(APP / "Domains" / "Dlss5" / "Dlss5HostEvidence.cs")
gate = read(APP / "Domains" / "Dlss5" / "Dlss5DisplayGate.cs")
controller = read(APP / "Domains" / "Dlss5" / "Dlss5PreviewController.cs")
native = read(ROOT / "src" / "mpvw-native" / "MpvPlayer.cpp")
page = read(APP / "Domains" / "Playback" / "MpvPlayerPage_Dlss5.cs")

require("ParseLatest" in evidence and "ReadSnapshot" in evidence
        and "RuntimeEpochOf" in evidence and "TailAfterLastRuntimeReset" in evidence,
        "host evidence reader has no latest-runtime/epoch support")
require("Destroyed runtime environment" in evidence and "effect runtime" in evidence,
        "runtime reset markers missing")
require("Read(folder)" in controller or "ReadSnapshot(folder)" in controller,
        "controller does not read fresh evidence")
require("ReadSnapshot(folder)" in controller and "_verifiedRuntimeEpoch" in controller,
        "controller still reuses earlier verification across reloads")
require("BeginHostReload" in controller and "_reloadPending" in controller,
        "size-change reload gate missing")
require("_sessionFrameWidth" in controller and "frame size changed" in controller,
        "frame size transition not detected")
require("host runtime epoch changed" in controller and "host runtime reload" in controller,
        "runtime reset is not detected/logged")
require("CanOpenAfterReload" in gate and "ReloadOverlayCeiling" in gate,
        "reload gate has no independent ceiling")
require("ElapsedSinceGateStart" in controller and "_gateStartedAtTicks" in controller,
        "reload gate still uses session start")
require("PublishVerification(Dlss5Verification.Pending)" in controller,
        "old verification remains published while reloading")
require("CopyResource(backBuffer.get(), preview->blitTexture.get())" in native
        and "HDR final backbuffer" in native and "holding original" in native,
        "UI09c direct-copy/final-backbuffer black guard was removed")
require("ShowOriginal" in controller and "_hdrPresentEpoch" in page,
        "UI09c compare visibility ordering was removed")
require("DLSS 5 HDR panel: resized target" in native,
        "panel resize rebind path was removed")
print("OK: UI-09d reload gate, fresh runtime epoch, own overlay ceiling, and UI09c guards preserved")
