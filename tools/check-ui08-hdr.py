#!/usr/bin/env python3
"""Static regression for the native HDR10 path (UI-08)."""

from __future__ import annotations

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app" / "Domains"
NATIVE = ROOT / "src" / "mpvw-native"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


host = read(ROOT / "tools" / "dlss5-host" / "src" / "main.cpp")
native = read(NATIVE / "MpvPlayer.cpp")
header = read(NATIVE / "MpvPlayer.h")
idl = read(NATIVE / "MpvPlayer.idl")
controller = read(APP / "Dlss5" / "Dlss5PreviewController.cs")
session = read(APP / "Dlss5" / "Dlss5HostSession.cs")
page = read(APP / "Playback" / "MpvPlayerPage_Dlss5.cs")
xaml = read(APP / "Playback" / "MpvPlayerPage.xaml")
pipeline = read(APP / "Playback" / "ControlState" / "Dlss5FramePipeline.cs")

for needle, message in [
    ('"--hdr"', "host needs an HDR mode"),
    ("RGB_FULL_G2084_NONE_P2020", "host swap chain must declare PQ BT.2020"),
    ("host.hdr ? DXGI_FORMAT_R10G10B10A2_UNORM", "host source must be 10-bit in HDR"),
    ("host.hdr", "host readback must not always convert to BGRA8"),
]:
    require(needle in host, message)

require("TryGrabHdrPicture" in native and "display-swapchain" in native,
        "native capture must read mpv's presented display swap chain")
require("DXGI_FORMAT_R10G10B10A2_UNORM" in native and "DownscaleAreaR10" in native,
        "native capture must preserve 10-bit HDR")
require("HLG output is not supported" in native and 'gamma != "pq"' in native,
        "native capture must reject HLG with a precise reason")
require("RGB_FULL_G2084_NONE_P2020" in native and "R10G10B10A2_UNORM" in native,
        "native overlay must present HDR10 PQ")
require("TryGrabHdrPicture" in idl and "PresentDlss5HdrFrame" in idl,
        "HDR methods must be projected to C#")
require("AttachDlss5HdrPreview" in header and "PresentDlss5HdrFrame" in header,
        "native HDR methods missing from header")

for needle, message in [
    ("_hdr", "controller must branch on the source transfer"),
    ("OutputIsPq", "controller must recognize PQ"),
    ("OutputIsHlg", "controller must name HLG instead of treating it as PQ"),
    ("Dlss5HostSession.Start(folder, TimeSpan.FromSeconds(40), _hdr", "host session must be opened in HDR"),
    ("_presentHdr", "controller must use the HDR presenter"),
    ("the HDR overlay frame could not be presented", "HDR presentation failure must be visible"),
]:
    require(needle in controller, message)

require("--hdr" in session and "hdr ? 1 : 0" in session,
        "host session must carry HDR mode over the pipe")
require("Dlss5PreviewHdrPanel" in page and "AttachDlss5HdrPreview" in page
        and "PresentDlss5HdrFrame" in page,
        "page must host the native HDR surface")
require('x:Name="Dlss5PreviewHdrPanel"' in xaml,
        "HDR SwapChainPanel is missing from the player XAML")
require("OutputIsPq" in pipeline and "OutputIsHlg" in pipeline,
        "pure transfer decisions are missing")
require("SettingsDlss5UseBlocked" not in controller,
        "technical DLSS status must not replace the HDR path")

print("OK: UI-08 native HDR10 capture, host bridge, overlay and fallback wiring")
