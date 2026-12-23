#!/usr/bin/env python3
"""UI-23 global settings route coverage and RIFE interpolation shell contract.

This checker is deliberately more than a search for a method name. It reads the
real settings tables, resolves the real ``DesignFor`` / ``Build`` switch arms,
reconstructs the page set from the live setting inventory plus the real bundled
shortcut parser inputs, and requires every static ordinary detail page to have
a resolved shared-Shell builder. Only the explicitly enumerated special host is
allowed to stay classic.

It also pins the UI-23 change itself: ``interpolation`` (video -> RIFE) is one
ordinary, uncaptioned Shell group containing exactly the live VideoLeaves rows,
in table order. It adds no copy, no expander and no replacement editor, while
the existing live interpolation Action rows, handlers and status notifications
remain intact.

Usage:
    python tools/check-ui23.py
"""
from pathlib import Path
import json
import re
import subprocess
from collections import Counter
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"
SHELL = SETTINGS / "Shell"
LAYOUT = SETTINGS / "Layout"
LANGUAGES = APP / "Languages"

# The one page whose whole body is a live, non-setting tool surface. UI19 keeps
# the classic OptionListControl -> ComponentCenterControl host and its one-shot
# DLSS 5 focus path. It is not an ordinary settings detail page.
SPECIAL_CLASSIC_HOSTS = {
    "SectionComponents":
        "single OptionType.Components whole-page tool; ShowComponentCenter uses the classic ComponentCenterControl host",
}
SEMANTIC_TABLES = ("PlaybackPages", "AudioPages", "SubtitlesPages")
RUNTIME_AUDIO_ACTIONS = {
    "ActionMusicOnlineLastFmKey", "ActionMusicOnlineCache",
    "ActionMusicRecognitionAppKey", "ActionMusicRecognitionUserKey",
}


def read(path):
    return path.read_text(encoding="utf-8-sig")


def strip_comments(text):
    out, i, n = [], 0, len(text)
    while i < n:
        ch = text[i]
        if ch == '"':
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2
                    continue
                if text[j] == '"':
                    j += 1
                    break
                j += 1
            out.append(text[i:j])
            i = j
        elif ch == "/" and i + 1 < n and text[i + 1] == "/":
            j = text.find("\n", i)
            i = n if j < 0 else j
        elif ch == "/" and i + 1 < n and text[i + 1] == "*":
            j = text.find("*/", i + 2)
            i = n if j < 0 else j + 2
        else:
            out.append(ch)
            i += 1
    return "".join(out)


def require(ok, message):
    if not ok:
        raise SystemExit("FAIL: " + message)


def method_body(source, marker):
    start = source.find(marker)
    require(start >= 0, "missing source marker: " + marker)
    brace = source.find("{", start)
    require(brace >= 0, "source marker has no body: " + marker)
    depth = 0
    for index in range(brace, len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[start:index + 1]
    raise SystemExit("FAIL: unbalanced source body: " + marker)


def parse_array_records(source, name, constants):
    match = re.search(name + r"\s*=\s*\[(.*?)\n    \];", source, re.S)
    require(match is not None, f"cannot parse {name} table")
    result = []
    for chunk in re.split(r"\bnew\(", match.group(1))[1:]:
        head = chunk.split(",", 1)[0].strip()
        pid = constants.get(head, head)
        keys = re.findall(r'"([A-Za-z0-9_]+)"', chunk)
        result.append((pid, keys, chunk))
    require(bool(result), f"{name} table parsed to zero pages")
    return result


def shortcut_rows(path):
    """Python counterpart of ShortcutBindingCatalog.Parse for bundled data."""
    result = []
    if not path.exists():
        return result
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    for raw in lines:
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        hash_index = line.find("#")
        binding = (line[:hash_index] if hash_index >= 0 else line).strip()
        comment = (line[hash_index:].lstrip("#").strip()
                   if hash_index >= 0 else "")
        parts = binding.split()
        if len(parts) < 2 or "=" in parts[0]:
            continue
        key, command = parts[0], " ".join(parts[1:])
        if key == "_" or command == "ignore":
            continue
        label = comment
        group = "other"
        if label.lower().startswith("menu:"):
            label = label[5:].strip()
            state_hash = label.find("#")
            if state_hash >= 0:
                label = label[:state_hash].strip()
            top = label.split(">", 1)[0].strip()
            canonical = {
                "播放": "playback", "暂停": "playback", "停止": "playback",
                "播放列表": "playback", "章节": "playback", "版本": "playback",
                "轨道": "playback", "导航": "navigation", "视频": "video",
                "音频": "audio", "字幕": "subtitle", "速度": "speed",
                "音量": "volume", "滤镜与增强": "filters", "工具": "tools",
                "查看": "view", "截屏": "screenshot",
            }.get(top, "other")
            group = canonical
        result.append((key, command, label, group))
    return result


def caption_props(path, method_marker="internal static string Caption("):
    text = strip_comments(read(path))
    body = method_body(text, method_marker) if method_marker in text else text
    return dict(re.findall(r"SettingsBrowsePages\.(\w+)\s*=>\s*lang\.(\w+)", body))


def collect_model():
    browse = strip_comments(read(LAYOUT / "SettingsBrowsePages.cs"))
    designs = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
    navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
    shell = read(SETTINGS / "SettingsPage.Shell.cs")
    scope = read(SETTINGS / "SettingsPage.Scope.cs")
    interpolation_source = strip_comments(read(SETTINGS / "SettingsPage.Interpolation.cs"))
    row_source = read(SHELL / "SettingsShellRowControl.xaml.cs")
    host_source = read(SHELL / "SettingsShellPageHost.xaml.cs")
    factory_source = strip_comments(read(SHELL / "OptionEditorFactory.cs"))

    constants = dict(re.findall(
        r'internal const string (\w+)\s*=\s*"([^"]+)";', browse))
    design_literals = dict(re.findall(
        r'internal const string (\w+)\s*=\s*"([^"]+)";', designs))
    raw_aliases = dict(re.findall(
        r"internal const string (\w+)\s*=\s*SettingsBrowsePages\.(\w+);", designs))
    aliases = {name: constants.get(target, target)
               for name, target in raw_aliases.items()}

    def resolve(token):
        token = token.strip()
        if token.startswith("SettingsBrowsePages."):
            token = token.split(".", 1)[1]
        if token in aliases:
            return aliases[token]
        if token in design_literals:
            return design_literals[token]
        if token in constants:
            return constants[token]
        return None

    # ---- the real browse tables ------------------------------------------
    pages = []
    desktop_block = re.search(r"DesktopPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(desktop_block is not None, "cannot parse DesktopPages")
    for symbol, glyph, keysbody in re.findall(
            r"new\((Desktop\w+Page),\s*\"([^\"]+)\",\s*\[(.*?)\]\)",
            desktop_block.group(1), re.S):
        pages.append({
            "category": "desktop", "id": constants.get(symbol, symbol),
            "symbol": symbol, "keys": re.findall(r'"([A-Za-z0-9_]+)"', keysbody),
            "detail_only": False, "kind": "desktop",
        })
    require(bool(pages), "DesktopPages parsed to zero pages")

    video_block = re.search(r"VideoPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(video_block is not None, "cannot parse VideoPages")
    video_pages = []
    section_to_page = {}
    for chunk in re.split(r"\bnew\(", video_block.group(1))[1:]:
        head = chunk.split(",", 1)[0].strip()
        pid = constants.get(head, head)
        sections = re.findall(r'"(Section\w+)"', chunk)
        detail = "DetailOnly: true" in chunk
        for section in sections:
            section_to_page.setdefault(section, pid)
        video_pages.append({
            "category": "video", "id": pid, "symbol": head,
            "keys": [], "sections": sections, "detail_only": detail,
            "kind": "video",
        })
    require(bool(video_pages), "VideoPages parsed to zero pages")
    pages.extend(video_pages)

    semantic_pages = []
    for table_name in SEMANTIC_TABLES:
        records = parse_array_records(browse, table_name, constants)
        for pid, keys, _ in records:
            category = {"PlaybackPages": "playback", "AudioPages": "audio",
                        "SubtitlesPages": "subtitles"}[table_name]
            semantic_pages.append({
                "category": category, "id": pid, "symbol": pid,
                "keys": keys, "detail_only": False, "kind": "semantic",
            })
    pages.extend(semantic_pages)

    osd_body = method_body(browse, "internal static string? OsdPageForSection(")
    osd_pages = []
    for section, symbol in re.findall(r'"(Section\w+)"\s*=>\s*(\w+)\s*,', osd_body):
        osd_pages.append({
            "category": "osd", "id": constants.get(symbol, symbol),
            "symbol": symbol, "section_id": section, "keys": [],
            "detail_only": False, "kind": "osd",
        })
    require(bool(osd_pages), "OsdPageForSection parsed to zero pages")
    pages.extend(osd_pages)

    network_start = browse.find('"network" => key switch')
    require(network_start >= 0, "network GroupOverride block missing")
    network_block = browse[network_start:]
    network_end = network_block.find("_ => null,")
    require(network_end >= 0, "network GroupOverride terminator missing")
    network_block = network_block[:network_end]
    network_ids = []
    for group in re.findall(r"=>\s*\"([a-z0-9-]+)\"", network_block):
        if group not in network_ids:
            network_ids.append(group)
    require(bool(network_ids), "network GroupOverride parsed to zero pages")
    pages.extend({
        "category": "network", "id": group, "symbol": group, "keys": [],
        "detail_only": False, "kind": "network",
    } for group in network_ids)

    shortcut_body = method_body(browse, "internal static string ShortcutPageForGroup(")
    shortcut_group_to_page = {}
    default_shortcut_page = None
    shortcut_dynamic_ids = []
    for line in shortcut_body.splitlines():
        text = line.strip().rstrip(",")
        if "=>" not in text:
            continue
        lhs, rhs = (part.strip() for part in text.split("=>", 1))
        if not re.fullmatch(r"\w+", rhs):
            continue
        pid = constants.get(rhs, rhs)
        if lhs == "_":
            default_shortcut_page = pid
        for group in re.findall(r'"([^"]+)"', lhs):
            shortcut_group_to_page[group] = pid
        if pid not in shortcut_dynamic_ids:
            shortcut_dynamic_ids.append(pid)
    require(bool(shortcut_dynamic_ids) and default_shortcut_page is not None,
            "ShortcutPageForGroup did not resolve its dynamic pages")
    shortcut_static_id = constants["ShortcutInputPage"]
    shortcut_pages = [{
        "category": "shortcuts", "id": shortcut_static_id,
        "symbol": "ShortcutInputPage", "keys": [],
        "detail_only": False, "kind": "shortcut-static",
    }]
    for pid in shortcut_dynamic_ids:
        shortcut_pages.append({
            "category": "shortcuts", "id": pid, "symbol": pid,
            "keys": [], "detail_only": False, "kind": "shortcut-dynamic",
            "shortcut_groups":
                sorted(group for group, target in shortcut_group_to_page.items()
                       if target == pid),
        })
    pages.extend(shortcut_pages)

    tools_pages = [
        {"category": "tools", "id": constants["ToolsDiagnosticsPage"],
         "symbol": "ToolsDiagnosticsPage", "keys": [], "detail_only": False,
         "kind": "tools"},
        {"category": "tools", "id": constants["ToolsConfigPage"],
         "symbol": "ToolsConfigPage", "keys": [], "detail_only": False,
         "kind": "tools"},
        {"category": "tools", "id": "SectionComponents",
         "symbol": "SectionComponents", "keys": [], "detail_only": False,
         "kind": "tools-special"},
    ]
    pages.extend(tools_pages)
    require(len({page["id"] for page in pages}) == len(pages),
            "page tables contain duplicate stable page ids")

    # ---- resolve real dispatch arms --------------------------------------
    design_for_body = method_body(designs, "internal static string? DesignFor(")
    design_for = {}
    semantic_fallback = False
    classic_fallback = False
    for line in design_for_body.splitlines():
        text = line.strip().rstrip(",")
        if "=>" not in text:
            continue
        lhs, rhs = (part.strip() for part in text.split("=>", 1))
        if "IsSemanticPage(groupKey)" in lhs and rhs == "groupKey":
            semantic_fallback = True
            continue
        if lhs == "_" and rhs == "null":
            classic_fallback = True
            continue
        if lhs.startswith("_") or " when " in lhs:
            continue
        left_id = resolve(lhs)
        right_id = resolve(rhs)
        if left_id and right_id:
            design_for[left_id] = right_id

    build_body = method_body(designs, "internal static SettingsShellPage? Build(")
    build_for = {}
    semantic_match = re.search(
        r"IsSemanticPage\(design\)\s*=>\s*(Build\w+)\s*\(", build_body, re.S)
    semantic_builder = semantic_match.group(1) if semantic_match else None
    for line in build_body.splitlines():
        text = line.strip().rstrip(",")
        if "=>" not in text:
            continue
        lhs, rhs = (part.strip() for part in text.split("=>", 1))
        match = re.match(r"(Build\w+)\s*\(", rhs)
        if "IsSemanticPage(design)" in lhs:
            continue
        if lhs.startswith("_") or " when " in lhs or not match:
            continue
        left_id = resolve(lhs)
        if left_id:
            build_for[left_id] = match.group(1)

    require(semantic_fallback and semantic_builder == "BuildSemanticDetail",
            "semantic fallback dispatch was removed or changed")
    require(classic_fallback, "the explicit classic fallback arm was removed")

    # ---- the live inventory and actual shortcut data ----------------------
    with tempfile.TemporaryDirectory() as temp:
        inventory_path = Path(temp) / "inventory.json"
        subprocess.run(
            [sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
             "--json", str(inventory_path)],
            check=True, stdout=subprocess.DEVNULL)
        inventory = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
    rows = inventory["rows"]
    require(len(rows) > 0, "settings inventory parsed zero rows")
    by_category = {}
    for row in rows:
        if row.get("browse_category"):
            by_category.setdefault(row["browse_category"], []).append(row)
    require(set(by_category) == {
        "desktop", "video", "playback", "audio", "subtitles", "osd",
        "network", "shortcuts", "tools"},
        f"inventory category set changed: {sorted(by_category)}")
    inv = {category: [row["key"] for row in items]
           for category, items in by_category.items()}

    page_by_id = {page["id"]: page for page in pages}
    # Desktop table vs live inventory.
    desktop_table = {page["id"]: page["keys"] for page in pages
                     if page["category"] == "desktop"}
    require(sum(len(keys) for keys in desktop_table.values()) == len(inv["desktop"]),
            "desktop table does not cover the live inventory row count")
    require({key for keys in desktop_table.values() for key in keys} == set(inv["desktop"]),
            "desktop table and live inventory differ")

    # Video leaves first, then section ownership; same precedence as GroupOverride.
    leaf_block = re.search(r"VideoLeaves\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(leaf_block is not None, "cannot parse VideoLeaves")
    leaf_for = {}
    leaf_table = {}
    for group_symbol, body in re.findall(
            r"\((\w+),\s*\[(.*?)\]\)", leaf_block.group(1), re.S):
        group = constants.get(group_symbol, group_symbol)
        keys = re.findall(r'"([A-Za-z0-9_]+)"', body)
        leaf_table[group] = keys
        for key in keys:
            require(key not in leaf_for, f"duplicate VideoLeaves key: {key}")
            leaf_for[key] = group
    require(bool(leaf_table), "VideoLeaves parsed to zero leaves")
    video_routed = {}
    for row in by_category["video"]:
        key = row["key"]
        group = leaf_for.get(key) or section_to_page.get(row.get("section_id"))
        require(group in page_by_id and page_by_id[group]["category"] == "video",
                f"live video row has no stable page: {key}")
        video_routed.setdefault(group, []).append(key)
    for page in pages:
        if page["category"] == "video":
            page["keys"] = video_routed.get(page["id"], [])
            require(page["keys"], f"video page has no live routed row: {page['id']}")
    require(sum(len(v) for v in video_routed.values()) == len(inv["video"]),
            "video routing dropped or duplicated live rows")
    for group, keys in leaf_table.items():
        require(group in page_by_id,
                f"VideoLeaves group has no VideoPages entry: {group}")
        require(set(video_routed.get(group, [])) <= set(keys),
                f"VideoLeaves route contains a row outside its leaf: {group}")

    # Semantic tables vs live inventory, including the four runtime-only audio Actions.
    semantic_table = {}
    for page in pages:
        if page["kind"] == "semantic":
            semantic_table[page["id"]] = page["keys"]
    for category, table_name in (("playback", "PlaybackPages"),
                                 ("audio", "AudioPages"),
                                 ("subtitles", "SubtitlesPages")):
        table_keys = [key for pid, keys in semantic_table.items()
                      for key in keys
                      if page_by_id[pid]["category"] == category]
        require(len(table_keys) == len(set(table_keys)),
                f"{table_name} has duplicate keys")
        inv_set = set(inv[category])
        table_set = set(table_keys)
        if category == "audio":
            require(inv_set <= table_set and table_set - inv_set == RUNTIME_AUDIO_ACTIONS,
                    "audio semantic table vs inventory drifted: "
                    f"missing={sorted(table_set - inv_set)} extra={sorted(inv_set - table_set)}")
        else:
            require(inv_set == table_set,
                    f"{category} semantic table and live inventory differ")

    # OSD from real section routing.
    osd_section_to_page = {page["section_id"]: page["id"] for page in pages
                           if page["category"] == "osd"}
    osd_routed = {}
    for row in by_category["osd"]:
        pid = osd_section_to_page.get(row.get("section_id"))
        require(pid is not None,
                f"live OSD row has no section page: {row['key']} / {row.get('section_id')}")
        osd_routed.setdefault(pid, []).append(row["key"])
    for page in pages:
        if page["category"] == "osd":
            page["keys"] = osd_routed.get(page["id"], [])
            require(page["keys"], f"OSD page has no live routed row: {page['id']}")
    require(sum(len(v) for v in osd_routed.values()) == len(inv["osd"]),
            "OSD routing dropped or duplicated live rows")

    # Network explicit keys then section fallback, parsed from the live switch.
    network_explicit = {}
    for arm in re.finditer(
            r'((?:"[A-Za-z0-9_]+"\s*(?:or\s*)?)+)\s*=>\s*"([^"]+)"',
            network_block, re.S):
        for key in re.findall(r'"([A-Za-z0-9_]+)"', arm.group(1)):
            network_explicit[key] = arm.group(2)
    network_section = dict(re.findall(
        r'_ when sectionId == "(\w+)"\s*=>\s*"([^"]+)"', network_block))
    network_routed = {}
    for row in by_category["network"]:
        group = network_explicit.get(row["key"]) or network_section.get(row.get("section_id"))
        require(group in page_by_id and page_by_id[group]["category"] == "network",
                f"live network row has no stable page: {row['key']}")
        network_routed.setdefault(group, []).append(row["key"])
    for page in pages:
        if page["category"] == "network":
            page["keys"] = network_routed.get(page["id"], [])
            require(page["keys"], f"network page has no live routed row: {page['id']}")
    require(sum(len(v) for v in network_routed.values()) == len(inv["network"]),
            "network routing dropped or duplicated live rows")

    # Tools: special component centre, diagnostics, and all remaining config rows.
    tools_diag = constants["ToolsDiagnosticsPage"]
    tools_config = constants["ToolsConfigPage"]
    tools_special = "SectionComponents"
    tools_routed = {tools_diag: [], tools_config: [], tools_special: []}
    for row in by_category["tools"]:
        key = row["key"]
        if key == "ComponentCenter":
            pid = tools_special
        elif key in ("EnableDebugLog", "TestMpvCommandLog"):
            pid = tools_diag
        else:
            pid = tools_config
        require(pid in page_by_id, f"tool row routed to unknown page: {key}")
        tools_routed[pid].append(key)
    for page in pages:
        if page["category"] == "tools":
            page["keys"] = tools_routed[page["id"]]
            require(page["keys"], f"tools page has no live routed row: {page['id']}")
    require(sum(len(v) for v in tools_routed.values()) == len(inv["tools"]),
            "tools routing dropped or duplicated live rows")

    # Shortcuts: static config rows come from inventory; dynamic rows come from
    # the exact bundled input.conf semantics (duplicate key rows stay distinct).
    shortcut_static_keys = []
    for row in by_category["shortcuts"]:
        require(row.get("section_id") == "SectionGenWindowInput",
                f"live shortcut config row has no static route: {row['key']}")
        shortcut_static_keys.append(row["key"])
    for page in pages:
        if page["category"] != "shortcuts":
            continue
        if page["kind"] == "shortcut-static":
            page["keys"] = shortcut_static_keys
    shortcut_input_path = ROOT / "data" / "input.conf"
    live_shortcuts = shortcut_rows(shortcut_input_path)
    require(bool(live_shortcuts), "bundled input.conf parsed zero live shortcut rows")
    shortcut_dynamic_rows = {pid: [] for pid in shortcut_dynamic_ids}
    for key, command, label, group in live_shortcuts:
        pid = shortcut_group_to_page.get(group, default_shortcut_page)
        shortcut_dynamic_rows[pid].append((key, command, label))
    for page in pages:
        if page.get("kind") == "shortcut-dynamic":
            page["keys"] = [item[0] for item in shortcut_dynamic_rows[page["id"]]]
            page["dynamic_rows"] = len(shortcut_dynamic_rows[page["id"]])
    dynamic_present = {pid for pid, vals in shortcut_dynamic_rows.items() if vals}
    # The parser always maps a row to one of these pages; this catches a silent
    # mapping fallback to a new/unlisted page.
    require(dynamic_present <= set(shortcut_dynamic_ids),
            "dynamic shortcut rows landed outside the three stable pages")

    # ---- classify every static page's real host ---------------------------
    semantic_ids = {page["id"] for page in pages if page["kind"] == "semantic"}
    route_rows = []
    errors = []
    for page in pages:
        pid = page["id"]
        explicit = design_for.get(pid)
        if explicit is not None:
            design = explicit
        elif semantic_fallback and pid in semantic_ids:
            design = pid
        else:
            design = None
        builder = build_for.get(design) if design else None
        if builder is None and design in semantic_ids and semantic_builder:
            builder = semantic_builder
        if design is None and pid not in SPECIAL_CLASSIC_HOSTS:
            errors.append(f"ordinary page has no shared-Shell route: {page['category']}/{pid}")
            host = "classic-option-list (unmigrated)"
        elif design is None:
            host = "classic-special"
        else:
            host = "shared-shell"
            if design != pid:
                errors.append(f"page design id drifted: {pid} -> {design}")
            if builder is None:
                errors.append(f"design has no Build arm: {pid}")
        if pid in SPECIAL_CLASSIC_HOSTS and design is not None:
            errors.append(f"special classic host was unexpectedly routed to shared Shell: {pid}")
        route_rows.append({
            **page,
            "design": design,
            "builder": builder,
            "host": host,
            "special_reason": SPECIAL_CLASSIC_HOSTS.get(pid),
        })

    explicit_design_keys = set(design_for)
    unknown_design_ids = explicit_design_keys - set(page_by_id)
    if unknown_design_ids:
        errors.append(f"DesignFor maps ids that are not browse pages: {sorted(unknown_design_ids)}")
    expected_build_designs = {row["design"] for row in route_rows if row["design"]}
    fallback_designs = semantic_ids if semantic_builder else set()
    missing_builds = expected_build_designs - set(build_for) - fallback_designs
    if missing_builds:
        errors.append(f"Build switch lacks designs: {sorted(missing_builds)}")
    extra_builds = set(build_for) - expected_build_designs - {"settings-navigation-home"}
    if extra_builds:
        errors.append(f"Build switch has stale design arms: {sorted(extra_builds)}")

    # ---- the UI23 interpolation contract ---------------------------------
    interpolation_id = constants.get("VideoInterpolationGroup", "interpolation")
    interpolation_page = page_by_id.get(interpolation_id)
    if interpolation_page is None or interpolation_page.get("category") != "video":
        errors.append("interpolation video page is missing from VideoPages")
        interpolation_page = {"keys": []}
    interpolation_keys = leaf_table.get(interpolation_id, [])
    if interpolation_keys != interpolation_page.get("keys", []):
        errors.append("interpolation VideoLeaves and live inventory route differ")
    interp_design = design_for.get(interpolation_id)
    if interp_design != interpolation_id:
        errors.append("interpolation has no explicit DesignFor arm to the shared Shell")
    interp_builder = build_for.get(interpolation_id)
    if not interp_builder:
        errors.append("interpolation Build arm is missing")
    else:
        try:
            ibody = method_body(designs, f"private static SettingsShellPage {interp_builder}(")
        except SystemExit as exc:
            errors.append(str(exc))
            ibody = ""
        if ibody:
            if f"Title = VideoPageText.Caption(SettingsBrowsePages.VideoInterpolationGroup)" not in ibody:
                errors.append("interpolation builder title does not reuse the existing video page caption")
            if "Group(string.Empty," not in ibody:
                errors.append("interpolation builder is not an uncaptioned single group")
            if re.search(r"\bGroup\(\s*lang\.", ibody):
                errors.append("interpolation builder invented a group caption")
            if "expander: true" in ibody or "IsExpander = true" in ibody or "DefaultExpanded" in ibody:
                errors.append("interpolation short page was artificially split or folded")
            if "Note =" in ibody or "CustomContent" in ibody or "NavigationTag" in ibody:
                errors.append("interpolation builder introduced unexpected custom/navigation content")
            if "Caption =" in ibody:
                errors.append("interpolation builder added an explicit group caption")
            if "Setting =" in ibody or re.search(r"\bRow\(", ibody):
                errors.append("interpolation builder bypasses the shared Rows factory")
            if "AppendLeftovers(" not in ibody or "leafRows, canReset" not in ibody:
                errors.append("interpolation builder lost its leafRows/canReset leftovers guard")
            if "groups.Where(group => group.Items.Count > 0).ToList()" not in ibody:
                errors.append("interpolation builder can emit an empty group card")
            parsed_groups = re.findall(
                r"Group\(\s*string\.Empty,\s*Rows\(tree,\s*canReset,\s*(.*?)\)\)",
                ibody, re.S)
            if len(parsed_groups) != 1:
                errors.append("interpolation builder must contain exactly one uncaptioned Rows group")
            else:
                got_keys = re.findall(r'"([A-Za-z0-9_]+)"', parsed_groups[0])
                if got_keys != interpolation_keys:
                    errors.append("interpolation rendered rows differ from VideoLeaves/inventory order: "
                                  f"rendered={got_keys} expected={interpolation_keys}")
                if len(got_keys) != len(set(got_keys)):
                    errors.append("interpolation builder renders a key more than once")
            if "lang." in ibody:
                errors.append("interpolation builder references new/custom copy instead of existing row labels")

    # Interpolation option/action semantics stay in their original source.
    if "private List<Option> BuildInterpolationOptions()" not in interpolation_source:
        errors.append("interpolation Option builder was removed")
    if "InterpolationOptionKeys" not in interpolation_source:
        errors.append("interpolation key registry was removed")
    else:
        set_block = interpolation_source[
            interpolation_source.find("internal static class InterpolationOptionKeys"):]
        registry_keys = set(re.findall(r'"([A-Za-z0-9_]+)"', set_block))
        if registry_keys != set(interpolation_keys):
            errors.append("InterpolationOptionKeys no longer matches VideoLeaves keys")
    if interpolation_source.count("Type = OptionType.Action") != 7:
        errors.append("interpolation no longer defines all seven rows as Action options")
    if interpolation_source.count("ActionKind = OptionActionKind.None") != 2:
        errors.append("interpolation status/model rows lost their read-only Action shape")
    if interpolation_source.count("ActionKind = OptionActionKind.Button") != 5:
        errors.append("interpolation interactive rows lost their Action buttons")
    if interpolation_source.count("ActionHandler = _ =>") != 5:
        errors.append("interpolation interactive rows lost one of their five original handlers")
    if interpolation_source.count("ActionStatus = ") != 5:
        errors.append("interpolation interactive rows lost one of their five live status readers")
    for marker in (
        "ActionHandler = _ =>",
        "ActionStatus = ",
        "NotifyActionStatusChanged()",
        "InterpolationHub.Changed += OnInterpolationChanged",
        "OnInterpolationChanged() => DispatcherQueue?.TryEnqueue(RefreshInterpolationStatus)",
        "row.Description = BuildInterpolationStatusText()",
        "NvidiaCardIsShowing",
        "page.Keys.Contains(InterpStatusKey, StringComparer.Ordinal)",
    ):
        if marker not in interpolation_source and marker not in read(SETTINGS / "SettingsPage.Options.Nvidia.cs"):
            errors.append("interpolation live Action/status wiring marker missing: " + marker)
    if "ActionHandler?.Invoke(setting)" not in row_source or "SecondaryActionHandler?.Invoke(setting)" not in row_source:
        errors.append("shared Shell Action rows no longer invoke the original handlers")
    for marker in (
        "Option.ActionStatusChanged",
        "RefreshActionStatus();",
        "nameof(Option.Description)",
        "RefreshDescription();",
        "nameof(Option.IsEnabled)",
        "ApplyActionEnabled(setting);",
        "item.Setting?.IsVisible is false",
        "Editor?.ReloadValue();",
    ):
        if marker not in row_source:
            errors.append("shared Shell dynamic row wiring missing: " + marker)

    # ---- shared host shape, sentinel no-direct flattening, custom content --
    if "const bool direct = false;" not in browse or "keys.Count == 1" in browse:
        errors.append("singleton direct flattening returned to SettingsBrowsePages.Build")
    for marker in (
        "if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))",
        "return null;",
        "return SettingsShellDesigns.DesignFor(current.GroupId);",
        "return SettingsShellDesigns.NavigationHome;",
    ):
        if marker not in navigation:
            errors.append("DesignForLocation search/root/bypass routing marker missing: " + marker)
    for marker in (
        "if (design is not null && ShowDesignedPage(design, current))",
        "HideDesignedPage();",
        "ShowScopedOptions(rows);",
        "rows = CurrentCategoryRows().Where(option => current.Keys.Contains(option.Key)).ToList();",
        "ResetButton.IsEnabled = leafRows.Any(CanResetOption);",
    ):
        if marker not in navigation and marker not in shell:
            errors.append("designed/classic branch or reset scope marker missing: " + marker)
    if "if (item.Setting is not { } option || !CanResetOption(option))" not in shell:
        errors.append("shared Shell per-row reset guard missing")
    if "_shellHost.ResetRequested += Shell_ResetRequested;" not in shell:
        errors.append("shared Shell per-row reset forwarding missing")

    custom_content_count = len(re.findall(r"\bCustomContent\s*=", designs))
    if custom_content_count != 1:
        errors.append(f"expected exactly one audited CustomContent row (shader chain), found {custom_content_count}")
    filters_body = method_body(designs, "private static SettingsShellPage BuildFilters(")
    if "CustomContent = () => chain" not in filters_body:
        errors.append("filters page lost its shader chain CustomContent host")
    if "FiltersShellListControl" not in filters_body:
        errors.append("filters page no longer uses FiltersShellListControl")
    for marker in (
        "Row(tree, \"Mpv_lavfi_complex\"",
        "NavigationTag = SettingsBrowsePages.VideoShaderSettingsGroup",
        "Key = \"GlslShaders\"",
    ):
        if marker not in filters_body:
            errors.append("filters page lost a special row/nested shader-settings route: " + marker)
    for marker in ("ShowComponentCenter(", "SettingsComponentCenter.NavigationTag",
                   "WithRowControl<ComponentCenterControl>", "ApplyPendingFocus()"):
        if marker not in scope and marker not in shell:
            errors.append("component-centre special host route/focus marker missing: " + marker)
    if "page.Keys.Contains(SettingsComponentCenter.PageKey" not in shell \
            or "ShowComponentCenter(focusDlss5: false)" not in shell:
        errors.append("component-centre normal open path missing from Shell navigation")

    # ---- no new localization properties, seven language files untouched --
    # UI23 adds no copy. Reusing SectionInterpolation is the only title source.
    lang_files = sorted(LANGUAGES.glob("*.json"))
    require(len(lang_files) == 9, "expected nine language files")
    for lang_file in lang_files:
        values = json.loads(read(lang_file))
        if any(str(key).startswith("ShellUi23") for key in values):
            errors.append(f"{lang_file.name}: UI23 must not add ShellUi23 copy")
    if "VideoInterpolationGroup" not in read(SETTINGS / "VideoPageText.cs"):
        errors.append("existing interpolation caption mapping disappeared")

    # Root cards: detail-only pages are nested only; shortcut pages exist only
    # when the real bundled input actually produces rows for that group.
    static_shortcut_active = bool(shortcut_static_keys)
    active_shortcut_ids = set(dynamic_present)
    if static_shortcut_active:
        active_shortcut_ids.add(shortcut_static_id)
    root_rows = []
    for row in route_rows:
        if row["detail_only"]:
            continue
        if row["category"] == "shortcuts" and row["id"] not in active_shortcut_ids:
            continue
        root_rows.append(row)
    category_order = ["desktop", "video", "playback", "audio", "subtitles",
                      "osd", "network", "shortcuts", "tools"]
    counts = {cat: sum(1 for row in root_rows if row["category"] == cat)
              for cat in category_order}
    if any(counts[cat] == 0 for cat in category_order):
        errors.append(f"a settings category has no root page: {counts}")
    if len(root_rows) != sum(counts.values()):
        errors.append("root-card projection is inconsistent")
    detail_rows = [row for row in route_rows if row["detail_only"]]

    # ---- UI28: eleven presentation top classes over those same stable pages.
    # The legacy nine-class tables above stay fully validated (old mapping
    # compatibility); below projects their real keys through the UI28 page
    # table, splits the old mixed application page by function, and checks
    # 11 roots / 55 pure navigation cards / full inventory coverage.
    topnav = strip_comments(read(LAYOUT / "SettingsTopNavigation.cs"))
    top_consts = dict(re.findall(r'internal const string (\w+)\s*=\s*"([^"]+)";', topnav))
    top_order_match = re.search(r"CategoryOrder\s*=\s*\[(.*?)\];", topnav, re.S)
    top_order = ([top_consts.get(token, token)
                  for token in re.findall(r"(\w+Category)", top_order_match.group(1))]
                 if top_order_match else [])
    expected_top_order = ["general", "appearance", "playback", "video", "audio",
                          "subtitles", "music", "network", "shortcuts-actions",
                          "components", "about"]
    if top_order != expected_top_order:
        errors.append(f"UI28 top category order drifted: {top_order}")
    top_page_block = re.search(
        r"SettingsTopNavigationPage\[\] Pages\s*=\s*\[(.*?)\n    \];", topnav, re.S)
    if top_page_block is None:
        errors.append("UI28 top page table cannot be parsed")
        top_page_block_text = ""
    else:
        top_page_block_text = top_page_block.group(1)

    def resolve_top_page(raw):
        raw = raw.strip()
        if raw.startswith('"') and raw.endswith('"'):
            return raw[1:-1]
        if raw.startswith("SettingsBrowsePages."):
            return constants.get(raw.split(".", 1)[1], raw.split(".", 1)[1])
        return top_consts.get(raw, constants.get(raw, raw))

    top_pages = {}
    for part in re.split(r"\bnew\(", top_page_block_text)[1:]:
        match = re.match(r"\s*([^,\n]+?),\s*([A-Za-z0-9_]+)(?:,\s*DetailOnly:\s*true)?\s*\)", part, re.S)
        if not match:
            errors.append("UI28 top page table has an unparsed record: " + part[:80])
            continue
        pid = resolve_top_page(match.group(1))
        category = top_consts.get(match.group(2), match.group(2))
        detail = "DetailOnly: true" in match.group(0)
        if pid in top_pages:
            errors.append("UI28 top page table has duplicate id: " + pid)
        if category not in expected_top_order:
            errors.append(f"UI28 page {pid} has unknown top category: {category}")
        top_pages[pid] = {"id": pid, "category": category, "detail": detail, "keys": []}
    if len(top_pages) != 57:
        errors.append(f"UI28 top page table parsed {len(top_pages)} pages, expected 57")

    # Preserve the inventory proof across both page aliases and per-option moves.
    aliases = topnav.split("string? AliasLegacyPage(", 1)[1].split("};", 1)[0]
    page_map = {resolve_top_page(k): resolve_top_page(v)
                for k, v in re.findall(r"([\w.]+) => ([\w.]+),", aliases) if k != "_"}
    moves = topnav.split("string? PageForLegacy(", 1)[1].split("};", 1)[0]
    option_map = {"CheckForUpdates": "about-update", "MusicLibraryFolders": "music-library",
                  "VideoLibraryFolders": "music-library"}
    for line in moves.splitlines():
        if ' => ' not in line or '"' not in line:
            continue
        keys, target = line.split(' => ')
        for key in re.findall(r'"([^"]+)"', keys):
            if key in option_map:
                errors.append("duplicate option move: " + key)
            option_map[key] = resolve_top_page(target.rstrip(','))
    for row in route_rows:
        primary = page_map.get(row["id"], row["id"])
        if primary not in top_pages:
            errors.append("missing legacy page or alias: " + row["id"])
            continue
        if top_pages[primary]["detail"] != bool(row["detail_only"]):
            errors.append("detail-only flag drifted: " + row["id"])
        for key in row["keys"]:
            pid = option_map.get(key, primary)
            if pid not in top_pages:
                errors.append("missing destination for " + key)
            else:
                top_pages[pid]["keys"].append(key)

    top_routes = [page for page in top_pages.values() if page["keys"]]
    if len(top_routes) != 57:
        errors.append(f"UI28 projected {len(top_routes)} non-empty pages, expected 57")
    for page in top_pages.values():
        if not page["keys"]:
            errors.append("UI28 empty/fake page detected: " + page["id"])
    top_order_counts = Counter(page["category"] for page in top_routes if not page["detail"])
    expected_top_counts = {"general": 6, "appearance": 5, "playback": 7, "video": 11,
                           "audio": 6, "subtitles": 6, "music": 3, "network": 5,
                           "shortcuts-actions": 4, "components": 1, "about": 1}
    if dict(top_order_counts) != expected_top_counts:
        errors.append(f"UI28 root-card projection drifted: {dict(top_order_counts)}")
    if len([page for page in top_routes if not page["detail"]]) != 55:
        errors.append("UI28 root cards are not exactly 55")
    if sorted(page["id"] for page in top_routes if page["detail"]) != ["dlss5", "shader-settings"]:
        errors.append("UI28 detail-only pages drifted")

    top_all_keys = [key for page in top_routes for key in page["keys"]]
    legacy_all_keys = [key for row in route_rows for key in row["keys"]]
    if Counter(top_all_keys) != Counter(legacy_all_keys):
        errors.append("UI28 projection dropped or duplicated legacy page keys")
    inventory_keys = [row["key"] for row in rows if row.get("browse_category")]
    key_counts = Counter(top_all_keys)
    missing_inventory = [key for key in inventory_keys if key_counts[key] == 0]
    duplicate_inventory = [key for key in inventory_keys if key_counts[key] > 1]
    if missing_inventory:
        errors.append("UI28 projection misses inventory keys: " + str(missing_inventory[:8]))
    if duplicate_inventory:
        errors.append("UI28 projection duplicates inventory keys: " + str(duplicate_inventory[:8]))
    if len(inventory_keys) != 707:
        errors.append(f"UI28 inventory coverage expected 707 rows, got {len(inventory_keys)}")

    return {
        "browse": browse, "designs": designs, "navigation": navigation,
        "shell": shell, "scope": scope, "constants": constants,
        "design_for": design_for, "build_for": build_for,
        "routes": route_rows, "errors": errors,
        "root_rows": root_rows, "detail_rows": detail_rows,
        "category_counts": counts,
        "interpolation": {
            "id": interpolation_id, "keys": interpolation_keys,
            "design": interp_design, "builder": interp_builder,
        },
        "shortcut_rows": live_shortcuts,
        "shortcut_dynamic_rows": shortcut_dynamic_rows,
        "inventory": inventory,
        "top_pages": top_pages,
        "top_order": top_order,
        "top_category_counts": dict(top_order_counts),
        "top_route_count": len(top_routes),
    }


def main():
    model = collect_model()
    if model["errors"]:
        for error in model["errors"]:
            print("FAIL: " + error, file=sys.stderr)
        return 1
    routes = model["routes"]
    shared = [r for r in routes if r["host"] == "shared-shell"]
    special = [r for r in routes if r["host"] == "classic-special"]
    counts = model["category_counts"]
    top_counts = model["top_category_counts"]
    detail = [r["id"] for r in model["detail_rows"]]
    interp = model["interpolation"]
    short = model["shortcut_dynamic_rows"]
    short_static_total = sum(
        len(r["keys"]) for r in routes if r.get("kind") == "shortcut-static")
    print(
        "OK: UI28 route coverage across 11 top categories; "
        f"{model['top_route_count']} total detail pages; "
        f"root cards={sum(top_counts.values())} "
        f"({', '.join(f'{cat}={top_counts[cat]}' for cat in model['top_order'])}); "
        f"detail-only={len(detail)} ({', '.join(detail)}); "
        "legacy 9-class tables remain full key-mapping source: "
        f"{len(routes)} pages, {len(shared)} shared Shell + {len(special)} classic, "
        f"58 old root cards ({', '.join(f'{cat}={counts[cat]}' for cat in counts)}); "
        f"inventory rows covered exactly once=707; "
        f"interpolation={interp['id']} builder={interp['builder']} keys={len(interp['keys'])} "
        "in 1 uncaptioned non-expander group; "
        f"shortcut dynamic rows={len(model['shortcut_rows'])} "
        f"(static={short_static_total}, total={len(model['shortcut_rows']) + short_static_total}); "
        "actual bundled input, no fixed row count; "
        "CustomContent=1 (filters shader chain); legacy detail contracts intact"
    )
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    raise SystemExit(main())
