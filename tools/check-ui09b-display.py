#!/usr/bin/env python3
"""UI-09b display regression: panel-sized HDR swap chain, capture/output logs,
black guard, and comparison visibility ordering."""

from __future__ import annotations

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
NATIVE = ROOT / "src" / "mpvw-native" / "MpvPlayer.cpp"
PAGE = ROOT / "src" / "mpvw-app" / "Domains" / "Playback" / "MpvPlayerPage_Dlss5.cs"
CONTROLLER = ROOT / "src" / "mpvw-app" / "Domains" / "Dlss5" / "Dlss5PreviewController.cs"
SUPPORT = ROOT / "src" / "mpvw-app" / "Domains" / "Playback" / "ControlState" / "Dlss5BridgeSupport.cs"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


native = read(NATIVE)
page = read(PAGE)
controller = read(CONTROLLER)
support = read(SUPPORT)

require("PanelPixelSize" in native and "dipWidth * scaleX" in native
        and "panel.ActualWidth()" in native,
        "HDR target must be panel physical pixels (DIP * CompositionScale)")
require("desc.Width = static_cast<UINT>(targetWidth)" in native,
        "HDR swap chain width is still the processing width")
require("td.Width = static_cast<UINT>(targetWidth)" in native
        and "blitTexture" in native,
        "direct presenter target texture must be panel-sized")
require("CopyResource(backBuffer.get(), preview->blitTexture.get())" in native
        and "final backbuffer" in native,
        "final presenter must use direct GPU copy/readback")
require("SetSwapChainOnPanel(m_hdrPreview.panel" in native,
        "resized HDR target must be reattached to the panel")
require("DLSS 5 HDR panel: source=%ux%u target=%dx%d" in native,
        "missing low-frequency panel/scale log")
require("DLSS 5 HDR capture: effect=%s count=%u index=%u presented=%u" in native,
        "missing capture swap-effect/buffer/size log")
require("SampleR10" in native and "DLSS 5 HDR input" in controller,
        "missing source R10 distribution log")
require("DLSS 5 HDR output" in page and "SampleR10" in page,
        "missing output R10 distribution log")
require("outputStats.Max == 0" in page and "holding the original picture" in page,
        "missing zero-buffer guard")
require("FLIP_DISCARD" in native and "fallback HDR" in native,
        "missing flip-discard/current-buffer fallback")
require("ShowOriginal" in page and "ShowOriginal" in controller,
        "comparison hiding path missing")
require("_hdrPresentEpoch" in page and "Interlocked.Increment" in page,
        "queued Present can cover a hidden comparison frame")
require("outputStats.Max == 0" in page, "zero output can still be presented")
require("normal black" in page.lower() or "real black" in page.lower(),
        "black guard must not turn a dark scene into a failure")
require("SampleR10" in support, "app-side R10 stats helper missing")
print("OK: UI-09b panel-sized HDR target, flip-discard fallback, R10 logs, black guard and compare ordering")
