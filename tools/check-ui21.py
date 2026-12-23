#!/usr/bin/env python3
"""UI-21 six desktop detail-page contracts and shared path-editor clipping guard.

Reads the real C# builders and dispatch, the real desktop/playback routing
tables, the live settings inventory (hand-written + generated rows), option
definitions and path/key-capture editor flags, SettingsPage visibility and
reset wiring, OptionEditorFactory/OptionStringControl geometry, and all nine
language files.

The live key sets are not duplicated here: they are reconstructed from the
DesktopPages table and the live inventory. The pinned contract is only the
reviewed UX shape: builder names, group caption properties, direct vs
purpose-specific expander order and exact membership, plus the measured
multi-button width proof that selected the path-row shape.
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
LEXICON = APP / "Lexicon" / "Language"
LANGUAGES = APP / "Languages"
PREFIX = "ShellUi21Group"
NON_TARGET_LANGUAGES = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")

# page id -> (page constant, builder method, title property, [(caption, expander, keys)])
EXPECTED = {
    "appearance": ("DesktopAppearancePage", "BuildDesktopAppearance", "SettingsAppearanceGroup", [
        ("ShellUi21GroupAppearanceTheme", False, ["ThemeType", "AccentColorMode", "AccentColor"]),
        ("ShellUi21GroupAppearanceBackdropFont", False, ["BackdropType", "UiFont"]),
        ("ShellUi21GroupAppearanceControlBar", False, ["PlayerStyle", "ControlBarLayout"]),
        ("ShellUi21GroupAppearanceMpvOverlay", True,
         ["Mpv_backdrop_type", "Mpv_osc", "Mpv_force_rgba_osd_rendering"]),
    ]),
    "desktop-input": ("DesktopInputPage", "BuildDesktopInput", "SectionGenWindowInput", [
        ("ShellUi21GroupInputKeyboard", False,
         ["InputIme", "Mpv_input_ar_delay", "Mpv_input_ar_rate", "Mpv_input_right_alt_gr"]),
        ("ShellUi21GroupInputPointer", False,
         ["Mpv_input_cursor", "Mpv_input_doubleclick_time", "Mpv_input_dragging_deadzone",
          "Mpv_input_builtin_drag_and_drop", "Mpv_input_builtin_dragging"]),
        ("ShellUi21GroupInputMpvCapture", True,
         ["Mpv_input_vo_keyboard", "Mpv_input_media_keys", "Mpv_input_cursor_passthrough"]),
        ("ShellUi21GroupInputTouchWheel", True,
         ["Mpv_input_preprocess_wheel", "Mpv_input_tablet_emulate_mouse",
          "Mpv_input_touch_emulate_mouse", "Mpv_native_touch"]),
        ("ShellUi21GroupInputKeyBuffer", True,
         ["Mpv_input_key_fifo_size", "Mpv_native_keyrepeat"]),
    ]),
    "desktop-playback": ("DesktopPlaybackPage", "BuildDesktopPlayback", "ShellDesktopPlaybackCaption", [
        ("ShellUi21GroupPlaybackPause", False,
         ["Mpv_pause", "Mpv_keep_open_pause", "Mpv_stop_playback_on_init_failure"]),
        ("ShellUi21GroupPlaybackSchedule", False,
         ["Mpv_play_direction", "Mpv_shuffle", "Mpv_priority"]),
        ("ShellUi21GroupPlaybackResume", False,
         ["Mpv_resume_playback_check_mtime", "Mpv_save_watch_history", "Mpv_watch_history_path"]),
        ("ShellUi21GroupPlaybackRenderSeek", True,
         ["Mpv_force_render", "Mpv_frames", "Mpv_hr_seek_demuxer_offset", "Mpv_sstep"]),
        ("ShellUi21GroupPlaybackHistoryDetails", True,
         ["Mpv_ignore_path_in_watch_later_config", "Mpv_rebase_start_time",
          "Mpv_write_filename_in_watch_later_config"]),
    ]),
    "desktop-encoding": ("DesktopEncodingPage", "BuildDesktopEncoding", "SectionGenGeneralEncoding", [
        ("ShellUi21GroupEncodingVideo", False, ["Mpv_ovc", "Mpv_ovcopts"]),
        ("ShellUi21GroupEncodingAudio", False, ["Mpv_oac", "Mpv_oacopts"]),
        ("ShellUi21GroupEncodingContainer", False, ["Mpv_of", "Mpv_ofopts"]),
        ("ShellUi21GroupEncodingMetadata", True,
         ["Mpv_ocopy_metadata", "Mpv_oremove_metadata", "Mpv_oset_metadata", "Mpv_orawts"]),
    ]),
    "desktop-colour-gpu": ("DesktopColourGpuPage", "BuildDesktopColourGpu", "ShellDesktopColourGpuCaption", [
        ("ShellUi21GroupColorManagement", False,
         ["Mpv_use_embedded_icc_profile", "Mpv_sdr_adjust_gamma",
          "Mpv_treat_srgb_as_power22", "Mpv_error_diffusion"]),
        ("ShellUi21GroupColorGpuOutput", False,
         ["Mpv_corner_rounding", "Mpv_d3d11va_zero_copy", "Mpv_scaler_resizes_only"]),
        ("ShellUi21GroupColorDetails", True,
         ["Mpv_temporal_dither", "Mpv_temporal_dither_period", "Mpv_allow_delayed_peak_detect"]),
        ("ShellUi21GroupColorGpuBackendDetails", True,
         ["Mpv_fbo_format", "Mpv_libplacebo_opts", "Mpv_spirv_compiler"]),
    ]),
    "desktop-config": ("DesktopConfigPage", "BuildDesktopConfig", "ShellDesktopConfigCaption", [
        ("ShellUi21GroupConfigFiles", False,
         ["Mpv_config", "Mpv_include", "Mpv_use_filedir_conf"]),
        ("ShellUi21GroupConfigProfiles", False,
         ["Mpv_profile", "Mpv_load_auto_profiles", "Mpv_reset_on_next_file"]),
        ("ShellUi21GroupConfigScripts", False,
         ["Mpv_scripts", "Mpv_script_opts", "Mpv_msg_level"]),
        ("ShellUi21GroupConfigBuiltinLoaders", True,
         ["Mpv_load_commands", "Mpv_load_console", "Mpv_load_context_menu",
          "Mpv_load_positioning", "Mpv_load_scripts", "Mpv_load_select",
          "Mpv_load_stats_overlay", "Mpv_load_unsafe_playlists"]),
        ("ShellUi21GroupConfigRunMode", True,
         ["Mpv_player_operation_mode", "Mpv_idle"]),
    ]),
}
EXPECTED_DESKTOP_COUNTS = {
    "appearance": 10, "desktop-window": 29, "desktop-pip": 7, "desktop-input": 18,
    "desktop-system": 7, "desktop-application": 7, "desktop-playback": 16,
    "desktop-media": 30, "desktop-encoding": 10, "desktop-colour-gpu": 13,
    "desktop-config": 19,
}
EXPECTED_PLAYBACK_COUNTS = {
    "playback-controls": 9, "playback-seeking": 3, "playback-preview": 3,
    "playback-playlist": 6, "playback-storage": 2, "playback-reverse": 2,
    "playback-tracks": 6,
}
EXPECTED_PATH_OPTION_KEYS = {
    "ScreenshotDirectory", "IccProfile", "IccCacheDir", "OsdFontsDir",
    "WatchLaterDir", "GpuShaderCacheDir", "CookiesFile", "SubFontFile",
}
EXPECTED_SHELL_PATH_KEYS = {
    "ScreenshotDirectory", "IccProfile", "IccCacheDir", "OsdFontsDir",
    "WatchLaterDir", "GpuShaderCacheDir", "SubFontFile", "CookiesFile",
}
# UI22 moved HTTP (and its CookiesFile path row) into the shared Shell, so
# there is no remaining classic-only path exception. Keep the subtraction
# explicit: a future classic host still would not exercise OptionEditorFactory.
CLASSIC_ONLY_PATH_KEYS = set()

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


def parse_record_table(source, name, consts):
    match = re.search(name + r"\s*=\s*\[(.*?)\n    \];", source, re.S)
    require(match is not None, f"cannot parse {name} table")
    table = {}
    for chunk in re.split(r"\bnew\(", match.group(1))[1:]:
        head = chunk.split(",", 1)[0].strip()
        pid = consts.get(head, head)
        table[pid] = re.findall(r'"([A-Za-z0-9_]+)"', chunk)
    return table


def option_flags(all_options_source):
    flags = {}
    lines = all_options_source.splitlines()
    key_re = re.compile(r'Key\s*=\s*nameof\((?:AppContext\.)?AppSetting\.(\w+)\)')
    i = 0
    while i < len(lines):
        match = key_re.search(lines[i])
        if not match:
            i += 1
            continue
        key = match.group(1)
        block = []
        j = i
        while j < len(lines) and j < i + 150:
            if j > i and key_re.search(lines[j]):
                break
            block.append(lines[j])
            j += 1
        blob = "\n".join(block)
        flags[key] = {
            "pick_folder": "PickFolder = true" in blob,
            "pick_file": "PickFile = true" in blob,
            "open_folder": "OpenFolder = true" in blob,
            "key_capture": "KeyCaptureEditable = true" in blob,
            "string": "Type = OptionType.String" in blob,
        }
        i = j
    return flags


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
    string_xaml = read(SETTINGS / "Controls" / "OptionStringControl.xaml")
    string_code = strip_comments(read(SETTINGS / "Controls" / "OptionStringControl.xaml.cs"))
    action_xaml = read(SETTINGS / "Controls" / "OptionActionControl.xaml")
    styles = read(APP / "Styles" / "Styles.xaml")
    layout_source = strip_comments(read(SHELL / "SettingsShellRowLayout.cs"))
    shortcut_actions = read(SETTINGS / "SettingsPage.Actions.Shortcuts.cs")

    # ---- dispatch through the real shared-Shell design entry --------------
    design_for = method_body(designs, "internal static string? DesignFor(")
    build = method_body(designs, "internal static SettingsShellPage? Build(")
    for pid, (symbol, method, _, _) in EXPECTED.items():
        require(f"SettingsBrowsePages.{symbol} => SettingsBrowsePages.{symbol}" in design_for,
                f"{pid}: missing explicit DesignFor mapping to the shared Shell")
        require(f"SettingsBrowsePages.{symbol} => {method}(lang, tree, leafRows, canReset)" in build,
                f"{pid}: missing Build switch arm to {method}")
    # Preserved pages/families must keep their existing explicit routes.
    for preserved in ("DesktopWindowPage", "DesktopMediaPage", "DesktopPipPage",
                      "DesktopSystemPage", "DesktopApplicationPage", "VideoDecodePage",
                      "VideoOutputPage", "VideoImagePage", "VideoScalePage", "VideoHdrPage",
                      "VideoSyncPage", "VideoScreenshotPage"):
        require(f"SettingsBrowsePages.{preserved} => SettingsBrowsePages.{preserved}" in design_for,
                f"existing DesignFor mapping was removed: {preserved}")
    require("_ when SettingsBrowsePages.IsSemanticPage(groupKey) => groupKey" in design_for
            and "BuildSemanticDetail(design, tree, leafRows, canReset)" in build,
            "the unrelated semantic-page fallback was changed")
    require("_ => null" in design_for, "classic fallback arm was removed")
    require("DesktopWindowPage => BuildDesktopWindow" in build
            and "DesktopMediaPage => BuildDesktopMedia" in build
            and "DesktopPipPage => BuildDesktopPip" in build
            and "DesktopSystemPage => BuildDesktopSystem" in build
            and "DesktopApplicationPage => BuildDesktopApplication" in build,
            "preserved desktop builders are no longer dispatched")

    # ---- authoritative live desktop/playback routing tables ----------------
    consts = dict(re.findall(r'internal const string (\w+(?:Page|Group))\s*=\s*"([^"]+)";', browse))
    desktop_table = parse_record_table(browse, "DesktopPages", consts)
    playback_table = parse_record_table(browse, "PlaybackPages", consts)
    for pid, (symbol, _, _, _) in EXPECTED.items():
        require(consts.get(symbol) == pid,
                f"{symbol}: stable desktop page id drifted ({consts.get(symbol)!r} vs {pid!r})")
    require(list(desktop_table) == list(EXPECTED_DESKTOP_COUNTS),
            f"DesktopPages table order/id changed: {list(desktop_table)}")
    require({pid: len(keys) for pid, keys in desktop_table.items()} == EXPECTED_DESKTOP_COUNTS,
            "desktop page key counts changed: "
            f"{ {pid: len(keys) for pid, keys in desktop_table.items()} }")
    require(list(playback_table) == list(EXPECTED_PLAYBACK_COUNTS),
            f"PlaybackPages table order/id changed: {list(playback_table)}")
    require({pid: len(keys) for pid, keys in playback_table.items()} == EXPECTED_PLAYBACK_COUNTS,
            "playback short-page key counts changed: "
            f"{ {pid: len(keys) for pid, keys in playback_table.items()} }")

    with tempfile.TemporaryDirectory() as temp:
        inventory_path = Path(temp) / "inventory.json"
        subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                        "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
        inv = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
    rows = inv["rows"]
    by_key = {row["key"]: row for row in rows}
    require(len(by_key) == len(rows), "duplicate inventory keys prevent a full-key proof")

    all_desktop = [key for keys in desktop_table.values() for key in keys]
    require(len(all_desktop) == 166 and len(set(all_desktop)) == 166,
            "the eleven desktop pages must cover 166 unique live keys")
    require(all(key in by_key for key in all_desktop),
            "a DesktopPages key is missing from the live inventory: "
            f"{sorted(set(all_desktop) - set(by_key))[:4]}")
    require(all(by_key[key].get("browse_category") == "desktop" for key in all_desktop),
            "a DesktopPages key is no longer routed to the desktop category")
    all_playback = [key for keys in playback_table.values() for key in keys]
    require(len(all_playback) == 31 and len(set(all_playback)) == 31,
            "the seven playback short pages must cover 31 unique live keys")
    require(all(key in by_key for key in all_playback),
            "a PlaybackPages key is missing from the live inventory: "
            f"{sorted(set(all_playback) - set(by_key))[:4]}")
    require(all(by_key[key].get("browse_category") == "playback" for key in all_playback),
            "a PlaybackPages key is no longer routed to the playback category")

    # ---- parse every regrouped builder and prove full key coverage ---------
    parsed_all = {}
    all_target_keys = []
    for pid, (symbol, method, title_prop, expected_groups) in EXPECTED.items():
        body = method_body(designs, "private static SettingsShellPage " + method + "(")
        parsed = []
        for match in GROUP_RE.finditer(body):
            caption = match.group(1)
            keys = re.findall(r'"([A-Za-z0-9_]+)"', match.group(2))
            expander = match.group(3) == "true"
            parsed.append((caption, expander, keys))
        require(len(parsed) > 0, f"{pid}: parsed zero groups")
        require(body.count("Group(lang.") == len(parsed),
                f"{pid}: non-canonical group call not parseable by the UI21 contract")
        require(f"return DesktopPage(lang.{title_prop}, groups, leafRows, canReset);" in body,
                f"{pid}: page title/DesktopPage leftover guard is missing or changed")
        require("new SettingsShellGroup" not in body and "new()" not in body,
                f"{pid}: UI21 groups must use the canonical Group(...) helper")
        require("NavigationTag" not in body and "Row(tree" not in body and "One(" not in body
                and "CustomContent" not in body and "wide:" not in body,
                f"{pid}: an unexpected navigation/single-item/custom row was introduced")
        require("typeof" not in body and "Setting = option" in designs,
                f"{pid}: builder stopped using the shared row factory")

        require(parsed == expected_groups,
                f"{pid}: group caption/expander/key membership differs from the reviewed UI21 layout: {parsed!r}")
        require(len(parsed) == len({caption for caption, _, _ in parsed}),
                f"{pid}: duplicate group caption on one page")
        require(all(len(keys) >= 2 for _, _, keys in parsed),
                f"{pid}: a one-row group was introduced")
        seen_expander = False
        for caption, expander, keys in parsed:
            seen_expander |= expander
            require(not seen_expander or expander,
                    f"{pid}: an ordinary group must precede every purpose-specific expander")
            require(set(keys) - {"AccentColor"},
                    f"{pid}: group {caption} has no always-visible anchor row")
        flat = [key for _, _, keys in parsed for key in keys]
        require(len(flat) == len(set(flat)), f"{pid}: a key is rendered more than once")
        live = desktop_table[pid]
        require(set(flat) == set(live),
                f"{pid}: rendered key set differs from live DesktopPages routing: "
                f"missing={sorted(set(live) - set(flat))[:4]} extra={sorted(set(flat) - set(live))[:4]}")
        require(len(flat) == len(live),
                f"{pid}: rendered count differs from live DesktopPages routing")
        parsed_all[pid] = parsed
        all_target_keys.extend(flat)
    require(len(all_target_keys) == 86 and len(set(all_target_keys)) == 86,
            "the six regrouped desktop pages must cover 86 unique keys")
    used_props = {caption for parsed in parsed_all.values() for caption, _, _ in parsed}
    require(len(used_props) == 27, f"expected 27 distinct UI21 captions, got {len(used_props)}")

    # Appearance's custom-accent row is the only conditional row; its group
    # keeps AccentColorMode/ThemeType always visible so it never becomes empty.
    first_group = parsed_all["appearance"][0]
    require("AccentColor" in first_group[2] and "AccentColorMode" in first_group[2],
            "AccentColor must stay grouped with its AccentColorMode condition anchor")
    require("ThemeType" in first_group[2],
            "the appearance group needs an always-visible theme anchor")

    # ---- short playback pages stay one uncaptioned group each, not split ----
    semantic_body = method_body(designs, "private static SettingsShellPage BuildSemanticDetail(")
    require(semantic_body.count("new()") == 1
            and "Caption = string.Empty" in semantic_body
            and "Items = Rows(tree, canReset, page.Keys)" in semantic_body
            and "AppendLeftovers(groups" in semantic_body,
            "short playback/audio/subtitle pages must keep one uncaptioned group (no fragmentation)")

    # ---- dynamic conditions/enable/warnings from the real rule methods ------
    target_set = set(all_target_keys)
    visible_body = method_body(actions, "private static bool ComputeVisible(")
    visible_conditions = set(re.findall(r'nameof\(AppSettings\.(\w+)\)\s+when', visible_body))
    require(visible_conditions & target_set == {"AccentColor"},
            "desktop UI21 visibility conditions changed/widened: "
            f"{sorted(visible_conditions & target_set)}")
    require('nameof(AppSettings.AccentColor) when s.AccentColorMode != "custom" => false' in visible_body,
            "AccentColor custom-mode visibility rule changed")
    enabled_body = method_body(actions, "private static bool ComputeEnabled(")
    enabled_conditions = set(re.findall(r'nameof\(AppSettings\.(\w+)\)\s+when', enabled_body))
    require(not (enabled_conditions & target_set),
            f"a regrouped desktop row gained an enablement condition: {sorted(enabled_conditions & target_set)}")
    warning_body = method_body(actions, "private static string? ComputeWarning(")
    warning_conditions = set(re.findall(r'nameof\(AppSettings\.(\w+)\)\s+when', warning_body))
    require(not (warning_conditions & target_set),
            f"a regrouped desktop row gained a warning rule: {sorted(warning_conditions & target_set)}")
    require('nameof(AppSettings.SavePositionOnQuit) when !s.ResumePlayback' in warning_body,
            "the existing resume warning rule was removed")

    # ---- search/back/visibility/reset wiring stays on original options ------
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
    require("var editor = OptionEditorFactory.Create(setting);" in row_source
            and "Editor = editor;" in row_source,
            "shared rows no longer use OptionEditorFactory for the original Option control")

    # ---- shared path editor: measured 360-DIP clipping guard ----------------
    require("InlineEditorMaxWidth = 360;" in layout_source,
            "SettingsShellRowLayout.InlineEditorMaxWidth drifted from 360; re-measure the path editor")
    s_match = re.search(r'x:Key="MpvSpaceS">(\d+)<', styles)
    require(s_match, "cannot read MpvSpaceS resource")
    space_s = int(s_match.group(1))
    require("ColumnSpacing=" not in string_xaml and 'x:Name="Actions"' in string_xaml
            and 'Actions.Visibility = _pathMode || newValue.KeyCaptureEditable' in string_code,
            "hidden actions must not reserve a gap to the right of a text field")
    require("GridUnitType.Star" in string_code and 'Width="260"' not in string_xaml.split('<TextBox')[1],
            "path input and its display button must flex with available space")
    input_col = re.search(r'x:Name="InputColumn"\s+Width="(\d+)"', string_xaml)
    open_min = re.search(r'x:Name="OpenButton"[^>]*?MinWidth="(\d+)"', string_xaml, re.S)
    browse_min = re.search(r'x:Name="BrowseButton"[^>]*?MinWidth="(\d+)"', string_xaml, re.S)
    reset_min = re.search(r'x:Name="ResetButton"[^>]*?MinWidth="(\d+)"', string_xaml, re.S)
    margin = re.search(r'Grid\.Column="1"\s+Margin="(\d+),0,0,0"', string_xaml)
    require(all((input_col, open_min, browse_min, reset_min, margin)),
            "OptionStringControl fixed widths/margin changed; re-measure the path editor")
    require('Spacing="{StaticResource MpvSpaceS}"' in string_xaml, "action spacing changed")
    require("_committedText = InputBox.Text;" in string_code
            and re.search(r"if \(text == _committedText\).*?return true;.*?Validate\(\).*?Setter\?\.Invoke\(text\);\s*_committedText = text;", string_code, re.S),
            "focus-only visits must not persist text or repeat an Enter commit")
    field = int(input_col.group(1))
    open_w = int(open_min.group(1))
    browse_w = int(browse_min.group(1))
    reset_w = int(reset_min.group(1))
    left_margin = int(margin.group(1))
    inline_cap = 360
    plain_width = field
    key_capture_width = field + left_margin + reset_w
    path_width = field + left_margin + open_w + space_s + browse_w
    require(plain_width <= inline_cap,
            f"plain string editor no longer fits inline (measured {plain_width} > {inline_cap})")
    require(key_capture_width <= inline_cap,
            f"key-capture Reset no longer fits inline (measured {key_capture_width} > {inline_cap})")
    require(path_width > inline_cap,
            f"path editor width assumption changed (measured {path_width} <= {inline_cap})")
    require("newValue.PickFolder || newValue.PickFile ? Visibility.Visible : Visibility.Collapsed" in string_code
            and "newValue.OpenFolder ? Visibility.Visible : Visibility.Collapsed" in string_code
            and "newValue.KeyCaptureEditable ? Visibility.Visible : Visibility.Collapsed" in string_code,
            "OptionStringControl no longer shows Browse/Open/Reset for the measured option flags")

    require("_ when option.Key == nameof(mpv_winui.AppContext.AppSetting.ScreenshotDirectory) => RowShape.Wide"
            in factory_source,
            "ScreenshotDirectory full-width editor shape was removed (UI20 regression)")
    path_arm = re.search(
        r"_ when option\.PickFolder \|\| option\.PickFile \|\| option\.OpenFolder\s*=>\s*RowShape\.Wide",
        factory_source)
    require(path_arm, "the shared path editor is not given the full-width shape")
    require("_ => RowShape.Inline" in factory_source
            and "OptionType.String => RowShape.Wide" not in factory_source
            and "OptionType.String => RowShape.FullRow" not in factory_source
            and "_ => RowShape.Wide" not in factory_source,
            "string rows were blanket-widened instead of only the measured path editors")
    require("OptionType.String => new OptionStringControl()" in factory_source
            and "OptionType.Boolean => new OptionBooleanControl()" in factory_source
            and "OptionType.StringList => new OptionStringListControl()" in factory_source,
            "OptionEditorFactory lost an original editor mapping")
    require(factory_source.find("ScreenshotDirectory") < path_arm.start(),
            "ScreenshotDirectory explicit UI20 arm must stay before the generic path arm")

    # ---- real option flags and path rollup for desktop / playback -----------
    options_source = ""
    for path in sorted(SETTINGS.glob("SettingsPage.Options*.cs")):
        options_source += "\n" + strip_comments(read(path))
    flags = option_flags(options_source)
    path_keys = {key for key, flag in flags.items()
                 if flag["pick_folder"] or flag["pick_file"] or flag["open_folder"]}
    require(path_keys == EXPECTED_PATH_OPTION_KEYS,
            "path-mode option definitions changed; re-audit the multi-button rows: "
            f"{sorted(path_keys ^ EXPECTED_PATH_OPTION_KEYS)}")
    for key in path_keys:
        flag = flags[key]
        require(flag["open_folder"] and (flag["pick_folder"] or flag["pick_file"]),
                f"{key}: path row no longer combines a picker with Open")
        require(not flag["key_capture"],
                f"{key}: path row unexpectedly also shows the key-capture Reset button")
    require(path_keys & target_set == set(),
            "a regrouped UI21 desktop page unexpectedly contains a path editor; re-check the grouping")
    playback_path_keys = path_keys & set(all_playback)
    require(playback_path_keys == {"WatchLaterDir"},
            f"playback short pages path editor set changed: {sorted(playback_path_keys)}")
    require("WatchLaterDir" in playback_table["playback-storage"],
            "WatchLaterDir is no longer on the playback-storage page")
    cookie_at = browse.find('"CookiesFile"')
    require(cookie_at >= 0 and '=> "http"' in browse[cookie_at:cookie_at + 200],
            "CookiesFile network routing changed; re-check whether it entered the shared Shell")
    require("NetworkHttpPage => NetworkHttpPage" in design_for,
            "UI22's shared-Shell http route was removed; re-audit CookiesFile's path editor")
    require(EXPECTED_SHELL_PATH_KEYS == path_keys - CLASSIC_ONLY_PATH_KEYS,
            "designed-shell path editor set drifted from the measured rollup")
    # Every designed path row goes through SettingsShellRowControl.AddEditor ->
    # OptionEditorFactory.ShapeFor; the classic list and key-capture rows skip it.
    require("var shape = wide ? OptionEditorFactory.RowShape.Wide : OptionEditorFactory.ShapeFor(setting);"
            in row_source,
            "shared row no longer selects its editor shape through OptionEditorFactory.ShapeFor")
    require("case OptionEditorFactory.RowShape.Wide:" in row_source
            and "EditorHost.MaxWidth = SettingsShellRowLayout.InlineEditorMaxWidth;" in row_source
            and "EditorHost.MaxWidth = double.PositiveInfinity;" in row_source,
            "shared row inline cap / wide or stacked uncapped layout was removed")
    require("KeyCaptureEditable = true" in shortcut_actions and "Type = OptionType.String" in shortcut_actions,
            "dynamic shortcut rows no longer use the key-capture string editor")
    # Same-class multi-button controls: two action buttons 120+8+120=248 fits;
    # the shell wraps action buttons in SettingsFlowPanel; shader list is Wide
    # with a star path column and three small icon buttons.
    action_a = re.search(r'x:Name="ActionButton"[^>]*?MinWidth="(\d+)"', action_xaml, re.S)
    action_b = re.search(r'x:Name="SecondaryActionButton"[^>]*?MinWidth="(\d+)"', action_xaml, re.S)
    require(action_a and action_b, "OptionActionControl two-button widths changed; re-measure")
    action_widths = [int(action_a.group(1)), int(action_b.group(1))]
    require(len(action_widths) == 2 and sum(action_widths) + space_s <= inline_cap,
            "OptionActionControl two-button row no longer fits inline")
    require("_actionButtonsPanel = new SettingsFlowPanel" in row_source,
            "shared action buttons no longer wrap through SettingsFlowPanel")
    require("OptionType.Layout or OptionType.MultiList or OptionType.ShaderList => RowShape.Wide" in factory_source,
            "shader/list editors lost their existing full-width shape")

    # ---- 27 bilingual captions: C# defaults, zh/en, seven omit ------------
    partial_path = LEXICON / "AppLang.Ui21Groups.cs"
    require(partial_path.exists(), "AppLang.Ui21Groups.cs is missing")
    partial_text = read(partial_path)
    applang = read(LEXICON / "AppLang.cs")
    declared_list = re.findall(r"public string (\w+) \{ get; set; \}", partial_text)
    declared = set(declared_list)
    require(len(declared_list) == len(declared) == 27,
            "AppLang.Ui21Groups.cs must declare exactly 27 unique properties")
    require(all(p.startswith(PREFIX) for p in declared),
            "UI21 partial contains a property outside the ShellUi21Group family")
    require(declared == used_props,
            "UI21 partial properties differ from captions used by the six builders: "
            f"{sorted(used_props ^ declared)}")
    defaults_match = re.findall(
        r'public string (\w+) \{ get; set; \} = "((?:[^"\\]|\\.)*)";', partial_text)
    group_defaults = {name: json.loads('"' + value + '"') for name, value in defaults_match}
    require(set(group_defaults) == declared,
            "every UI21 property must declare an English runtime default")
    require("internal void RestoreUi21GroupFallback()" in partial_text,
            "AppLang.Ui21Groups.cs lacks RestoreUi21GroupFallback")
    restore_body = method_body(partial_text, "internal void RestoreUi21GroupFallback()")
    for prop in declared:
        require(f"{prop} = defaults.{prop};" in restore_body,
                f"RestoreUi21GroupFallback omits {prop}")
    require(applang.count("RestoreUi21GroupFallback();") == 1,
            "AppLang.ApplyJson must restore the UI21 family exactly once before overlay")
    order_markers = [
        "RestoreSettingsGroupFallback();", "RestoreSettingsDetailGroupFallback();",
        "RestoreUi18GroupFallback();", "RestoreUi19Fallback();",
        "RestoreUi20GroupFallback();", "RestoreUi21GroupFallback();",
        "var map = WritablePropertyMap();",
    ]
    positions = [applang.find(m) for m in order_markers]
    require(all(p >= 0 for p in positions) and positions == sorted(positions),
            "the UI16..UI21 restores must run in order before ApplyJson overlays the file")

    lang_files = sorted(LANGUAGES.glob("*.json"))
    require(len(lang_files) == 9, f"expected 9 language files, found {len(lang_files)}")
    raw_langs = {p.stem: p.read_bytes() for p in lang_files}
    for stem in ("en-US", "zh-CN"):
        require(raw_langs[stem].startswith(b"\xef\xbb\xbf") and b"\r" not in raw_langs[stem],
                f"{stem}.json must keep its UTF-8 BOM + LF encoding")
    require(not partial_path.read_bytes().startswith(b"\xef\xbb\xbf")
            and b"\r" not in partial_path.read_bytes(),
            "AppLang.Ui21Groups.cs must stay UTF-8 without BOM and LF")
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
    require(len({langs["en-US"][p] for p in declared}) == 27, "English UI21 captions contain duplicates")
    require(len({langs["zh-CN"][p] for p in declared}) == 27, "Chinese UI21 captions contain duplicates")
    for stem in NON_TARGET_LANGUAGES:
        require(not any(str(k).startswith(PREFIX) for k in langs[stem]),
                f"{stem}: must not carry any UI21 caption copy")
    loc_checker = read(ROOT / "tools" / "check-localization.py")
    require("UI21_BILINGUAL_GROUP_KEYS = frozenset({" in loc_checker
            and "AppLang.Ui21Groups.cs" in loc_checker
            and all(f'"{prop}"' in loc_checker for prop in declared),
            "check-localization.py does not pin the exact UI21 family/partial")
    require("UI20_BILINGUAL_GROUP_KEYS" in loc_checker and "UI16_BILINGUAL_GROUP_KEYS" in loc_checker,
            "a prior localization fallback family was removed")

    # ---- summary -----------------------------------------------------------
    summaries = []
    total_direct = 0
    total_folded = 0
    for pid in EXPECTED:
        groups = parsed_all[pid]
        direct = sum(len(keys) for _, exp, keys in groups if not exp)
        folded = sum(len(keys) for _, exp, keys in groups if exp)
        total_direct += direct
        total_folded += folded
        summaries.append(f"{pid} {EXPECTED_DESKTOP_COUNTS[pid]} in {len(groups)} groups "
                         f"({sum(1 for _, exp, _ in groups if exp)} expanders)")
    print("UI21 OK: " + "; ".join(summaries)
          + f"; 86 unique keys; {total_direct} direct / {total_folded} folded rows; "
            f"27 bilingual runtime captions; preferred path width={path_width} DIP > cap={inline_cap} -> Wide; "
            f"key capture={key_capture_width} DIP stays inline; conditions/reset/search intact")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
