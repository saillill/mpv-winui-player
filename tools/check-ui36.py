#!/usr/bin/env python3
"""UI-36 A11: localized script menu, opt-in editor tail, Menu management under Shortcuts & actions."""
import json, re, sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
APP = ROOT / "src/mpvw-app"
problems = []

def read(p): return p.read_text(encoding="utf-8-sig") if p.exists() else ""

loc = read(APP / "Domains/Menu/MpvMenu/MpvMenuLocalizer.cs")
mpv = read(APP / "Domains/Playback/MpvPlayerPage_MpvMenu.cs")
scenes = read(APP / "Domains/Playback/MpvPlayerPage_SceneMenu.cs")
setting = read(APP / "Domains/SettingsModel/AppSettings.SceneMenu.cs")
mgmt = read(APP / "Domains/Settings/Shell/MenuManagementControl.cs")
designs = read(APP / "Domains/Settings/Shell/SettingsShellDesigns.cs")
data = json.loads(read(APP / "Menus/menus.scenes.json"))

# 1. Script menu captions come from a stable dictionary, not English title comparisons.
if 'Title == "Ope&n"' in mpv or 'CheckMpvMenu' in mpv:
    problems.append("MpvPlayerPage_MpvMenu.cs still filters script entries by English titles")
for token in ("LocalizeTitle(entry.Title, language)", "IsOwnedDuplicate(entry.Command, appOwned)", "TrimTrailingSeparators"):
    if token not in mpv:
        problems.append(f"MpvPlayerPage_MpvMenu.cs missing {token}")
for phrase in ('["Play"] = "播放"', '["Pause"] = "暂停"', '["Seek 10 seconds forward"] = "快进 10 秒"', '["Pause"] = "暂停"'):
    if phrase not in loc:
        problems.append(f"MpvMenuLocalizer.cs missing built-in translation {phrase}")
for action in ("open-watch-history", "open-watch-later", "open-clipboard", "quit", "screenshot", "screenshot-no-sub"):
    if f'"{action}"' not in loc:
        problems.append(f"MpvMenuLocalizer.cs missing owned-command mapping for {action}")

# 2. Editor tail is behind the preference, with no leftover divider.
gate = "if (!AppContext.AppSetting.ShowSceneMenuEditEntry)"
if gate not in scenes:
    problems.append("SceneMenu editor tail is not gated on ShowSceneMenuEditEntry")
if "ShowSceneMenuEditEntry" not in setting or "GetValue(nameof(ShowSceneMenuEditEntry), false)" not in setting:
    problems.append("ShowSceneMenuEditEntry is not default-false")
for token in ("SceneMenuManagementGroup", "MenuManagementControl.Build()"):
    if token not in designs:
        problems.append(f"SettingsShellDesigns missing menu management group token {token}")
for action in ("SceneKind.PlayerView", "SceneKind.LibraryCard", "SceneKind.MusicPage", "SceneKind.Queue", "MenuType.Menubar"):
    if action not in mgmt:
        problems.append(f"MenuManagementControl missing editor opener {action}")
for ident in ("MenuManagementShowEditEntry", "MenuManagementEditPlayerView", "MenuManagementEditLibraryCard", "MenuManagementEditMusicPage", "MenuManagementEditQueue", "MenuManagementEditMenuBar"):
    if ident not in mgmt:
        problems.append(f"MenuManagementControl missing automation id {ident}")

# 3. Every bundled scene caption exists in both edited languages; script block still present.
zh = json.loads(read(APP / "Languages/zh-CN.json")); en = json.loads(read(APP / "Languages/en-US.json"))
for scene in data.get("scenes", []):
    def walk(items):
        for it in items:
            key = it.get("labelKey")
            if key and (not zh.get(key) or not en.get(key)):
                problems.append(f"scene {scene.get('id')}: labelKey {key} missing in zh-CN/en-US")
            walk(it.get("children", []))
    walk(scene.get("items", []))
pv = next(s for s in data["scenes"] if s["id"] == "playerView")
ids = {it.get("id") for it in pv["items"]}
for need in ("screenshot", "screenshot-no-sub"):
    if need not in ids: problems.append(f"playerView missing top-level {need}")
if not any(it.get("dynamic") == "mpv-menu" for it in pv["items"]):
    problems.append("playerView lost the mpv-menu dynamic block (unknown extensions would disappear)")

# 4. The bundled four-scene defaults cover the 09-menus groups and preserve
#    the existing copy / move operations. Exact top-level ids lock the agreed
#    order so a later edit cannot quietly drop a whole group.
expected_top = {
    "libraryCard": [
        "play", "add-to", "select", "media-info", "open-location",
        "copy-title", "copy-path", "open-album", "open-artist", "song-actions",
        "open-folder", "refresh-folder", "refresh-remote",
    ],
    "musicPage": [
        "play-pause", "list", "song-info", "lyrics", "album-cover",
        "audio-mini", "open-folder", "copy-title", "copy-path", "music-settings",
    ],
    "queue": [
        "play", "play-next", "add-list", "move", "remove",
        "open-location", "media-info", "copy-title", "copy-path",
    ],
    "playerView": [
        "play-pause", "open", "playback", "video", "audio", "subtitle",
        "screenshot", "screenshot-no-sub", "queue", "control-panel", "mpv",
        "window", "media-info", "more-tools", "settings", "quit",
    ],
}
scene_by_id = {scene.get("id"): scene for scene in data.get("scenes", [])}
for scene_id, expected in expected_top.items():
    scene = scene_by_id.get(scene_id)
    if not scene:
        continue
    actual = [it.get("id") for it in scene.get("items", []) if not it.get("separator")]
    if actual != expected:
        problems.append(f"{scene_id}: top-level defaults {actual!r} != {expected!r}")

def collect(scene, key):
    values = set()
    def walk(items):
        for item in items:
            if item.get(key):
                values.add(item[key])
            walk(item.get("children", []))
    walk(scene.get("items", []))
    return values

required_actions = {
    "libraryCard": {
        "library-play", "library-add-to-queue", "library-select",
        "library-media-info", "library-open-location", "library-open-album",
        "library-open-artist", "library-open-folder", "library-refresh-folder",
        "library-refresh-remote",
    },
    "musicPage": {
        "song-play-pause", "song-show-queue", "song-edit-info", "song-search-lyrics",
        "song-search-info", "song-audio-mini", "song-open-folder",
        "song-copy-title", "song-copy-path", "song-music-settings",
    },
    "queue": {
        "queue-play", "queue-play-next", "queue-move-top", "queue-move-up",
        "queue-move-down", "queue-move-bottom", "queue-remove",
        "queue-open-location", "queue-media-info", "queue-copy-title",
        "queue-copy-path",
    },
    "playerView": {
        "open", "screenshot", "screenshot-no-sub", "playlist", "control-panel",
        "fullscreen", "fullwindow", "ontop", "picture-in-picture",
        "player-media-info", "conf-edit", "options", "quit",
    },
}
for scene_id, need in required_actions.items():
    scene = scene_by_id.get(scene_id)
    if not scene:
        continue
    have = collect(scene, "action")
    missing = need - have
    if missing:
        problems.append(f"{scene_id}: missing default action(s) {sorted(missing)}")

required_blocks = {
    "playerView": {
        "mpv-menu", "player-speed", "player-chapters", "player-repeat-mode",
        "player-ab-loop", "player-video-tracks", "player-audio-tracks",
        "player-subtitle-tracks", "player-aspect", "player-rotate",
    },
    "libraryCard": {"playlist-destinations"},
    "musicPage": {"playlist-destinations"},
    "queue": {"playlist-destinations"},
}
for scene_id, need in required_blocks.items():
    scene = scene_by_id.get(scene_id)
    if not scene:
        continue
    missing = need - collect(scene, "dynamic")
    if missing:
        problems.append(f"{scene_id}: missing dynamic block(s) {sorted(missing)}")

# The music page's top play/pause item must dispatch through the song action,
# not a raw command that bypasses the shared action table.
music_top = (scene_by_id.get("musicPage") or {}).get("items", [])
music_play = next((it for it in music_top if it.get("id") == "play-pause"), {})
if music_play.get("action") != "song-play-pause" or music_play.get("mpvCommand"):
    problems.append("musicPage play-pause must use the song-play-pause action")
player_top = (scene_by_id.get("playerView") or {}).get("items", [])
player_play = next((it for it in player_top if it.get("id") == "play-pause"), {})
if player_play.get("mpvCommand") != "cycle pause":
    problems.append("playerView play-pause must keep the cycle pause command")

# The player-view control panel entry means the quick-control popup, not the
# auto-hide playback bar. Library state must key on the stable action id.
actions_src = read(APP / "Domains/Playback/MpvPlayerPage_SceneActions.cs")
blocks_src = read(APP / "Domains/Playback/MpvPlayerPage_SceneBlocks.cs")
cards_src = read(APP / "Domains/Playback/MpvPlayerPage.Library.Cards.cs")
if 'case "control-panel":' not in actions_src or "ToggleQuickPanel()" not in actions_src:
    problems.append("control-panel scene action does not open the quick-control panel")
if "ToggleControlPanel()" in actions_src:
    problems.append("scene actions still toggle the auto-hide playback bar")
if "switch (node.Action)" not in cards_src:
    problems.append("CardSceneState is not keyed by the stable action id")
for token in ("PlayerControl.IsAudioOnly", "SceneMenuNoActiveMedia"):
    if token not in blocks_src:
        problems.append(f"scene state blocks missing {token}")
if "SceneMenuMissingFile" not in cards_src:
    problems.append("library card state missing SceneMenuMissingFile")

if problems:
    print("FAIL: UI-36 A11 menu localization/editor-tail/settings-entry contract")
    for p in problems: print("  -", p)
    sys.exit(1)
print("OK: UI-36 A11 localized script captions, stable duplicate rules, default-off edit tail and Menu management under Shortcuts & actions")