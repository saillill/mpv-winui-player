#!/usr/bin/env python3
"""UI-09c black-frame regression: direct GPU copy presenter, CPU scale, final
back-buffer readback and immediate non-black-source fallback."""

from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
NATIVE = ROOT / "src" / "mpvw-native" / "MpvPlayer.cpp"
HEADER = ROOT / "src" / "mpvw-native" / "MpvPlayer.h"
PAGE = ROOT / "src" / "mpvw-app" / "Domains" / "Playback" / "MpvPlayerPage_Dlss5.cs"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


native, header, page = read(NATIVE), read(HEADER), read(PAGE)

require("blitTexture" in header and "readbackTexture" in header,
        "direct presenter textures are not declared")
require("cpuTarget" in header, "CPU scaled target buffer is not declared")
require("CopyResource(backBuffer.get(), preview->blitTexture.get())" in native,
        "final presenter must direct-CopyResource the target texture to the back buffer")
require("CopyResource(preview->readbackTexture.get(), backBuffer.get())" in native,
        "final GPU back buffer is not read back before Present")
require("final backbuffer" in native and "holding original" in native,
        "final back-buffer readback/fallback log missing")
require("outputStats.max > 0 && finalBlack" in native,
        "non-black source with black final back buffer is not refused")
require("ForceOpaqueR10" in native and "0xC0000000u" in native,
        "opaque alpha is not forced in the presenter target")
require("DownscaleAreaR10" in native and "ScaleR10Bilinear" in native,
        "different-size target scaling path missing")
require("D3DCompile(kHdrPreviewShader" not in native and "preview->Draw(" not in native,
        "obsolete shader draw path still active in the presenter")
require("Present(0, 0)" in native and "FAILED(presentResult)" in native,
        "Present result is not checked")
require("Dlss5PreviewHdrPanel.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed" in page
        and "native present held" in page,
        "app does not hide/fallback when the native final buffer is refused")
require("DLSS 5 HDR final backbuffer" in native,
        "final readback log is missing")
print("OK: UI-09c direct copy/scaled present, final GPU readback, alpha and black-source fallback")
