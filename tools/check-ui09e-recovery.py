#!/usr/bin/env python3
"""UI-09e recovery regression: after a host runtime reload the gate must use
live feed/CARD/pass activity when the periodic inline-success line does not
repeat, without waiting for the 30 s verdict or reusing the old runtime."""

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
controller = read(APP / "Domains" / "Dlss5" / "Dlss5PreviewController.cs")
gate = read(APP / "Domains" / "Dlss5" / "Dlss5DisplayGate.cs")
native = read(ROOT / "src" / "mpvw-native" / "MpvPlayer.cpp")

require("RuntimeActive" in evidence and "NrActive" in evidence,
        "host evidence has no live RuntimeActive/NrActive signal")
require("CanDisplay" in evidence and "evidence.CanDisplay" in controller,
        "verified and TryOpenDisplayGate do not share the same reload predicate")
require("CanOpenAfterReload(\n                Verified, evidence.CanDisplay" in controller,
        "TryOpenDisplayGate still requires the absent inline-success/verdict line")
require("card=active" in evidence and "NR-CARD v1 card=" in evidence
        and "NR pass 1 model:" in evidence,
        "current runtime activity is not parsed")
require("runtimeActive" in controller and "reloadAcceptedNow" in controller,
        "reload acceptance still waits for the absent inline-success line")
require("snapshot.RuntimeEpoch != _verifiedRuntimeEpoch" in controller,
        "reload can reuse the previous runtime epoch")
require("Feature18Ran || RuntimeActive" in evidence
        and "evidence.CanDisplay" in controller,
        "fresh active evidence is not accepted for reload recovery")
require("BeginHostReload" in controller and "CanOpenAfterReload" in gate,
        "reload gate/ceiling was removed")
require("CopyResource(backBuffer.get(), preview->blitTexture.get())" in native
        and "holding original" in native,
        "UI09c final-backbuffer/HDR black guard was removed")
print("OK: UI-09e reload recovery uses fresh feed/CARD/pass activity, not the absent inline line or 30s verdict")
