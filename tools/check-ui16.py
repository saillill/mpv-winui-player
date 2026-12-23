#!/usr/bin/env python3
"""UI-16 dense settings detail contract.

The four dense detail pages keep their stable browse addresses and full key
sets, but are presented as short-titled, purpose-built card groups through the
shared SettingsShell page host. This checker reads the real C# builders, the
real option inventory (both hand-written and generated halves) and the real
language files; it refuses to pass when parsing yields nothing.

Pinned for UI16:
  * desktop-window (29 keys): 6 readable groups + 2 functional expanders;
  * desktop-media  (30 keys): 7 readable groups, no expander;
  * video-image    (34 keys): 4 readable groups + 3 functional expanders;
  * video-hdr      (35 keys): 3 readable groups + 4 functional expanders.
Every key appears exactly once in its page; groups are non-empty (the builders
filter empty groups), all ordinary groups come before expanders, no group is a
catch-all navigation row, four reused captions exist in all nine files, and the
25 new captions exist only in zh-CN/en-US with matching English C# defaults;
the other seven files must omit those 25 so runtime fallback, not copied
English text, supplies their captions.
"""
from pathlib import Path
import json
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"
SHELL = SETTINGS / "Shell"
LANG = APP / "Languages"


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


# (caption AppLang property, expander?, keys in display order)
EXPECTED = {
    "desktop-window": (
        "DesktopWindowPage", "BuildDesktopWindow", False,
        [
            ("ShellGroupWindowStartup", False, [
                "StartFullscreen", "WindowStartMaximized", "WindowRememberSize",
                "Mpv_fs_screen", "Mpv_fs_screen_name"]),
            ("ShellGroupWindowSize", False, [
                "AutoWindowResize", "WindowAspectRatioLock", "Mpv_geometry",
                "Mpv_window_scale", "Mpv_force_window_position"]),
            ("ShellGroupWindowLook", False, [
                "AlwaysOnTop", "WindowBorder", "TitleBar", "Mpv_window_corners",
                "Mpv_border_background"]),
            ("ShellGroupWindowTitle", False, ["WindowTitle", "Mpv_title"]),
            ("ShellGroupPointerDrag", False, [
                "CursorAutohide", "CursorAutohideFsOnly", "Mpv_window_dragging"]),
            ("ShellGroupTaskbarCapture", False, [
                "Mpv_show_in_taskbar", "Mpv_window_affinity"]),
            ("ShellGroupWindowLimits", True, [
                "Mpv_hidpi_window_scale", "Mpv_autofit", "Mpv_autofit_larger",
                "Mpv_autofit_smaller"]),
            ("ShellGroupWindowState", True, [
                "Mpv_force_window", "Mpv_window_maximized", "Mpv_window_minimized"]),
        ]),
    "desktop-media": (
        "DesktopMediaPage", "BuildDesktopMedia", False,
        [
            ("SectionGenGeneralChapters", False, [
                "Mpv_chapters_file", "Mpv_ordered_chapters", "Mpv_ordered_chapters_files",
                "Mpv_edition", "Mpv_flatten_editions", "Mpv_chapter_merge_threshold",
                "Mpv_chapter_seek_threshold", "Mpv_index", "Mpv_merge_files",
                "Mpv_force_seekable"]),
            ("ShellGroupDiscs", False, [
                "Mpv_bluray_device", "Mpv_bluray_angle", "Mpv_dvd_device",
                "Mpv_dvd_angle", "Mpv_dvd_speed"]),
            ("ShellGroupPlaybackTime", False, [
                "Mpv_start", "Mpv_end", "Mpv_length", "Mpv_untimed"]),
            ("Playlist", False, [
                "Mpv_playlist_exts", "Mpv_playlist_inherit_options", "Mpv_playlist_start"]),
            ("ShellGroupExtraFiles", False, [
                "Mpv_autoload_files", "Mpv_external_files"]),
            ("ShellGroupArchives", False, [
                "Mpv_archive_exts", "Mpv_rar_list_all_volumes"]),
            ("ShellGroupTitleCover", False, [
                "Mpv_cover_art_auto", "Mpv_cover_art_files", "Mpv_cover_art_whitelist",
                "Mpv_force_media_title"]),
        ]),
    "video-image": (
        "VideoImagePage", "BuildVideoImage", True,
        [
            ("ShellGroupColorLevels", False, [
                "PictureBrightness", "PictureContrast", "PictureSaturation", "PictureGamma",
                "PictureHue", "VideoOutputLevels"]),
            ("ShellGroupAspectRotation", False, [
                "AspectRatio", "VideoRotate", "Panscan", "VideoUnscaled"]),
            ("ShellGroupZoomAlign", False, [
                "VideoZoom", "VideoPanX", "VideoPanY", "VideoAlignX", "VideoAlignY",
                "Mpv_video_recenter"]),
            ("ShellGroupBackgroundOverlay", False, [
                "BackgroundTileColor0", "BackgroundTileColor1", "BackgroundTileSize",
                "Mpv_video_osd"]),
            ("ShellGroupAspectDetails", True, [
                "Mpv_keepaspect", "Mpv_keepaspect_window", "Mpv_video_aspect_method",
                "Mpv_monitoraspect", "Mpv_monitorpixelaspect"]),
            ("ShellGroupCropMargins", True, [
                "Mpv_video_crop", "Mpv_video_margin_ratio_top",
                "Mpv_video_margin_ratio_right", "Mpv_video_margin_ratio_bottom",
                "Mpv_video_margin_ratio_left"]),
            ("ShellGroupFrameLatency", True, [
                "Mpv_deinterlace_field_parity", "Mpv_interpolation_preserve",
                "Mpv_interpolation_threshold", "Mpv_video_latency_hacks"]),
        ]),
    "video-hdr": (
        "VideoHdrPage", "BuildVideoHdr", True,
        [
            ("ShellGroupHdrOutput", False, [
                "HdrOverrideMode", "TargetColorspaceHint", "DisplayPeak", "TargetPeak"]),
            ("ShellGroupIccCalibration", False, [
                "IccProfileAuto", "IccProfile"]),
            ("SectionToneMapping", False, [
                "ToneMapping", "ToneMappingMaxBoost", "HdrContrastRecovery",
                "HdrContrastSmoothness", "InverseToneMapping", "ToneMappingVisualize"]),
            ("ShellGroupIccDetails", True, [
                "IccForceContrast", "Icc3dlutSize", "IccCache", "IccCacheDir",
                "Mpv_icc_intent", "Mpv_icc_use_luma"]),
            ("SectionTargetColorspace", True, [
                "TargetColorspaceHintMode", "TargetColorspaceHintStrict", "TargetPrim",
                "TargetTrc", "TargetGamut", "GamutMappingMode"]),
            ("ShellGroupPeakDetection", True, [
                "HdrComputePeak", "HdrPeakDecayRate", "HdrSceneThresholdLow",
                "HdrSceneThresholdHigh", "Mpv_hdr_peak_percentile",
                "Mpv_hdr_reference_white"]),
            ("ShellGroupOutputTuning", True, [
                "D3d11OutputCsp", "Mpv_target_contrast", "Mpv_target_lut",
                "Mpv_gamma_factor", "Mpv_tone_mapping_param"]),
        ]),
}

GROUP_RE = re.compile(
    r'Group\(\s*lang\.(\w+),\s*Rows\(\s*tree,\s*canReset,\s*'
    r'((?:"[A-Za-z0-9_]+"\s*,?\s*)+)\)\s*'
    r'(?:,\s*expander:\s*(true|false)\s*)?\)')


def main():
    designs = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
    browse = strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
    navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
    shell = read(SETTINGS / "SettingsPage.Shell.cs")

    # ---- shared-renderer and dispatch invariants -------------------------
    require("string caption,\n        List<SettingsShellItem> items,\n        bool expander = false" in designs
            or re.search(r"Group\(\s*string caption,\s*List<SettingsShellItem> items,\s*bool expander = false\s*\)", designs),
            "the Group helper no longer takes an explicit expander flag")
    helper = method_body(designs, "private static SettingsShellGroup Group(")
    require("Caption = caption" in helper and "Items = items" in helper and "IsExpander = expander" in helper,
            "Group helper does not carry caption/items/expander as data")
    require("DefaultExpanded" not in helper and "Note =" not in helper,
            "UI16 groups must stay collapsed by default and carry no extra explanatory note")
    require("SettingsBrowsePages.VideoImagePage => SettingsBrowsePages.VideoImagePage" in designs
            and "SettingsBrowsePages.VideoHdrPage => SettingsBrowsePages.VideoHdrPage" in designs,
            "video image/HDR pages are not dispatched to the shared designed shell")
    require("SettingsBrowsePages.VideoImagePage => BuildVideoImage(lang, tree, leafRows, canReset)" in designs
            and "SettingsBrowsePages.VideoHdrPage => BuildVideoHdr(lang, tree, leafRows, canReset)" in designs,
            "video image/HDR builders are missing from the Build switch")
    require("SettingsShellDesigns.DesignFor(current.GroupId)" in navigation,
            "detail page design selection bypass was changed")
    require("if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))" in navigation
            and "return null;" in navigation,
            "search/customize classic fallback was removed")
    require("ShowDesignedPage(design, current)" in navigation and "ShowScopedOptions(rows);" in navigation,
            "designed/classic detail branches were removed")
    row_source = read(SHELL / "SettingsShellRowControl.xaml.cs")
    require("item.Setting?.IsVisible is false ? Visibility.Collapsed : Visibility.Visible" in row_source
            and "else if (e.PropertyName == nameof(Option.IsVisible))" in row_source
            and "Visibility = (sender as Option)?.IsVisible is false" in row_source,
            "designed rows no longer honor conditional visibility initially and on change")
    host_source = read(SHELL / "SettingsShellPageHost.xaml.cs")
    require("row.ResetRequested += (_, requested) => ResetRequested?.Invoke(this, requested);" in host_source,
            "designed rows no longer forward individual reset requests")
    require("_shellHost.ResetRequested += Shell_ResetRequested;" in shell
            and "ResetButton.IsEnabled = leafRows.Any(CanResetOption);" in shell
            and "if (item.Setting is not { } option || !CanResetOption(option))" in shell
            and "await ResetOptionsAsync([option], label, confirm: false);" in shell,
            "designed page lost reset enablement or guarded per-row reset handling")
    scope_source = read(SETTINGS / "SettingsPage.Scope.cs")
    reset_planner_source = read(SETTINGS / "Layout" / "SettingsReset.cs")
    require("SettingsResetScopes.Build(" in scope_source
            and "CanResetOption);" in scope_source
            and "blockedBySearchOrCustomize" in reset_planner_source
            and "rows.Where(o => page.Keys.Contains(keyOf(o), StringComparer.Ordinal))" in reset_planner_source
            and "var targets = scope.Where(canReset).ToList();" in reset_planner_source,
            "the page reset scope no longer filters by CanResetOption and the current page's keys")

    # ---- parse the shared browse tables + inventory ----------------------
    table_match = re.search(r"DesktopPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(table_match is not None, "DesktopPages table is missing")
    desktop_keys = {}
    for symbol, body in re.findall(
            r"new\((Desktop\w+Page),\s*\"[^\"]+\",\s*\[(.*?)\]\)", table_match.group(1), re.S):
        desktop_keys[symbol] = re.findall(r'"([A-Za-z0-9_]+)"', body)
    require(len(desktop_keys) == 11, "desktop page table did not parse to 11 pages")
    video_pages_block = re.search(r"VideoPages\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(video_pages_block is not None, "VideoPages table is missing")
    video_sections = {}
    for chunk in re.split(r"\bnew\(", video_pages_block.group(1))[1:]:
        head = chunk.split(",", 1)[0].strip()
        video_sections[head] = set(re.findall(r'"(Section\w+)"', chunk))
    leaves_block = re.search(r"VideoLeaves\s*=\s*\[(.*?)\n    \];", browse, re.S)
    require(leaves_block is not None, "VideoLeaves table is missing")
    leaf_keys = set(re.findall(r'"([A-Za-z0-9_]+)"', leaves_block.group(1)))

    with tempfile.TemporaryDirectory() as temp:
        inventory_path = Path(temp) / "inventory.json"
        subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                        "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
        inv = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
    rows = inv["rows"]
    require(len(rows) == 708, f"inventory row count changed: {len(rows)}")
    by_key = {r["key"]: r for r in rows}
    require(len(by_key) == len(rows), "duplicate inventory keys prevent a full-key coverage proof")

    def expected_inventory_keys(pid):
        _, _, _, groups = EXPECTED[pid]
        pinned = [k for _, _, keys in groups for k in keys]
        if pid == "desktop-window":
            live = desktop_keys["DesktopWindowPage"]
            require(len(live) == 29, f"desktop-window table count changed: {len(live)}")
        elif pid == "desktop-media":
            live = desktop_keys["DesktopMediaPage"]
            require(len(live) == 30, f"desktop-media table count changed: {len(live)}")
        elif pid == "video-image":
            live = [r["key"] for r in rows
                    if r.get("browse_category") == "video"
                    and r["section_id"] in video_sections["VideoImagePage"]
                    and r["key"] not in leaf_keys]
            require(len(live) == 34, f"video-image inventory count changed: {len(live)}")
        elif pid == "video-hdr":
            live = [r["key"] for r in rows
                    if r.get("browse_category") == "video"
                    and r["section_id"] in video_sections["VideoHdrPage"]
                    and r["key"] not in leaf_keys]
            require(len(live) == 35, f"video-hdr inventory count changed: {len(live)}")
        else:
            raise SystemExit("unknown page")
        require(len(pinned) == len(set(pinned)), pid + ": duplicate key in pinned groups")
        require(set(pinned) == set(live), pid + ": group table differs from inventory: "
                f"missing={sorted(set(live) - set(pinned))[:4]} extra={sorted(set(pinned) - set(live))[:4]}")
        require(len(live) == len(set(live)), pid + ": duplicate live key")
        return live

    # ---- parse + compare each builder -------------------------------------
    for pid, (symbol, method, detail_only_page, expected_groups) in EXPECTED.items():
        body = method_body(designs, "private static SettingsShellPage " + method + "(")
        parsed = []
        for m in GROUP_RE.finditer(body):
            caption = m.group(1)
            keys = re.findall(r'"([A-Za-z0-9_]+)"', m.group(2))
            expander = (m.group(3) == "true")
            parsed.append((caption, expander, keys))
        require(len(parsed) > 0, pid + ": parsed zero groups")
        require(body.count("Group(lang.") == len(parsed),
                f"{pid}: {body.count('Group(lang.')} Group(lang.) calls but {len(parsed)} parsed; non-canonical builder")
        require(parsed == expected_groups, f"{pid}: group structure differs from the pinned UI16 layout")
        require(len(parsed) == len(set(caption for caption, _, _ in parsed)),
                pid + ": duplicate group captions on one page")
        require(not any(key for caption, _, keys in parsed for key in keys if key.startswith("navigation:")),
                pid + ": a navigation pseudo-key leaked into a setting group")
        require("NavigationTag" not in body and "Row(tree" not in body,
                pid + ": UI16 groups must contain live rows, not extra per-option navigation rows")
        require("Rows(tree, canReset," in body and "canReset)" in body
                and ("AppendLeftovers(" in body or "DesktopPage(" in body),
                pid + ": builder lost its live rows / reset capability / leftovers guard")
        if detail_only_page:
            require("new SettingsShellPage" in body and "VideoPageText.Caption(" in body,
                    pid + ": video design lost its accessible page title")
        else:
            require("DesktopPage(" in body, pid + ": desktop design lost the empty-group filter/leftovers guard")
        # Common controls must precede every expander.
        seen_expander = False
        for caption, expander, keys in parsed:
            if expander:
                seen_expander = True
            else:
                require(not seen_expander, f"{pid}: ordinary group {caption} follows an expander")
        visible = [g for g in parsed if not g[1]]
        require(len(visible) >= 3, pid + ": fewer than three directly accessible groups")
        require(3 <= len(parsed) <= 8, pid + ": expected a small number of groups")
        require(all(len(keys) >= 2 for _, _, keys in parsed), pid + ": a one-row group was introduced")
        require(all(not k.startswith("Mpv_dummy") for _, _, keys in parsed for k in keys), pid + ": dummy key")
        live = expected_inventory_keys(pid)
        require(sum(len(keys) for _, _, keys in parsed) == len(live),
                pid + ": total rows do not match the live inventory count")

    # ---- captions: 4 reused everywhere; 25 new bilingual with runtime fallback
    lang_files = sorted(LANG.glob("*.json"))
    require(len(lang_files) == 9, f"expected 9 language files, found {len(lang_files)}")
    langs = {p.stem: json.loads(read(p)) for p in lang_files}
    applang_props = set()
    for path in sorted((APP / "Lexicon" / "Language").glob("AppLang*.cs")):
        applang_props |= set(re.findall(r"public string (\w+) \{ get; set; \}", read(path)))
    group_props = {}
    for pid, (_, _, _, groups) in EXPECTED.items():
        for caption, _, _ in groups:
            group_props.setdefault(caption, []).append(pid)
    partial = APP / "Lexicon" / "Language" / "AppLang.SettingsGroups.cs"
    require(partial.exists(), "AppLang.SettingsGroups.cs is missing")
    partial_text = read(partial)
    partial_props = re.findall(r"public string (\w+) \{ get; set; \}", partial_text)
    new_group_props = {p for p in partial_props if p.startswith("ShellGroup")}
    require(len(new_group_props) == 25, f"expected 25 UI16 group properties, got {len(new_group_props)}")
    default_matches = re.findall(
        r'public string (\w+) \{ get; set; \} = "((?:[^"\\]|\\.)*)";', partial_text)
    group_defaults = {name: json.loads('"' + value + '"') for name, value in default_matches}
    require(set(group_defaults) == new_group_props,
            "every UI16 group property must declare an English runtime default")
    non_target = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")
    for caption, pids in sorted(group_props.items()):
        require(caption in applang_props, f"caption AppLang.{caption} does not exist")
        if caption in new_group_props:
            for stem in ("zh-CN", "en-US"):
                value = langs[stem].get(caption)
                require(isinstance(value, str) and value.strip(),
                        f"{stem}: empty or missing authored group caption {caption}")
            for stem in non_target:
                require(stem in langs, f"missing expected language file {stem}")
                require(caption not in langs[stem],
                        f"{stem}: {caption} must be omitted so runtime English fallback applies")
            en = langs["en-US"][caption]
            require(group_defaults[caption] == en,
                    f"C# English default for {caption} differs from en-US: "
                    f"{group_defaults[caption]!r} != {en!r}")
            require(read(APP / "Lexicon" / "Language" / "AppLang.cs").count("RestoreSettingsGroupFallback();") == 1,
                    "AppLang.ApplyJson must restore the bilingual group fallback before overlay")
            require("internal void RestoreSettingsGroupFallback()" in partial_text,
                    "AppLang.SettingsGroups.cs lacks RestoreSettingsGroupFallback")
        else:
            for stem, table in langs.items():
                value = table.get(caption)
                require(isinstance(value, str) and value.strip(),
                        f"{stem}: empty or missing reused group caption {caption}")
        zh = langs["zh-CN"][caption].strip()
        en = langs["en-US"][caption].strip()
        require(zh != en, f"zh-CN/en-US captions are identical for {caption}")
        require(len(zh) <= 8, f"zh-CN caption too long: {caption}={zh!r}")
        require(len(en) <= 28, f"en-US caption too long: {caption}={en!r}")
        require("\n" not in zh and "\n" not in en, f"caption has a line break: {caption}")

    # ---- new partial contains only group-caption resources ----------------
    new_expected = sorted(p for p in group_props if p.startswith("ShellGroup"))
    require(sorted(partial_props) == new_expected,
            "AppLang.SettingsGroups.cs properties differ from the group captions actually used: "
            f"{sorted(set(partial_props) ^ set(new_expected))}")
    require(all(not p.startswith("ShellDesktop") for p in partial_props),
            "UI16 partial must not alter the UI14 ShellDesktop* count")

    total = sum(sum(len(keys) for _, _, keys in groups) for _, _, _, groups in EXPECTED.values())
    require(total == 128, f"expected 29+30+34+35=128 reviewed rows, got {total}")
    all_keys = [k for _, _, _, groups in EXPECTED.values() for _, _, keys in groups for k in keys]
    require(len(all_keys) == len(set(all_keys)) and len(all_keys) == total,
            "the four pages share a key or drop one across pages")
    actions_source = strip_comments(read(SETTINGS / "SettingsPage.Actions.cs"))
    conditional_keys = set()
    for marker in ("private static bool ComputeVisible(", "private static bool ComputeEnabled("):
        conditional_keys |= set(re.findall(r"nameof\(AppSettings\.(\w+)\)\s+when",
                                           method_body(actions_source, marker)))
    require(not (conditional_keys & set(all_keys)),
            "a UI16 row gained a built-in visibility/enablement condition; add explicit coverage: "
            f"{sorted(conditional_keys & set(all_keys))}")
    print("OK: UI16 dense detail groups: "
          "desktop-window 29 in 8 groups (2 expanders), desktop-media 30 in 7 groups, "
          "video-image 34 in 7 groups (3 expanders), video-hdr 35 in 7 groups (4 expanders); "
          f"{total} unique keys; {len(group_props)} captions resolved "
          f"({len(new_group_props)} bilingual runtime defaults + {len(group_props) - len(new_group_props)} reused in 9 languages)")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
