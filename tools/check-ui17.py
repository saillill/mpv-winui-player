#!/usr/bin/env python3
"""UI-17 six settings detail contracts (audio/subtitles/network).

This checker reads the real C# builders, the real routing/grouping tables, the
live option inventory (hand-written + generated) and all nine language files.
It deliberately does not keep a second copy of the 128 option keys:

  * the four audio/subtitle key lists come from SettingsBrowsePages' semantic
    tables;
  * the two network key lists come from the live inventory plus the real
    network GroupOverride arms parsed from SettingsBrowsePages.cs;
  * the builder groups are checked against those authoritative sets.

The pinned contract here is only the UX shape: six page builders, their short
caption-property order, direct/expander state and group sizes. Every rendered
key must be present exactly once on its page, every group must have at least
two rows, ordinary groups must precede purpose-specific expanders, and every
builder must keep the shared AppendLeftovers/canReset path.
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
PREFIX = "ShellDetailGroup"
NON_TARGET_LANGUAGES = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")
# Fingerprint of the reviewed group->key layout (page id, then each group's
# caption/expander/ordered keys). This pins membership/order without keeping a
# second readable copy of the 128-key manifest beside the builders and tables.
EXPECTED_LAYOUT_SHA256 = "257883E030F9C8F3A80D57183E4B79F2B866403FDF1CF7E4C67C5EEBCDC09EBB"


# page id -> (semantic symbol, builder method, title expression, [(caption property, expander, count)])
# Key names are intentionally NOT duplicated here; the live sources own them.
EXPECTED = {
    "audio-volume": ("AudioVolumePage", "BuildAudioVolume",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.AudioVolumePage)", [
            ("ShellDetailGroupVolumeMute", False, 4),
            ("ShellDetailGroupLoudnessLeveling", False, 2),
            ("ShellDetailGroupSpeedSync", False, 3),
            ("ShellDetailGroupGainLimits", True, 3),
            ("ShellDetailGroupLoudnessDetails", True, 2),
            ("ShellDetailGroupPitchSyncTuning", True, 2),
        ]),
    "audio-quality": ("AudioQualityPage", "BuildAudioQuality",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.AudioQualityPage)", [
            ("ShellDetailGroupBufferGapless", False, 2),
            ("ShellDetailGroupDownmixDynamics", False, 3),
            ("ShellDetailGroupStartupFallback", False, 2),
            ("ShellDetailGroupResampling", True, 5),
            ("ShellDetailGroupDecodeQueue", True, 4),
            ("ShellDetailGroupThreadsDemuxer", True, 2),
        ]),
    "subtitles-behavior": ("SubtitlesBehaviorPage", "BuildSubtitlesBehavior",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesBehaviorPage)", [
            ("ShellDetailGroupSubtitleLanguage", False, 5),
            ("ShellDetailGroupSubtitleLoading", False, 3),
            ("ShellDetailGroupSubtitleDisplay", False, 5),
            ("ShellDetailGroupSubtitleEncoding", True, 2),
            ("ShellDetailGroupSdhFilter", True, 3),
            ("ShellDetailGroupSubtitleSources", True, 3),
        ]),
    "subtitles-style": ("SubtitlesStylePage", "BuildSubtitlesStyle",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesStylePage)", [
            ("ShellDetailGroupSubtitleFont", False, 3),
            ("ShellDetailGroupSubtitleEmphasis", False, 4),
            ("ShellDetailGroupSubtitleColorOutline", False, 5),
            ("ShellDetailGroupSubtitleScalingDetails", True, 3),
            ("ShellDetailGroupSubtitleFontDetails", True, 4),
            ("ShellDetailGroupSubtitleBorderBlur", True, 4),
            ("ShellDetailGroupSubtitleBitmapCache", True, 2),
        ]),
    "cache": ("NetworkCachePage", "BuildNetworkCache", "Title = lang.SectionGenStreamCache", [
            ("ShellDetailGroupNetworkCache", False, 3),
            ("ShellDetailGroupBufferWait", False, 3),
            ("ShellDetailGroupReadaheadPrefetch", False, 4),
            ("ShellDetailGroupResumeThresholds", True, 2),
            ("ShellDetailGroupCacheFilesShutdown", True, 3),
            ("ShellDetailGroupCachePlayback", True, 3),
            ("ShellDetailGroupBuffersThreads", True, 3),
        ]),
    "demuxer": ("NetworkDemuxerPage", "BuildNetworkDemuxer",
        "Title = lang.SectionGenStreamDemuxer", [
            ("ShellDetailGroupDemuxerBasics", False, 4),
            ("ShellDetailGroupFormatProbing", True, 5),
            ("ShellDetailGroupLavfReadForwarding", True, 2),
            ("ShellDetailGroupMatroskaCompat", True, 3),
            ("ShellDetailGroupSubtitlePreroll", True, 3),
            ("ShellDetailGroupRawAudio", True, 3),
            ("ShellDetailGroupRawVideo", True, 7),
        ]),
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


def main():
    designs = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
    browse = strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
    navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
    shell = read(SETTINGS / "SettingsPage.Shell.cs")
    scope = read(SETTINGS / "SettingsPage.Scope.cs")
    row_source = read(SHELL / "SettingsShellRowControl.xaml.cs")
    host_source = read(SHELL / "SettingsShellPageHost.xaml.cs")
    actions_source = strip_comments(read(SETTINGS / "SettingsPage.Actions.cs"))
    partial = LEXICON / "AppLang.SettingsDetailGroups.cs"
    require(partial.exists(), "AppLang.SettingsDetailGroups.cs is missing")
    partial_text = read(partial)
    applang = read(LEXICON / "AppLang.cs")
    applang_ui16 = read(LEXICON / "AppLang.SettingsGroups.cs")

    # ---- UI17 dispatch: four semantic pages plus two network addresses ----
    design_for = method_body(designs, "internal static string? DesignFor(")
    require("NetworkCachePage => NetworkCachePage" in design_for
            and "NetworkDemuxerPage => NetworkDemuxerPage" in design_for,
            "network cache/demuxer no longer select a designed page")
    require("_ when SettingsBrowsePages.IsSemanticPage(groupKey) => groupKey" in design_for,
            "audio/subtitle semantic design dispatch was removed")
    build = method_body(designs, "internal static SettingsShellPage? Build(")
    for pid, (symbol, method, title_expr, groups) in EXPECTED.items():
        if pid in ("cache", "demuxer"):
            constant = "NetworkCachePage" if pid == "cache" else "NetworkDemuxerPage"
            require(f"{constant} => {method}(lang, tree, leafRows, canReset)" in build,
                    f"{pid}: missing Build switch arm to {method}")
        else:
            require(f"SettingsBrowsePages.{symbol} => {method}(lang, tree, leafRows, canReset)" in build,
                    f"{pid}: missing Build switch arm to {method}")
    require("_ when SettingsBrowsePages.IsSemanticPage(design) =>" in build
            and "BuildSemanticDetail(design, tree, leafRows, canReset)" in build,
            "remaining semantic pages no longer fall through to the shared semantic builder")
    require("private static SettingsShellPage BuildSemanticDetail(" in designs,
            "BuildSemanticDetail was removed")
    require("internal const string NetworkCachePage = \"cache\";" in designs
            and "internal const string NetworkDemuxerPage = \"demuxer\";" in designs,
            "network design ids drifted from the GroupOverride addresses")

    # ---- authoritative key sets (not duplicated in this checker) ----------
    def semantic_page_keys(symbol):
        m = re.search(r"new\(" + re.escape(symbol) + r",\s*\[(.*?)\]\)", browse, re.S)
        require(m is not None, f"missing semantic table entry {symbol}")
        keys = re.findall(r'"([A-Za-z0-9_]+)"', m.group(1))
        require(len(keys) > 0, f"semantic table entry {symbol} parsed to zero keys")
        return keys

    with tempfile.TemporaryDirectory() as temp:
        inventory_path = Path(temp) / "inventory.json"
        subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                        "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
        inv = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
    rows = inv["rows"]
    by_key = {r["key"]: r for r in rows}
    require(len(by_key) == len(rows), "duplicate inventory keys prevent a full-key proof")

    network_block = browse[browse.index('"network" => key switch'):]
    network_block = network_block[:network_block.index("_ => null,")]
    explicit_network = {}
    for arm in re.finditer(r'((?:"[A-Za-z0-9_]+"\s*(?:or\s*)?)+)\s*=>\s*"([^"]+)"',
                           network_block, re.S):
        for key in re.findall(r'"([A-Za-z0-9_]+)"', arm.group(1)):
            explicit_network[key] = arm.group(2)
    require(bool(explicit_network), "network override table parsed to zero explicit keys")
    section_network = dict(re.findall(r'_ when sectionId == "([^"]+)" => "([^"]+)"', network_block))
    require("SectionGenStreamCache" in section_network and "SectionGenStreamDemuxer" in section_network,
            "network section fallback arms disappeared")

    def network_group(row):
        if row["key"] in explicit_network:
            return explicit_network[row["key"]]
        return section_network.get(row["section_id"], "section:" + str(row["section_id"]))

    network_groups = {}
    for row in (r for r in rows if r.get("browse_category") == "network"):
        network_groups.setdefault(network_group(row), []).append(row["key"])

    live = {}
    for pid, (symbol, _, _, _) in EXPECTED.items():
        if pid in ("cache", "demuxer"):
            keys = network_groups.get(pid, [])
            require(len(keys) > 0, f"{pid}: live GroupOverride projection is empty")
            require(all(k in by_key for k in keys), f"{pid}: routed key missing from inventory")
        else:
            keys = semantic_page_keys(symbol)
            missing = [k for k in keys if k not in by_key]
            require(not missing, f"{pid}: semantic table keys missing from inventory: {missing[:4]}")
        live[pid] = keys
    all_live_keys = [k for keys in live.values() for k in keys]
    require(len(all_live_keys) == len(set(all_live_keys)), "the six pages overlap or duplicate a key")
    require(len(all_live_keys) == 128, f"six live key counts changed: {len(all_live_keys)}")
    by_key_set = set(all_live_keys)

    # ---- parse and verify each real builder -------------------------------
    parsed_all = {}
    for pid, (symbol, method, title_expr, expected_groups) in EXPECTED.items():
        body = method_body(designs, "private static SettingsShellPage " + method + "(")
        parsed = []
        for m in GROUP_RE.finditer(body):
            caption = m.group(1)
            keys = re.findall(r'"([A-Za-z0-9_]+)"', m.group(2))
            expander = (m.group(3) == "true")
            parsed.append((caption, expander, keys))
        require(len(parsed) > 0, f"{pid}: parsed zero groups")
        require(body.count("Group(lang.") == len(parsed),
                f"{pid}: non-canonical group call not parseable by the UI17 contract")
        require(parsed and title_expr in body, f"{pid}: page title/assistive name is missing")
        require("AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList()," in body
                and "leafRows, canReset)" in body,
                f"{pid}: leftover/empty-group fallback no longer passes leafRows and canReset")
        require("DefaultExpanded" not in body and "Note =" not in body,
                f"{pid}: UI17 groups must default collapsed and carry no extra note")
        require("NavigationTag" not in body and "Row(tree" not in body and "One(" not in body,
                f"{pid}: an extra navigation/single-item row was introduced")
        require(not any(key.startswith("navigation:") for _, _, keys in parsed for key in keys),
                f"{pid}: a navigation pseudo-key leaked into a settings group")

        shape = [(caption, expander, len(keys)) for caption, expander, keys in parsed]
        require(shape == expected_groups,
                f"{pid}: group caption/expander/size shape differs from the reviewed UI17 layout: {shape!r}")
        require(len(parsed) == len({caption for caption, _, _ in parsed}),
                f"{pid}: duplicate group caption on one page")
        require(all(len(keys) >= 2 for _, _, keys in parsed),
                f"{pid}: a one-row group was introduced")
        seen_expander = False
        for _, expander, _ in parsed:
            seen_expander |= expander
            require(not seen_expander or expander,
                    f"{pid}: an ordinary group must precede every purpose-specific expander")
        flat = [key for _, _, keys in parsed for key in keys]
        require(len(flat) == len(set(flat)), f"{pid}: a key is rendered more than once")
        require(set(flat) == set(live[pid]),
                f"{pid}: rendered key set differs from the live page keys: "
                f"missing={sorted(set(live[pid]) - set(flat))[:4]} "
                f"extra={sorted(set(flat) - set(live[pid]))[:4]}")
        require(len(flat) == len(live[pid]),
                f"{pid}: rendered count differs from the live page count")
        parsed_all[pid] = parsed

    signature_parts = []
    for pid in EXPECTED:
        signature_parts.append(pid)
        for caption, expander, keys in parsed_all[pid]:
            signature_parts.append(f"{caption}|{int(expander)}|{','.join(keys)}")
    layout_digest = hashlib.sha256("\n".join(signature_parts).encode("utf-8")).hexdigest().upper()
    require(layout_digest == EXPECTED_LAYOUT_SHA256,
            "UI17 reviewed group membership/order changed; review the before/after grouping "
            f"and update the fingerprint deliberately (got {layout_digest})")

    # ---- 39 captions: C# defaults, zh-CN/en-US authored, seven omit -------
    declared_props_list = re.findall(r"public string (\w+) \{ get; set; \}", partial_text)
    declared_props = set(declared_props_list)
    require(len(declared_props_list) == len(declared_props) == 39,
            "AppLang.SettingsDetailGroups.cs must declare exactly 39 unique properties")
    require(all(p.startswith(PREFIX) for p in declared_props),
            "UI17 partial contains a property outside the ShellDetailGroup family")
    used_props = {caption for parsed in parsed_all.values() for caption, _, _ in parsed}
    require(used_props == declared_props,
            "UI17 partial properties differ from the captions used by the six builders: "
            f"{sorted(used_props ^ declared_props)}")
    default_matches = re.findall(
        r'public string (\w+) \{ get; set; \} = "((?:[^"\\]|\\.)*)";', partial_text)
    group_defaults = {name: json.loads('"' + value + '"') for name, value in default_matches}
    require(set(group_defaults) == declared_props,
            "every UI17 group property must declare an English runtime default")
    require(applang.count("RestoreSettingsDetailGroupFallback();") == 1,
            "AppLang.ApplyJson must restore the UI17 fallback exactly once before overlay")
    require(applang.count("RestoreSettingsGroupFallback();") == 1,
            "AppLang.ApplyJson lost the existing UI16 restore call")
    require(applang.index("RestoreSettingsGroupFallback();")
            < applang.index("RestoreSettingsDetailGroupFallback();")
            < applang.index("var map = WritablePropertyMap();"),
            "the UI16 and UI17 fallback restores must run before ApplyJson overlays a file")
    require("internal void RestoreSettingsDetailGroupFallback()" in partial_text,
            "AppLang.SettingsDetailGroups.cs lacks RestoreSettingsDetailGroupFallback")
    restore_body = method_body(partial_text, "internal void RestoreSettingsDetailGroupFallback()")
    for prop in declared_props:
        require(f"{prop} = defaults.{prop};" in restore_body,
                f"RestoreSettingsDetailGroupFallback omits {prop}")
    require(len(re.findall(r"public string (\w+) \{ get; set; \}", applang_ui16)) == 25,
            "the UI16 caption partial was widened instead of keeping its own family")

    lang_files = sorted(LANGUAGES.glob("*.json"))
    require(len(lang_files) == 9, f"expected 9 language files, found {len(lang_files)}")
    langs = {p.stem: json.loads(read(p)) for p in lang_files}
    require(set(langs) == {"en-US", "zh-CN", *NON_TARGET_LANGUAGES},
            f"language file set changed: {sorted(langs)}")
    for prop in sorted(declared_props):
        en = langs["en-US"].get(prop)
        zh = langs["zh-CN"].get(prop)
        require(isinstance(en, str) and en.strip(), f"en-US: empty or missing {prop}")
        require(isinstance(zh, str) and zh.strip(), f"zh-CN: empty or missing {prop}")
        require(group_defaults[prop] == en, f"C# English default differs from en-US for {prop}")
        require(zh != en, f"zh-CN must contain an authored translation for {prop}")
        require(len(zh) <= 8, f"zh-CN caption too long: {prop}={zh!r}")
        require(len(en) <= 28, f"en-US caption too long: {prop}={en!r}")
        require("\n" not in zh and "\n" not in en, f"caption has a line break: {prop}")
        for stem in NON_TARGET_LANGUAGES:
            require(prop not in langs[stem],
                    f"{stem}: {prop} must be omitted so the scoped English fallback applies")
    zh_values = [langs["zh-CN"][p] for p in declared_props]
    en_values = [langs["en-US"][p] for p in declared_props]
    require(len(set(en_values)) == 39, "English UI17 captions contain a duplicate")
    require(len(set(zh_values)) == 39, "Chinese UI17 captions contain a duplicate")
    for stem in NON_TARGET_LANGUAGES:
        require(not any(str(k).startswith(PREFIX) for k in langs[stem]),
                f"{stem}: must not carry any UI17 caption copy")

    # ---- dynamic conditions, reset, search and Action wiring --------------
    conditional_keys = set()
    for marker in ("private static bool ComputeVisible(", "private static bool ComputeEnabled("):
        conditional_keys |= set(re.findall(r"nameof\(AppSettings\.(\w+)\)\s+when",
                                           method_body(actions_source, marker)))
    intersect = sorted(conditional_keys & by_key_set)
    require(not intersect,
            "UI17 rows gained a built-in visibility/enablement condition; add explicit coverage: "
            f"{intersect}")
    warnings = method_body(actions_source, "private static string? ComputeWarning(")
    warning_conditions = set(re.findall(r"nameof\(AppSettings\.(\w+)\)\s+when", warnings))
    require(warning_conditions & by_key_set == {"SubFallback"},
            "the existing conditional warning for subtitle fallback was lost or widened: "
            f"{sorted(warning_conditions & by_key_set)}")
    require("nameof(AppSettings.SubFallback) when string.IsNullOrWhiteSpace(s.SubtitleLanguage)" in warnings,
            "SubFallback conditional warning text/rule was weakened")
    dependency_set = method_body(actions_source, "private static readonly HashSet<string> WarningDependencyKeys")
    require("nameof(AppSettings.SubtitleLanguage)" in dependency_set,
            "SubtitleLanguage dependency for the fallback warning was removed")

    require("if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))" in navigation
            and "return null;" in navigation,
            "search/customize no longer falls back to the classic flat list")
    require("ShowDesignedPage(design, current)" in navigation and "ShowScopedOptions(rows);" in navigation,
            "designed/classic detail branches were removed")
    require("item.Setting?.IsVisible is false ? Visibility.Collapsed : Visibility.Visible" in row_source
            and "else if (e.PropertyName == nameof(Option.IsVisible))" in row_source
            and "Visibility = (sender as Option)?.IsVisible is false" in row_source,
            "shared rows no longer honor initial and dynamic IsVisible")
    require("if (setting.Type == OptionType.Action)" in row_source
            and "AddActionEditor(setting);" in row_source,
            "shared Shell row Action rendering was removed")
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
        summaries.append(
            f"{pid} {len(live[pid])} in {len(groups)} groups "
            f"({sum(1 for _, exp, _ in groups if exp)} expanders)")
    print("OK: UI17 six detail pages: " + "; ".join(summaries)
          + f"; {len(all_live_keys)} unique keys; {len(declared_props)} bilingual runtime captions; "
            "routes/conditions/Actions/reset/search wiring intact")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    main()
