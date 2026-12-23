#!/usr/bin/env python3
"""UI-18 screen-display and shortcut detail contracts.

The checker reads the real builders, stable routing helpers, live inventory,
input.conf parser/rebind source and all nine language files. The 62 OSD keys
come from the live inventory and every one must appear exactly once in the six
reviewed groups. Shortcut input is the four real generated rows; dynamic pages
must be built from live Shortcut rows and ShortcutGroupKey, never a static key
list or a pinned row count.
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
LAYOUT = SETTINGS / "Layout"
LEXICON = APP / "Lexicon" / "Language"
LANGUAGES = APP / "Languages"
NON_TARGET_LANGUAGES = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")

# Author-reviewed captions. English is the C# default; zh-CN is authored.
UI18_CAPTIONS = {
    "ShellUi18GroupOsdSeekHints": ("Seeking & hints", "跳转与提示"),
    "ShellUi18GroupOsdProgressScale": ("Progress bar & scaling", "进度条与缩放"),
    "ShellUi18GroupOsdStartupMessage": ("Startup message", "启动消息"),
    "ShellUi18GroupOsdTextInfo": ("Text & information", "文字与信息"),
    "ShellUi18GroupOsdTextColors": ("Text colors", "文字颜色"),
    "ShellUi18GroupOsdOutlineSelection": ("Outline & selection", "轮廓与选中项"),
    "ShellUi18GroupOsdBasicMetadata": ("Basic display", "基本显示"),
    "ShellUi18GroupOsdMediaTypes": ("Media types", "媒体类型"),
    "ShellUi18GroupOsdAutohideDetails": ("Auto-hide details", "自动隐藏细节"),
    "ShellUi18GroupOsdTextLayout": ("Text layout", "文字排版"),
    "ShellUi18GroupOsdFontShaping": ("Fonts & shaping", "字体与字形"),
    "ShellUi18GroupOsdProgressBar": ("Progress bar", "进度条"),
    "ShellUi18GroupOsdTextStatus": ("Text & status", "文字与状态"),
    "ShellUi18GroupOsdCacheCleanup": ("Cache & cleanup", "缓存与清理"),
}

# page id -> (constant symbol, builder, title expression, section id, groups)
# groups: (caption reference, expander, ordered keys). The six pages total 62
# unique live inventory rows; positions (5) stays one uncaptioned short page.
EXPECTED_OSD = {
    "osd-behavior": (
        "OsdBehaviorPage", "BuildOsdBehavior", "Title = lang.SectionOsdBehavior",
        "SectionOsdBehavior",
        [
            ("lang.ShellUi18GroupOsdSeekHints", False,
             ["OsdOnSeek", "OsdDuration", "TestOsdMessage"]),
            ("lang.ShellUi18GroupOsdProgressScale", False,
             ["OsdBarWidth", "OsdBarHeight", "OsdScaleByWindow"]),
            ("lang.ShellUi18GroupOsdStartupMessage", False,
             ["ShowOsdPlayingMsg", "OsdPlayingMsg", "OsdPlayingMsgDuration"]),
        ],
    ),
    "osd-appearance": (
        "OsdAppearancePage", "BuildOsdAppearance", "Title = lang.SectionOsdAppearance",
        "SectionOsdAppearance",
        [
            ("lang.ShellUi18GroupOsdTextInfo", False,
             ["OsdFontSize", "OsdFont", "OsdLevel", "OsdFractions"]),
            ("lang.ShellUi18GroupOsdTextColors", False,
             ["OsdColor", "OsdOutlineColor", "OsdBackColor"]),
            ("lang.ShellUi18GroupOsdOutlineSelection", True,
             ["OsdOutlineSize", "OsdBlur", "OsdSelectedColor", "OsdSelectedOutlineColor"]),
        ],
    ),
    "osd-text": (
        "OsdTextPage", "BuildOsdText", "Title = lang.SectionOsdText",
        "SectionOsdText",
        [
            ("lang.ShellUi18GroupOsdTextLayout", False,
             ["OsdScale", "OsdSpacing", "OsdBold", "OsdItalic", "OsdJustify", "OsdShadowOffset"]),
            ("lang.ShellUi18GroupOsdFontShaping", True,
             ["OsdFontsDir", "OsdFontProvider", "OsdShaper"]),
        ],
    ),
    "osd-position": (
        "OsdPositionPage", "BuildOsdPosition", "Title = lang.SectionOsdPosition",
        "SectionOsdPosition",
        [
            ("string.Empty", False,
             ["OsdAlignX", "OsdAlignY", "OsdMarginX", "OsdMarginY", "OsdMarginYOffset"]),
        ],
    ),
    "osd-metadata": (
        "OsdMetadataPage", "BuildOsdMetadata", "Title = lang.SectionOsdMetadata",
        "SectionOsdMetadata",
        [
            ("lang.ShellUi18GroupOsdBasicMetadata", False,
             ["MetadataOsdEnabled", "MetadataOsdAutohideTimeout", "MetadataOsdShowChapter",
              "MetadataOsdShowAlbumTrack", "MetadataOsdMessageMaxLength"]),
            ("lang.ShellUi18GroupOsdMediaTypes", False,
             ["MetadataOsdEnableForVideo", "MetadataOsdEnableForAudio",
              "MetadataOsdEnableForAudioWithAlbumArt", "MetadataOsdEnableForImage"]),
            ("lang.ShellUi18GroupOsdAutohideDetails", True,
             ["MetadataOsdAutohideForAudio", "MetadataOsdAutohideForAudioWithAlbumArt",
              "MetadataOsdAutohideStatusTimeout"]),
        ],
    ),
    "osd-options": (
        "OsdOptionsPage", "BuildOsdOptions", "Title = lang.SectionGenOsd",
        "SectionGenOsd",
        [
            ("lang.ShellUi18GroupOsdProgressBar", False,
             ["Mpv_osd_bar", "Mpv_osd_bar_align_x", "Mpv_osd_bar_align_y",
              "Mpv_osd_bar_marker_min_size", "Mpv_osd_bar_marker_scale",
              "Mpv_osd_bar_marker_style", "Mpv_osd_bar_outline_size"]),
            ("lang.ShellUi18GroupOsdTextStatus", False,
             ["Mpv_osd_border_style", "Mpv_osd_msg1", "Mpv_osd_msg2", "Mpv_osd_msg3",
              "Mpv_osd_playlist_entry", "Mpv_osd_status_msg"]),
            ("lang.ShellUi18GroupOsdCacheCleanup", True,
             ["Mpv_osd_bitmap_max_size", "Mpv_osd_glyph_limit", "Mpv_osd_prune_delay"]),
        ],
    ),
}

EXPECTED_SHORTCUT_INPUT = [
    "Mpv_input_builtin_bindings", "Mpv_input_commands",
    "Mpv_input_conf", "Mpv_input_default_bindings",
]

SHORTCUT_PAGES = (
    ("ShortcutPlaybackPage", "shortcuts-playback", "BuildShortcutDynamic(lang, tree, leafRows, canReset, lang.ShortcutSectionPlayback)"),
    ("ShortcutMediaPage", "shortcuts-media", "BuildShortcutDynamic(lang, tree, leafRows, canReset, lang.SettingsShortcutMediaGroup)"),
    ("ShortcutToolsPage", "shortcuts-tools", "BuildShortcutDynamic(lang, tree, leafRows, canReset, lang.ShortcutSectionTools)"),
)

GROUP_RE = re.compile(
    r'Group\(\s*(lang\.(\w+)|string\.Empty),\s*Rows\(\s*tree,\s*canReset,\s*'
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


def main():
    designs = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
    browse = strip_comments(read(LAYOUT / "SettingsBrowsePages.cs"))
    navigation = strip_comments(read(SETTINGS / "SettingsPage.Navigation.cs"))
    shortcut_page = strip_comments(read(SETTINGS / "SettingsPage.Actions.Shortcuts.cs"))
    catalog = strip_comments(read(LAYOUT / "ShortcutBindingCatalog.cs"))
    option_source = strip_comments(read(SETTINGS / "Controls" / "Option.cs"))
    string_control = strip_comments(read(SETTINGS / "Controls" / "OptionStringControl.xaml.cs"))
    applang = strip_comments(read(LEXICON / "AppLang.cs"))
    ui18_partial = read(LEXICON / "AppLang.Ui18Groups.cs")
    localization_checker = read(ROOT / "tools" / "check-localization.py")
    en = json.loads(read(LANGUAGES / "en-US.json"))
    zh = json.loads(read(LANGUAGES / "zh-CN.json"))

    # ---- shared renderer dispatch and stable page addresses ----------------
    design_for = method_body(designs, "internal static string? DesignFor(")
    build = method_body(designs, "internal static SettingsShellPage? Build(")
    for pid, (symbol, builder, title, section_id, groups) in EXPECTED_OSD.items():
        const = f"SettingsBrowsePages.{symbol}"
        require(f"{const} => {const}" in design_for, f"{pid}: missing OSD DesignFor arm")
        require(f"{const} => {builder}(lang, tree, leafRows, canReset)" in build,
                f"{pid}: missing OSD Build arm")
    require("SettingsBrowsePages.ShortcutInputPage => SettingsBrowsePages.ShortcutInputPage" in design_for,
            "shortcut input page no longer selects its design")
    require("SettingsBrowsePages.ShortcutInputPage => BuildShortcutInput(lang, tree, leafRows, canReset)" in build,
            "shortcut input builder missing from Build")
    for symbol, _pid, call in SHORTCUT_PAGES:
        require(f"SettingsBrowsePages.{symbol} => SettingsBrowsePages.{symbol}" in design_for,
                f"{symbol}: missing shortcut DesignFor arm")
        require(f"SettingsBrowsePages.{symbol} => {call}" in build,
                f"{symbol}: missing live dynamic shortcut Build arm")
    require("NetworkCachePage => BuildNetworkCache(lang, tree, leafRows, canReset)" in build
            and "NetworkDemuxerPage => BuildNetworkDemuxer(lang, tree, leafRows, canReset)" in build
            and "_ when SettingsBrowsePages.IsSemanticPage(design) =>" in build
            and "BuildSemanticDetail(design, tree, leafRows, canReset)" in build,
            "previous UI17 designs or semantic fallback were removed")

    for pid, (symbol, builder, title, section_id, groups) in EXPECTED_OSD.items():
        body = method_body(designs, f"private static SettingsShellPage {builder}(")
        require(title in body, f"{pid}: page title expression drifted")
        matches = list(GROUP_RE.finditer(body))
        require(len(matches) == len(groups),
                f"{pid}: expected {len(groups)} static groups, found {len(matches)}")
        seen_expander = False
        for match, (caption, expander, expected_keys) in zip(matches, groups):
            actual_caption = match.group(1)
            keys = re.findall(r'"([A-Za-z0-9_]+)"', match.group(3))
            actual_expander = match.group(4) == "true"
            require(actual_caption == caption, f"{pid}: caption drifted from {caption}")
            require(actual_expander == expander, f"{pid}: expander state drifted for {caption}")
            require(keys == expected_keys, f"{pid}: ordered keys drifted for {caption}")
            require(len(keys) >= 2, f"{pid}: one-row group {caption}")
            require(not seen_expander or expander, f"{pid}: ordinary group after an expander")
            seen_expander = seen_expander or expander
            if caption.startswith("lang."):
                require(caption.split(".", 1)[1] in UI18_CAPTIONS, f"{pid}: unpinned caption {caption}")
        require("AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset)" in body,
                f"{pid}: missing live leftovers/canReset guard")

    # Shortcut input keeps its four clear rows in one uncaptioned group.
    input_body = method_body(designs, "private static SettingsShellPage BuildShortcutInput(")
    input_matches = list(GROUP_RE.finditer(input_body))
    require(len(input_matches) == 1 and input_matches[0].group(1) == "string.Empty"
            and input_matches[0].group(4) != "true",
            "shortcut input must remain one uncaptioned direct group")
    input_keys = re.findall(r'"([A-Za-z0-9_]+)"', input_matches[0].group(3))
    require(input_keys == EXPECTED_SHORTCUT_INPUT, "shortcut input row order drifted")
    require("Title = lang.SectionGenWindowInput" in input_body
            and "AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList(), leafRows, canReset)" in input_body,
            "shortcut input title/leftovers guard drifted")

    # Dynamic shortcut page: only live rows, stable purpose grouping, no fixed list.
    dynamic_body = method_body(designs, "private static SettingsShellPage BuildShortcutDynamic(")
    require('option.Key.StartsWith("Shortcut:", StringComparison.Ordinal)' in dynamic_body
            and "!option.IsHiddenByUser" in dynamic_body,
            "dynamic shortcut builder no longer filters live visible Shortcut rows")
    require('GroupBy(option => option.ShortcutGroupKey ?? "other", StringComparer.Ordinal)' in dynamic_body,
            "dynamic shortcut rows are not grouped by their live purpose key")
    require(".OrderBy(option => ShortcutBindingCatalog.OriginalIndex(option.Key))" in dynamic_body,
            "dynamic shortcut rows are not restored to original input index order before grouping")
    require("Row(tree, option.Key, canReset: canReset)" in dynamic_body
            and "ShortcutBindingCatalog.SectionCaption(lang, group.Key)" in dynamic_body,
            "dynamic shortcut row or purpose caption wiring drifted")
    require("AppendLeftovers(groups, leafRows, canReset)" in dynamic_body,
            "dynamic shortcut page lost AppendLeftovers")
    require("Rows(tree" not in dynamic_body and not re.search(r'"Shortcut:\d+"', dynamic_body)
            and "Take(" not in dynamic_body and "Skip(" not in dynamic_body,
            "dynamic shortcut page contains a static row list or truncation")

    # Stable routing helpers, legacy caption alias and the actual group id wiring.
    for pid, (symbol, _builder, _title, section_id, _groups) in EXPECTED_OSD.items():
        require(f'internal const string {symbol} = "{pid}";' in browse,
                f"{pid}: missing stable OSD page constant")
        require(f'"{section_id}" => {symbol}' in browse, f"{pid}: missing section -> page mapping")
    for symbol, pid, _call in SHORTCUT_PAGES:
        require(f'internal const string {symbol} = "{pid}";' in browse,
                f"{pid}: missing stable shortcut page constant")
    require('internal const string ShortcutInputPage = "shortcuts-input";' in browse,
            "missing stable shortcut input page constant")
    topnav = read(SETTINGS / "Layout" / "SettingsTopNavigation.cs")
    require("SettingsBrowsePages.OsdPageForSection(sectionId)" in topnav
            and "SettingsBrowsePages.ShortcutPageForGroup(option.ShortcutGroupKey)" in read(SETTINGS / "SettingsPage.TopNavigation.cs")
            and "return SettingsBrowsePages.ShortcutInputPage;" in navigation
            and 'option.Key.StartsWith("Shortcut:", StringComparison.Ordinal)' in navigation
            and 'option.SectionId == "SectionGenWindowInput"' in navigation,
            "BrowseGroupId no longer uses stable OSD/shortcut addresses")
    require("pages.FirstOrDefault(page => string.Equals(page.Caption, optionKey, StringComparison.Ordinal))" in browse,
            "legacy localized page-caption route alias was removed")
    require('"playback" or "navigation" or "speed" or "volume" => ShortcutPlaybackPage' in browse
            and '"video" or "audio" or "subtitle" or "filters" => ShortcutMediaPage' in browse
            and '_ => ShortcutToolsPage' in browse,
            "shortcut purpose -> page mapping drifted")

    # ---- live inventory: every OSD/static shortcut row exactly once ---------
    with tempfile.TemporaryDirectory() as temp:
        inventory_path = Path(temp) / "inventory.json"
        subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                        "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
        inv = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
    rows = inv["rows"]
    by_key = {row["key"]: row for row in rows}
    require(len(by_key) == len(rows), "duplicate inventory keys prevent full-key proof")
    osd_rows = [row for row in rows if row.get("browse_category") == "osd"]
    require(len(osd_rows) == 62 and len({row["key"] for row in osd_rows}) == 62,
            "live inventory no longer holds 62 unique screen-display rows")
    osd_rendered = []
    for pid, (_symbol, _builder, _title, _section, groups) in EXPECTED_OSD.items():
        osd_rendered.extend(key for _caption, _expander, keys in groups for key in keys)
    require(len(osd_rendered) == 62 and len(set(osd_rendered)) == 62,
            "reviewed OSD layout is not 62 unique rows")
    require(set(osd_rendered) == {row["key"] for row in osd_rows},
            "reviewed OSD layout differs from the live inventory")
    for row in osd_rows:
        expected_pid = next((pid for pid, entry in EXPECTED_OSD.items()
                             if entry[3] == row["section_id"]), None)
        require(expected_pid is not None, f"OSD row {row['key']} has unmapped section {row['section_id']}")
        page_keys = [key for _caption, _expander, keys in next(
            entry[4] for entry in EXPECTED_OSD.values() if entry[3] == row["section_id"]) for key in keys]
        require(row["key"] in page_keys,
                f"OSD row {row['key']} landed on the wrong page")

    static_shortcut_rows = [row for row in rows if row.get("browse_category") == "shortcuts"]
    require(len(static_shortcut_rows) == 4
            and {row["key"] for row in static_shortcut_rows} == set(EXPECTED_SHORTCUT_INPUT),
            "shortcut input page no longer equals the four live generated rows")

    # ---- dynamic parser/rebind and key-capture disabled semantics ----------
    require("ShortcutBindingCatalog.Parse(ReadConfigLines(path))" in shortcut_page
            and "ShortcutGroupKey = row.GroupKey" in shortcut_page
            and "ShortcutBindingCatalog.TryRebind(" in shortcut_page,
            "shortcut page no longer uses the pure live parser/rebind catalog")
    require("var index = 0;" in shortcut_page and 'Key = $"Shortcut:{index++}"' in shortcut_page,
            "dynamic shortcut rows no longer keep the original parsed-row index in their option key")
    require(not re.search(r"\b(?:options|rows)\.Count\s*>=\s*240\b", shortcut_page)
            and "var seen = new HashSet" not in shortcut_page,
            "shortcut builder kept the old truncation or duplicate parser copy")
    require("internal sealed record ShortcutBindingRow(" in catalog
            and "int Occurrence)" in catalog
            and "internal static int OriginalIndex(string optionKey)" in catalog
            and 'const string prefix = "Shortcut:";' in catalog
            and "int.TryParse(optionKey.AsSpan(prefix.Length), out var index)" in catalog
            and "var occurrences = new Dictionary<(string Key, string Command), int>();" in catalog
            and "occurrences[identity] = occurrence + 1;" in catalog
            and "seen.Add" not in catalog
            and "if (key == \"_\" || string.Equals(command, \"ignore\", StringComparison.Ordinal))" in catalog
            and "lineKey == oldKey && lineCommand == oldCommand" in catalog
            and "matchingOldSeen == oldOccurrence" in catalog
            and "if (lineKey == newKey)" in catalog
            and "if (targetIndex < 0)" in catalog
            and "work.RemoveAt(conflictIndex);" in catalog
            and "if (conflictIndex < targetIndex)" in catalog
            and "newKey == oldKey" in catalog
            and "out int newOccurrence)" in catalog
            and not re.search(r"\b(?:options|rows)\.Count\s*>=\s*240\b", catalog),
            "shortcut catalog lost filtering, occurrence identity, duplicate rows, conflict or no-truncation semantics")
    require("Occurrence = row.Occurrence" in shortcut_page
            and "binding.Occurrence = newOccurrence" in shortcut_page
            and "binding.Key, binding.Command, binding.Occurrence, newKey" in shortcut_page,
            "production rebind no longer carries the occurrence identity through edits/resets")
    require("public string? ShortcutGroupKey" in option_source,
            "Option lost its presentation-only ShortcutGroupKey")
    require("DisplayButton.IsEnabled = enabled;" in string_control
            and "ResetButton.IsEnabled = enabled;" in string_control
            and "if (!enabled && _capturing)" in string_control
            and string_control.count("KeyCaptureEditable: true, IsEnabled: true") >= 3
            and "Setting is { IsEnabled: true } option" in string_control,
            "key capture no longer blocks disabled rows and stops an active capture on disable")

    # ---- 14 bilingual captions + scoped English fallback -------------------
    props = re.findall(r"public string (\w+) \{ get; set; \}", ui18_partial)
    require(set(props) == set(UI18_CAPTIONS) and len(props) == 14,
            "AppLang.Ui18Groups.cs differs from the pinned 14-caption family")
    defaults = dict(re.findall(r'public string (\w+) \{ get; set; \} = "([^"]*)";', ui18_partial))
    for prop, (english, chinese) in UI18_CAPTIONS.items():
        require(defaults.get(prop) == english, f"{prop}: C# English default drifted")
        require(en.get(prop) == english, f"en-US.json: {prop} drifted")
        require(zh.get(prop) == chinese and chinese != english,
                f"zh-CN.json: {prop} must be an authored non-English caption")
    require(len(set(en[p] for p in UI18_CAPTIONS)) == 14
            and len(set(zh[p] for p in UI18_CAPTIONS)) == 14,
            "UI18 captions must be distinct within each language")
    for code in NON_TARGET_LANGUAGES:
        raw = read(LANGUAGES / f"{code}.json")
        data = json.loads(raw)
        require(not any(prop in data for prop in UI18_CAPTIONS) and "ShellUi18Group" not in raw,
                f"{code}: UI18 captions must be omitted for English fallback")
    require("RestoreSettingsGroupFallback();" in applang
            and "RestoreSettingsDetailGroupFallback();" in applang
            and "RestoreUi18GroupFallback();" in applang
            and applang.index("RestoreSettingsGroupFallback();")
            < applang.index("RestoreSettingsDetailGroupFallback();")
            < applang.index("RestoreUi18GroupFallback();"),
            "ApplyJson fallback order no longer restores UI18 before overlay")
    restore = method_body(ui18_partial, "internal void RestoreUi18GroupFallback()")
    for prop in UI18_CAPTIONS:
        require(f"{prop} = defaults.{prop};" in restore, f"UI18 fallback omits {prop}")
    require("UI18_BILINGUAL_GROUP_KEYS = frozenset({" in localization_checker
            and "AppLang.Ui18Groups.cs" in localization_checker
            and "allowed_fallback_keys |= declared_ui18_contract & UI18_BILINGUAL_GROUP_KEYS" in localization_checker
            and set(re.findall(r'"(ShellUi18Group\w+)"', localization_checker)) == set(UI18_CAPTIONS),
            "check-localization no longer pins the UI18 fallback family")

    print("UI18 OK: 6 OSD pages / 62 unique rows, 4 shortcut input rows, "
          "3 live dynamic shortcut pages (duplicate rows preserved), 14 bilingual captions, "
          "routing/rebind/capture guards")


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8", errors="replace")
        except (AttributeError, ValueError):
            pass
    main()
