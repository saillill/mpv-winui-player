#!/usr/bin/env python3
"""UI-09g responsiveness regression: one pending display callback, background
HDR CPU scaling and cheap final-backbuffer probe instead of per-frame full
staging Map on the UI thread."""

from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


controller = read(APP / "Domains" / "Dlss5" / "Dlss5PreviewController.cs")
support = read(APP / "Domains" / "Playback" / "ControlState" / "Dlss5BridgeSupport.cs")
page = read(APP / "Domains" / "Playback" / "MpvPlayerPage_Dlss5.cs")
native = read(ROOT / "src" / "mpvw-native" / "MpvPlayer.cpp")
header = read(ROOT / "src" / "mpvw-native" / "MpvPlayer.h")

require("_presentPending" in controller and "_presentSerial" in controller
        and "DrainPresent" in controller
        and "Interlocked.Exchange(ref _presentPending, 1)" in controller,
        "UI display callback is not coalesced to one pending frame")
require("_presentSnapshot" in controller and "older queued frames are skipped" in controller,
        "display callback still uses the shared mutable frame buffer")
require("ScaleR10ForDisplay" in controller and "ScaleR10ForDisplay" in support,
        "HDR CPU scaling is not performed on the frame-loop thread")
require("_getHdrTargetSize" in controller and "GetDlss5HdrTargetSize" in page
        and "RefreshHdrTargetSize" in page,
        "panel target size is not cached for background scaling")
require("GetDlss5HdrTargetSize" in page and "_hdrTargetWidth" in page,
        "target cache missing")
require("probeTexture" in header and "final probe black" in native
        and "fullReadbackDue" in native and "readbackCountdown" in header,
        "native still maps a full GPU readback on every frame")
require("CopySubresourceRegion(preview->probeTexture.get()" in native,
        "cheap GPU probe path missing")
require("UpdateSubresource(preview->blitTexture.get(), 0, nullptr, pixels" in native,
        "same-size HDR upload must bypass CPU scaling on the UI thread")
require("CopyResource(backBuffer.get(), preview->blitTexture.get())" in native
        and "final backbuffer" in native,
        "UI09c direct-copy/final-backbuffer guard was removed")
print("OK: UI-09g one pending frame, background HDR scaling, probe guard and UI09c/09f hooks preserved")
