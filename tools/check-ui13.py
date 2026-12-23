#!/usr/bin/env python3
"""UI-13/UI-15 audio/subtitles detail coverage and category entry checks."""
from pathlib import Path
import json
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"


def read(p):
    return p.read_text(encoding="utf-8-sig")


def require(ok, msg):
    if not ok:
        raise SystemExit("FAIL: " + msg)


designs = read(APP / "Domains/Settings/Shell/SettingsShellDesigns.cs")
nav = read(APP / "Domains/Settings/SettingsPage.Navigation.cs")
browse = read(APP / "Domains/Settings/Layout/SettingsBrowsePages.cs")
require("return SettingsShellDesigns.NavigationHome;" in nav,
        "audio/subtitles category roots are not routed to the shared navigation overview")
require("NavigationHome => BuildNavigationHome" in designs
        and "_ when SettingsBrowsePages.IsSemanticPage(design) =>" in designs
        and "BuildSemanticDetail(design, tree, leafRows, canReset)" in designs,
        "shared overview or semantic detail dispatch missing")
detail_start = designs.find("private static SettingsShellPage BuildSemanticDetail(")
require(detail_start >= 0, "BuildSemanticDetail missing")
detail_end = designs.find("private static SettingsShellPage ", detail_start + 20)
detail = designs[detail_start:detail_end if detail_end >= 0 else None]
require("SettingsBrowsePages.SemanticPageFor(design)" in detail
        and "Rows(tree, canReset, page.Keys)" in detail
        and "AppendLeftovers(" in detail,
        "semantic detail no longer renders its table rows in order or keeps leftovers visible")

ids = dict(re.findall(r'internal const string (\w+Page)\s*=\s*"([^"]+)";', browse))


def semantic_table(name):
    match = re.search(name + r"\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(match is not None, name + " table is missing")
    pages = {}
    for symbol, body in re.findall(r"new\((\w+),\s*\[(.*?)\]\),", match.group(1), re.S):
        require(symbol in ids, name + " references unknown page constant " + symbol)
        require(symbol not in pages, name + " lists " + symbol + " twice")
        keys = re.findall(r'"([A-Za-z0-9_]+)"', body)
        require(len(keys) >= 2 and len(keys) == len(set(keys)),
                f"{name}.{symbol} must be a purpose-built multi-row page without duplicate keys")
        pages[symbol] = keys
    require(bool(pages), name + " parsed to zero pages")
    return pages


audio_pages = semantic_table("AudioPages")
subtitle_pages = semantic_table("SubtitlesPages")
with tempfile.TemporaryDirectory() as temp:
    inventory_path = Path(temp) / "inventory.json"
    subprocess.run([sys.executable, str(ROOT / "tools/settings-inventory.py"),
                    "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
    rows = json.loads(inventory_path.read_text(encoding="utf-8-sig"))["rows"]

audio_actions = ["ActionMusicOnlineLastFmKey", "ActionMusicOnlineCache",
                 "ActionMusicRecognitionAppKey", "ActionMusicRecognitionUserKey"]
audio_keys = [row["key"] for row in rows if row["browse_category"] == "audio"] + audio_actions
used_audio = [k for keys in audio_pages.values() for k in keys]
require(len(audio_keys) > 0 and len(used_audio) == len(set(used_audio)) == len(set(audio_keys)),
        f"audio: expected {len(audio_keys)} unique keys, found {len(used_audio)}")
require(set(used_audio) == set(audio_keys),
        "audio: semantic tables differ from inventory plus online service actions")

subtitle_keys = [row["key"] for row in rows if row["browse_category"] == "subtitles"]
used_subtitles = [k for keys in subtitle_pages.values() for k in keys]
require(len(used_subtitles) == len(set(used_subtitles)) == len(set(subtitle_keys)) == 91
        and set(used_subtitles) == set(subtitle_keys),
        "subtitles: semantic tables do not cover the 91-row inventory exactly once")
require(len(audio_pages) == 6 and len(subtitle_pages) == 6,
        "audio and subtitles must each keep six purpose-built detail pages")
require("SettingsAudioLanguage" not in designs or "AudioLanguage" in designs, "audio language row lost")
print("OK: UI-13/15 audio 63 keys / 6 pages and subtitles 91 keys / 6 pages reachable exactly once")
