#!/usr/bin/env python3
"""UI-35 R6 B11: original comparison hold and portable user quality presets."""

from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
PLAY = APP / "Domains" / "Playback"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit(f"FAIL: {message}")


paths = {
    "model": PLAY / "ControlState" / "QualityPreset.cs",
    "store": PLAY / "QualityPresetStore.cs",
    "compare": PLAY / "PlaybackCompare.cs",
    "compare_ui": PLAY / "QuickControlPanel.Compare.cs",
    "presets_ui": PLAY / "QuickControlPanel.Presets.cs",
    "tests": ROOT / "tests" / "conf" / "QualityPresetTests.cs",
}
for name, path in paths.items():
    require(path.exists(), f"B11 file missing: {name}")

model = read(paths["model"])
store = read(paths["store"])
compare = read(paths["compare"])
compare_ui = read(paths["compare_ui"])
presets_ui = read(paths["presets_ui"])
tests = read(paths["tests"])
filters = read(PLAY / "QuickControlPanel.Filters.cs")
enhancement = read(PLAY / "QuickControlPanel.Enhancement.cs")
panel = read(PLAY / "PlayerControl.ControlPanel.cs")
qc = read(PLAY / "QuickControlPanel.xaml.cs")
hub = read(APP / "Domains" / "Interpolation" / "InterpolationHub.cs")
enh = read(PLAY / "PlaybackEnhancements.cs")
lang = read(APP / "Lexicon" / "Language" / "AppLang.cs")

# ---- Preset wire format: portable filter parameters only --------------------
for token in ("QualityPreset", "QualityPresetShader", "LibrarySchema", "ExportSchema",
              "SerializeLibrary", "ParseLibrary", "Export(", "ParseExport", "MaxPresets = 32",
              "MaxShaders = 64", "IsValidName", "SanitizeFileName"):
    require(token in model, f"quality preset model lacks {token}")
for allowed in ('"id"', '"name"', '"filter"', '"deband"', '"deinterlace"', '"shaders"',
                '"component"', '"preset"', '"file"', '"enabled"'):
    require(allowed in model, f"preset wire format lost {allowed}")
for rejected in ("Path.Combine", "File.Read", "File.Write", '\"password\"', '\"credential\"',
                 '\"access_token\"', "http://", "https://"):
    require(rejected.lower() not in model.lower(), f"portable preset model must not carry {rejected}")
require("format" in model.lower() or "FormatException" in model, "preset parser lacks rejection")
require("Encode" not in model and "base64" not in model.lower(), "preset export must stay plain JSON")

# ---- Independent user store, not mpv.conf -----------------------------------
for token in ("presets", "quality-presets.json", "AtomicFile.WriteAllText", "ResolveLocalData",
              "QualityPresetCodec.ParseLibrary", "QualityPresetCodec.Export"):
    require(token in store, f"preset store lacks {token}")
require("AppSetting" not in store and "MpvConf" not in store,
        "user presets must not live in AppSettings or mpv.conf")

# ---- Press-and-hold original comparison ------------------------------------
for token in ("TryBegin", "End()", "EndFile", "Forget", "TrySetFileOption", '"vf"', '"glsl-shaders"',
              '"deband"', '"deinterlace"', "PlaybackEnhancements.SendVsr", "PlaybackEnhancements.SendHdr",
              "InterpolationHub.SetFileEnabled(false)", "InterpolationHub.FileEnabledOverride",
              "Dlss5PreviewHub.ShowOriginal = true", "RestoreSession", "RestoreLocal",
              "IsNullOrWhiteSpace(Read(player, \"vf\"))"):
    require(token in compare, f"compare bypass lacks {token}")
require(compare.count("IsNullOrWhiteSpace") >= 2, "file-local restore must guard that nothing changed")
for token in ("PointerPressedEvent", "PointerReleasedEvent", "PointerCanceledEvent",
              "PointerCaptureLostEvent", "LostFocus", "KeyDown", "KeyUp", "WindowActivated",
              "WindowActivationState.Deactivated", "QuickCompareHold", "QuickCompareHolding",
              "ForgetCompareForFileChange"):
    require(token in compare_ui, f"compare button lacks {token}")
require("_controlPanelPanel?.ForgetCompareForFileChange()" in panel
        and panel.index("_controlPanelPanel?.ForgetCompareForFileChange()") < panel.index("_effects.EndFile", panel.index("internal void EndPanelFile")),
        "EndPanelFile must drop compare values before file effects settle")
require("EndCompare();" in qc and "ResetPresetPageState();" in qc
        and qc.count("EndCompare();") >= 1 and qc.count("ResetPresetPageState();") >= 1,
        "page teardown must release compare and preset UI state")
require("FileEnabledOverride => _fileEnabled" in hub and "internal static void SendVsr" in enh
        and "internal static void SendHdr" in enh,
        "compare needs the shared session-effect seams")

# ---- Preset UI: save/copy/rename/delete/export/apply ------------------------
for token in ("BuildQualityPresets", "SavePresetAsync", "CaptureLivePresetAsync", "ApplyPresetAsync",
              "CopySelectedPreset", "RenameSelectedPreset", "DeleteSelectedPreset",
              "ExportSelectedPresetAsync", "QuickPresetsTitle", "QuickPresetErrorName",
              "QuickPresetAppliedWithMissing", "QuickPresetConfirmDeleteFormat",
              "FileSavePicker", "QualityPresetStore.Export", "QualityPresetStore.Save",
              "QualityPresetStore.Load", "FilterLibrary.CollectAsync", "FilterLibrary.Match",
              "ShaderChainSnapshot.FromEntries", "TrySetFileOption(\"glsl-shaders\""):
    require(token in presets_ui, f"preset UI lacks {token}")
for automation_id in ("PlaybackPresetList", "PlaybackPresetName", "PlaybackPresetSave",
                      "PlaybackPresetCopy", "PlaybackPresetRename", "PlaybackPresetDelete",
                      "PlaybackPresetExport"):
    require(automation_id in presets_ui, f"preset UI lacks stable id {automation_id}")
for forbidden in ("ApplyMpv", "WriteManagedMpvConfig", "SendMpvCommand", "AppSetting."):
    require(forbidden not in presets_ui, f"preset apply must stay a current-file change: {forbidden}")
require("BuildQualityPresets(root)" in filters and "PanelCompareButton()" in filters,
        "filter page must host presets and the hold button")
require("PanelCompareButton()" in enhancement, "enhancement overview must host the hold button")
require("missing.Add" in presets_ui and "missing.Count > 0" in presets_ui
        and "QuickPresetAppliedWithMissing" in presets_ui
        and "FilterLibrary.Match" in presets_ui,
        "missing shader components must be reported explicitly")

# ---- Tests cover the model, export hygiene and limits -----------------------
for token in ("LibraryRoundTripsEveryCompatibleField", "ExportIsSanitizedAndRoundTrips",
              "MalformedOrUnknownLibrariesAreRejected", "MoreThanThePresetLimitIsRejected",
              "ShaderChainFromEntriesKeepsOrderAndDropsBlanks"):
    require(token in tests, f"preset tests lack {token}")

# ---- Localization: bilingual authored and English fallback restored ---------
keys = ("QuickCompareHold", "QuickCompareHoldHint", "QuickCompareHolding", "QuickPresetsTitle",
        "QuickPresetNone", "QuickPresetNamePlaceholder", "QuickPresetSave", "QuickPresetCopy",
        "QuickPresetRename", "QuickPresetDelete", "QuickPresetExport", "QuickPresetSaved",
        "QuickPresetDeleted", "QuickPresetErrorName", "QuickPresetErrorLimit",
        "QuickPresetErrorRead", "QuickPresetErrorStorage", "QuickPresetErrorSelect",
        "QuickPresetApplied", "QuickPresetAppliedWithMissing", "QuickPresetErrorApply",
        "QuickPresetConfirmDeleteFormat", "QuickPresetExported", "QuickPresetExportFailed")
for key in keys:
    require(f"public string {key} " in lang, f"AppLang lacks {key}")
    require(f"{key} = sampleDefaults.{key};" in lang, f"AppLang fallback restore lacks {key}")
for name in ("zh-CN.json", "en-US.json"):
    data = json.loads((APP / "Languages" / name).read_text(encoding="utf-8-sig"))
    for key in keys:
        require(isinstance(data.get(key), str) and data[key].strip(), f"{name} lacks {key}")

print("OK: UI-35 B11 hold-to-compare, portable quality presets, missing-component guard and export")
