#!/usr/bin/env python3
"""UI-20 five video settings detail-page contracts.

Reads the real C# builders and dispatch, the real video page/leaf routing
tables, the live settings inventory (hand-written + generated rows), the
option definitions/editor factory, and all nine language files.

The live key sets are not duplicated here: they are reconstructed by applying
the same precedence as GroupOverride for video rows (VideoLeaves first, then
VideoPages section ownership) to the live inventory. The pinned contract is
only the reviewed UX shape: builder names, group caption properties, direct vs
purpose-specific expander order, group sizes and one layout fingerprint.
"""
from pathlib import Path
import hashlib
import json
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"
SHELL = SETTINGS / "Shell"
LEXICON = APP / "Lexicon" / "Language"
LANGUAGES = APP / "Languages"
PREFIX = "ShellUi20Group"
NON_TARGET_LANGUAGES = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")
EXPECTED_LAYOUT_SHA256 = "74D5D3F656A73FC745C9F08B850C5FAB669063433A68C6023797992FB8DB156E"

# page id -> (page constant, builder method, [(caption property, expander, row count)])
EXPECTED = {
    "video-decode": ("VideoDecodePage", "BuildVideoDecode", [
        ("ShellUi20GroupDecodeMode", False, 4),
        ("ShellUi20GroupDecodeThreads", False, 3),
        ("ShellUi20GroupDecodeMemory", True, 4),
        ("ShellUi20GroupDecoderBehavior", True, 7),
        ("ShellUi20GroupFrameDrop", True, 4),
        ("ShellUi20GroupDecodeQueue", True, 4),
    ]),
    "video-output": ("VideoOutputPage", "BuildVideoOutput", [
        ("ShellUi20GroupGraphicsApi", False, 4),
        ("ShellUi20GroupPresentation", False, 3),
        ("ShellUi20GroupBackgroundComposition", False, 4),
        ("ShellUi20GroupD3d11Details", True, 3),
        ("ShellUi20GroupColorLut", True, 4),
        ("ShellUi20GroupLegacyDirect3d", True, 5),
        ("ShellUi20GroupScheduleTags", True, 2),
    ]),
    "video-scale": ("VideoScalePage", "BuildVideoScale", [
        ("ShellUi20GroupScaleAlgorithms", False, 4),
        ("ShellUi20GroupColorDither", False, 5),
        ("ShellUi20GroupAntiRingPrecision", False, 3),
        ("ShellUi20GroupTimingImage", True, 3),
        ("ShellUi20GroupDisplayScale", True, 2),
    ]),
    "video-sync": ("VideoSyncPage", "BuildVideoSync", [
        ("ShellUi20GroupSyncInterpolation", False, 3),
        ("ShellUi20GroupFrameLatency", False, 3),
        ("ShellUi20GroupFpsOverride", True, 3),
        ("ShellUi20GroupSyncTuning", True, 2),
    ]),
    "video-screenshot": ("VideoScreenshotPage", "BuildVideoScreenshot", [
        ("ShellUi20GroupShotSave", False, 2),
        ("ShellUi20GroupShotFormat", False, 11),
        ("ShellUi20GroupShotBehavior", False, 3),
        ("ShellUi20GroupLegacyShotPaths", True, 4),
        ("ShellUi20GroupLegacyJpegPng", True, 4),
        ("ShellUi20GroupLegacyWebpJxl", True, 5),
        ("ShellUi20GroupLegacyAvif", True, 5),
    ]),
}
EXPECTED_COUNTS = {
    "video-decode": 26,
    "video-output": 25,
    "video-scale": 17,
    "video-sync": 11,
    "video-screenshot": 34,
}
SCREENSHOT_CONDITIONAL_VISIBLE = {
    "ScreenshotJpegQuality", "ScreenshotJpegSourceChroma", "ScreenshotPngCompression",
    "ScreenshotPngFilter", "ScreenshotWebpQuality", "ScreenshotWebpLossless",
    "ScreenshotWebpCompression", "ScreenshotJxlDistance", "ScreenshotJxlEffort",
    "ScreenshotAvifEncoder", "ScreenshotHighBitDepth", "ScreenshotTagColorspace",
}
GROUP_RE = re.compile(
    r'Group\(\s*lang\.(\w+),\s*Rows\(\s*tree,\s*canReset,\s*'
    r'((?:"[A-Za-z0-9_]+"\s*,?\s*)+)\)\s*'
    r'(?:,\s*expander:\s*(true|false)\s*)?\)'
)


def read(path):
    return path.read_text(encoding="utf-8-sig")


def require(ok, message):
    if not ok:
        raise SystemExit("FAIL: " + message)


def strip_comments(text):
    out = []
    i = 0
    n = len(text)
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


def option_block(text, key):
    marker = "Key = nameof(AppContext.AppSetting." + key + ")"
    start = text.find(marker)
    require(start >= 0, "missing option definition: " + key)
    nxt = text.find("Key = nameof(", start + len(marker))
    return text[start:nxt if nxt >= 0 else len(text)]


def main():
    designs = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
    browse = strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
    actions = strip_comments(read(SETTINGS / "SettingsPage.Actions.cs"))
    navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
    shell = read(SETTINGS / "SettingsPage.Shell.cs")
    scope = read(SETTINGS / "SettingsPage.Scope.cs")
    row_source = read(SHELL / "SettingsShellRowControl.xaml.cs")
    host_source = read(SHELL / "SettingsShellPageHost.xaml.cs")
    factory_source = strip_comments(read(SHELL / "OptionEditorFactory.cs"))

    # ---- dispatch through the real shared-Shell design entry --------------
    design_for = method_body(designs, "internal static string? DesignFor(")
    build = method_body(designs, "internal static SettingsShellPage? Build(")
    for pid, (symbol, method, _) in EXPECTED.items():
        require(f"SettingsBrowsePages.{symbol} => SettingsBrowsePages.{symbol}" in design_for,
                f"{pid}: missing explicit DesignFor mapping to the shared Shell")
        require(f"SettingsBrowsePages.{symbol} => {method}(lang, tree, leafRows, canReset)" in build,
                f"{pid}: missing Build switch arm to {method}")
    require("_ when SettingsBrowsePages.IsSemanticPage(groupKey) => groupKey" in design_for
            and "BuildSemanticDetail(design, tree, leafRows, canReset)" in build,
            "the unrelated semantic-page fallback was changed")
    require("_ => null" in design_for, "classic fallback arm was removed")

    # ---- authoritative live video key sets through the real routing tables ----
    consts = dict(re.findall(r'internal const string (\w+Page)\s*=\s*"([^"]+)";', browse))
    video_block_match = re.search(r"VideoPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(video_block_match is not None, "cannot parse VideoPages table")
    section_to_page = {}
    for chunk in re.split(r"\bnew\(", video_block_match.group(1))[1:]:
        head = chunk.split(",", 1)[0].strip().strip('"')
        vid = consts.get(head, head)
        for section in re.findall(r'"(Section\w+)"', chunk):
            section_to_page.setdefault(section, vid)
    for pid, (symbol, _, _) in EXPECTED.items():
        require(consts.get(symbol) == pid, f"{symbol}: stable video page id drifted ({consts.get(symbol)!r} vs {pid!r})")

    leaf_block_match = re.search(r"VideoLeaves\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(leaf_block_match is not None, "cannot parse VideoLeaves table")
    leaf_for = {}
    for group, body in re.findall(r"\((\w+),\s*\[(.*?)\]\)", leaf_block_match.group(1), re.S):
        for key in re.findall(r'"([A-Za-z0-9_]+)"', body):
            require(key not in leaf_for, f"duplicate leaf key in VideoLeaves: {key}")
            leaf_for[key] = group

    with tempfile.TemporaryDirectory() as temp:
        inventory_path = Path(temp) / "inventory.json"
        subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                        "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
        inv = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
    rows = inv["rows"]
    by_key = {r["key"]: r for r in rows}
    require(len(by_key) == len(rows), "duplicate inventory keys prevent a full-key proof")

    live = {pid: [] for pid in EXPECTED}
    for row in rows:
        if row.get("browse_category") != "video":
            continue
        key = row["key"]
        # Same precedence as SettingsBrowsePages.GroupOverride for video.
        group = leaf_for.get(key) or section_to_page.get(row.get("section_id"))
        if group in live:
            require(key not in leaf_for,
                    f"{pid}: a VideoLeaves key cannot also be a plain video detail row: {key}")
            live[group].append(key)

    all_live_keys = []
    for pid in EXPECTED:
        require(len(live[pid]) == EXPECTED_COUNTS[pid],
                f"{pid}: live routed-row count changed: {len(live[pid])} != {EXPECTED_COUNTS[pid]}")
        require(all(k in by_key for k in live[pid]), f"{pid}: a routed key is missing from inventory")
        all_live_keys.extend(live[pid])
    require(len(all_live_keys) == 113 and len(set(all_live_keys)) == 113,
            "the five video pages must cover 113 unique live keys without overlap")

    # ---- dynamic state declarations from the real ComputeVisible/Enabled paths ----
    visible_conditions = set(re.findall(r"nameof\(AppSettings\.(\w+)\)\s+when",
                                        method_body(actions, "private static bool ComputeVisible(")))
    enabled_conditions = set(re.findall(r"nameof\(AppSettings\.(\w+)\)\s+when",
                                        method_body(actions, "private static bool ComputeEnabled(")))
    target_set = set(all_live_keys)
    require((visible_conditions & target_set) == SCREENSHOT_CONDITIONAL_VISIBLE,
            "screenshot format conditions changed/widened: "
            f"{sorted((visible_conditions & target_set) ^ SCREENSHOT_CONDITIONAL_VISIBLE)}")
    require((enabled_conditions & target_set) == {"LinearUpscaling"},
            "UI20 rows gained/lost an enablement condition: "
            f"{sorted(enabled_conditions & target_set)}")
    warnings = method_body(actions, "private static string? ComputeWarning(")
    warning_conditions = set(re.findall(r"nameof\(AppSettings\.(\w+)\)\s+when", warnings))
    require(warning_conditions & target_set == {"Interpolation", "Tscale", "SigmoidUpscaling"},
            "video sync/scaling warning rules changed: "
            f"{sorted(warning_conditions & target_set)}")
    for text in (
        'nameof(AppSettings.Interpolation) when s.VideoSync != "display-resample"',
        'nameof(AppSettings.Tscale) when !s.Interpolation',
        'nameof(AppSettings.SigmoidUpscaling) when s.LinearUpscaling',
        'nameof(AppSettings.LinearUpscaling) when s.SigmoidUpscaling => false',
    ):
        require(text in actions, "existing video warning/enable rule was removed: " + text)

    # ---- parse and verify each real builder --------------------------------
    parsed_all = {}
    for pid, (symbol, method, expected_groups) in EXPECTED.items():
        body = method_body(designs, "private static SettingsShellPage " + method + "(")
        parsed = []
        for match in GROUP_RE.finditer(body):
            caption = match.group(1)
            keys = re.findall(r'"([A-Za-z0-9_]+)"', match.group(2))
            expander = match.group(3) == "true"
            parsed.append((caption, expander, keys))
        require(len(parsed) > 0, f"{pid}: parsed zero groups")
        require(body.count("Group(lang.") == len(parsed),
                f"{pid}: non-canonical group call not parseable by the UI20 contract")
        require(f"Title = VideoPageText.Caption(SettingsBrowsePages.{symbol})" in body,
                f"{pid}: page title/assistive name is missing or changed")
        require("AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList()," in body
                and "leafRows, canReset)" in body,
                f"{pid}: leftover/empty-group fallback no longer passes leafRows and canReset")
        require("DefaultExpanded" not in body and "Note =" not in body,
                f"{pid}: UI20 groups must default collapsed and carry no extra note")
        require("NavigationTag" not in body and "Row(tree" not in body and "One(" not in body
                and "CustomContent" not in body,
                f"{pid}: an unexpected navigation/single-item/custom row was introduced")
        require("Setting = option" in designs and "typeof" not in body,
                f"{pid}: builder stopped using the shared row factory")

        shape = [(caption, expander, len(keys)) for caption, expander, keys in parsed]
        require(shape == expected_groups,
                f"{pid}: group caption/expander/size shape differs from the reviewed UI20 layout: {shape!r}")
        require(len(parsed) == len({caption for caption, _, _ in parsed}),
                f"{pid}: duplicate group caption on one page")
        require(all(len(keys) >= 2 for _, _, keys in parsed),
                f"{pid}: a one-row group was introduced")
        seen_expander = False
        for caption, expander, keys in parsed:
            seen_expander |= expander
            require(not seen_expander or expander,
                    f"{pid}: an ordinary group must precede every purpose-specific expander")
            require(not any(key.startswith("navigation:") for key in keys),
                    f"{pid}: a navigation pseudo-key leaked into a settings group")
            # A normal group needs at least one row that is not hidden by ComputeVisible;
            # this is why the screenshot format group anchors on ScreenshotFormat and the
            # output-behaviour group anchors on ScreenshotSw.
            if not expander:
                require(set(keys) - SCREENSHOT_CONDITIONAL_VISIBLE,
                        f"{pid}: normal group {caption} has no always-visible anchor row")
        flat = [key for _, _, keys in parsed for key in keys]
        require(len(flat) == len(set(flat)), f"{pid}: a key is rendered more than once")
        require(set(flat) == set(live[pid]),
                f"{pid}: rendered key set differs from the live routed keys: "
                f"missing={sorted(set(live[pid]) - set(flat))[:4]} "
                f"extra={sorted(set(flat) - set(live[pid]))[:4]}")
        require(len(flat) == len(live[pid]),
                f"{pid}: rendered count differs from the live routed count")
        parsed_all[pid] = parsed

    signature_parts = []
    for pid in EXPECTED:
        signature_parts.append(pid)
        for caption, expander, keys in parsed_all[pid]:
            signature_parts.append(f"{caption}|{int(expander)}|{','.join(keys)}")
    layout_digest = hashlib.sha256("\n".join(signature_parts).encode("utf-8")).hexdigest().upper()
    require(layout_digest == EXPECTED_LAYOUT_SHA256,
            "UI20 reviewed group membership/order changed; review the before/after grouping "
            f"and update the fingerprint deliberately (got {layout_digest})")

    # ---- 29 bilingual captions: C# defaults, zh/en, seven omit ------------
    partial_path = LEXICON / "AppLang.Ui20Groups.cs"
    require(partial_path.exists(), "AppLang.Ui20Groups.cs is missing")
    partial_text = read(partial_path)
    applang = read(LEXICON / "AppLang.cs")
    declared_list = re.findall(r"public string (\w+) \{ get; set; \}", partial_text)
    declared = set(declared_list)
    require(len(declared_list) == len(declared) == 29,
            "AppLang.Ui20Groups.cs must declare exactly 29 unique properties")
    require(all(p.startswith(PREFIX) for p in declared),
            "UI20 partial contains a property outside the ShellUi20Group family")
    used_props = {caption for parsed in parsed_all.values() for caption, _, _ in parsed}
    require(used_props == declared,
            "UI20 partial properties differ from captions used by the five builders: "
            f"{sorted(used_props ^ declared)}")
    defaults_match = re.findall(
        r'public string (\w+) \{ get; set; \} = "((?:[^"\\]|\\.)*)";', partial_text)
    group_defaults = {name: json.loads('"' + value + '"') for name, value in defaults_match}
    require(set(group_defaults) == declared,
            "every UI20 property must declare an English runtime default")
    require("internal void RestoreUi20GroupFallback()" in partial_text,
            "AppLang.Ui20Groups.cs lacks RestoreUi20GroupFallback")
    restore_body = method_body(partial_text, "internal void RestoreUi20GroupFallback()")
    for prop in declared:
        require(f"{prop} = defaults.{prop};" in restore_body,
                f"RestoreUi20GroupFallback omits {prop}")
    require(applang.count("RestoreUi20GroupFallback();") == 1,
            "AppLang.ApplyJson must restore the UI20 family exactly once before overlay")
    order_markers = [
        "RestoreSettingsGroupFallback();", "RestoreSettingsDetailGroupFallback();",
        "RestoreUi18GroupFallback();", "RestoreUi19Fallback();",
        "RestoreUi20GroupFallback();", "var map = WritablePropertyMap();",
    ]
    positions = [applang.find(m) for m in order_markers]
    require(all(p >= 0 for p in positions) and positions == sorted(positions),
            "the UI16..UI20 restores must run in order before ApplyJson overlays the file")

    lang_files = sorted(LANGUAGES.glob("*.json"))
    require(len(lang_files) == 9, f"expected 9 language files, found {len(lang_files)}")
    langs = {p.stem: json.loads(read(p)) for p in lang_files}
    require(set(langs) == {"en-US", "zh-CN", *NON_TARGET_LANGUAGES},
            f"language file set changed: {sorted(langs)}")
    for prop in sorted(declared):
        en = langs["en-US"].get(prop)
        zh = langs["zh-CN"].get(prop)
        require(isinstance(en, str) and en.strip(), f"en-US: empty or missing {prop}")
        require(isinstance(zh, str) and zh.strip(), f"zh-CN: empty or missing {prop}")
        require(group_defaults[prop] == en, f"C# English default differs from en-US for {prop}")
        require(zh != en, f"zh-CN must carry an authored caption, not copied English: {prop}")
        require(len(zh) <= 12, f"zh-CN caption too long: {prop}={zh!r}")
        require(len(en) <= 28, f"en-US caption too long: {prop}={en!r}")
        require("\n" not in zh and "\n" not in en, f"caption has a line break: {prop}")
        for stem in NON_TARGET_LANGUAGES:
            require(prop not in langs[stem],
                    f"{stem}: {prop} must be omitted so the scoped English fallback applies")
    require(len({langs["en-US"][p] for p in declared}) == 29, "English UI20 captions contain duplicates")
    require(len({langs["zh-CN"][p] for p in declared}) == 29, "Chinese UI20 captions contain duplicates")
    for stem in NON_TARGET_LANGUAGES:
        require(not any(str(k).startswith(PREFIX) for k in langs[stem]),
                f"{stem}: must not carry any UI20 caption copy")

    # ---- original specialized editors and shared wiring remain ------------
    options_shot = strip_comments(read(SETTINGS / "SettingsPage.Options.Screenshot.cs"))
    directory_block = option_block(options_shot, "ScreenshotDirectory")
    require("Type = OptionType.String" in directory_block and "PickFolder = true" in directory_block
            and "OpenFolder = true" in directory_block,
            "ScreenshotDirectory lost its folder-picker special editor flags")
    require("option.Key == nameof(mpv_winui.AppContext.AppSetting.ScreenshotDirectory) => RowShape.Wide" in factory_source,
            "ScreenshotDirectory path row must use the full-width editor shape so Browse/Open stay visible")
    for key in ("ScreenshotTemplate", "ScreenshotFormat"):
        require("Type = OptionType.StringList" in option_block(options_shot, key)
                and "Choices =" in option_block(options_shot, key),
                f"{key} lost its choice-based combo editor")
    for option_type in ("Boolean", "String", "StringList", "Integer", "Double"):
        require(f"OptionType.{option_type} =>" in factory_source,
                f"OptionEditorFactory lost the {option_type} editor mapping")
    target_types = {by_key[k].get("type") for k in target_set}
    require(target_types == {"Boolean", "Double", "Integer", "String", "StringList"},
            f"unexpected target option types: {sorted(target_types)}")
    require("var editor = OptionEditorFactory.Create(setting);" in row_source
            and "Editor = editor;" in row_source,
            "shared rows no longer use OptionEditorFactory for the original Option control")

    require("if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))" in navigation
            and "return null;" in navigation,
            "search/customize no longer falls back to the classic flat list (collapsed rows become unreachable)")
    require("ShowDesignedPage(design, current)" in navigation and "ShowScopedOptions(rows);" in navigation,
            "designed/classic detail branches were removed")
    require("item.Setting?.IsVisible is false ? Visibility.Collapsed : Visibility.Visible" in row_source
            and "else if (e.PropertyName == nameof(Option.IsVisible))" in row_source
            and "Visibility = (sender as Option)?.IsVisible is false" in row_source,
            "shared rows no longer honor initial and dynamic IsVisible")
    require("row.ResetRequested += (_, requested) => ResetRequested?.Invoke(this, requested);" in host_source,
            "shared Shell rows no longer forward per-row reset requests")
    require("_shellHost.ResetRequested += Shell_ResetRequested;" in shell
            and "ResetButton.IsEnabled = leafRows.Any(CanResetOption);" in shell
            and "if (item.Setting is not { } option || !CanResetOption(option))" in shell
            and "await ResetOptionsAsync([option], label, confirm: false);" in shell,
            "designed page lost reset enablement or guarded per-row reset handling")
    reset_planner_source = read(SETTINGS / "Layout" / "SettingsReset.cs")
    require("SettingsResetScopes.Build(" in scope
            and "CanResetOption);" in scope
            and "blockedBySearchOrCustomize" in reset_planner_source
            and "rows.Where(o => page.Keys.Contains(keyOf(o), StringComparer.Ordinal))" in reset_planner_source
            and "var targets = scope.Where(canReset).ToList();" in reset_planner_source,
            "the page reset scope no longer filters by CanResetOption and the current page's keys")

    # ---- summary -----------------------------------------------------------
    summaries = []
    for pid in EXPECTED:
        groups = parsed_all[pid]
        summaries.append(f"{pid} {len(live[pid])} in {len(groups)} groups "
                         f"({sum(1 for _, exp, _ in groups if exp)} expanders)")
    print("UI20 OK: " + "; ".join(summaries)
          + "; 113 unique keys; 29 bilingual runtime captions; "
            "format conditions/anchor rows/editor flags/reset/search wiring intact")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
