#!/usr/bin/env python3
"""UI-22 remaining audio, subtitle and network detail-page contracts.

Reads the real settings builders and dispatch, the live browse tables and
settings inventory, option definitions, conditional rules, shared Shell
wiring and all nine language files.

The 24 reviewed group shapes below are the UX contract. Live key sets are
reconstructed independently from AudioPages/SubtitlesPages and the network
GroupOverride rules; every target key must render exactly once, every group
must have at least two rows, ordinary groups must precede folded groups, and
the four remaining audio/subtitle short pages stay unbundled. The seven-row
network/streaming short page is hosted by the shared Shell as one uncaptioned
group (no new caption or split).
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
PREFIX = "ShellUi22Group"
NON_TARGET_LANGUAGES = ("de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW")

# page id -> (design/Build arm, builder method, exact Title expression,
#             [(caption property, expander, ordered keys)])
EXPECTED = {
    "audio-output": (
        "SettingsBrowsePages.AudioOutputPage", "BuildAudioOutput",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.AudioOutputPage)", [
            ("ShellUi22GroupAudioDeviceExclusive", False,
             ["AudioDevice", "AudioExclusive", "AudioStreamSilence"]),
            ("ShellUi22GroupAudioChannelsPassthrough", False,
             ["AudioChannels", "AudioSpdif"]),
            ("ShellUi22GroupAudioSampleFormat", True,
             ["AudioFormat", "AudioSampleRate"]),
            ("ShellUi22GroupAudioWasapiReporting", True,
             ["Mpv_wasapi_exclusive_buffer", "Mpv_audio_client_name", "Mpv_audio_set_media_role"]),
        ]),
    "subtitles-position": (
        "SettingsBrowsePages.SubtitlesPositionPage", "BuildSubtitlesPosition",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesPositionPage)", [
            ("ShellUi22GroupSubtitlePlacement", False,
             ["SubPos", "SubJustify", "SubAlignX", "SubAlignY"]),
            ("ShellUi22GroupSubtitleDelay", False,
             ["SubDelay", "SecondarySubDelay"]),
            ("ShellUi22GroupSubtitleMargins", False,
             ["SubMarginX", "SubMarginY", "SubMarginYOffset", "SubUseMargins"]),
            ("ShellUi22GroupSubtitleTimingRepair", False,
             ["SubFixTiming", "SubFixTimingThreshold"]),
            ("ShellUi22GroupSubtitleSecondaryLayout", False,
             ["SecondarySubPos", "SecondarySubScale"]),
        ]),
    "subtitles-ass": (
        "SettingsBrowsePages.SubtitlesAssPage", "BuildSubtitlesAss",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesAssPage)", [
            ("ShellUi22GroupAssRenderingBlending", False,
             ["Mpv_sub_ass", "SubAssOverride", "BlendSubtitles"]),
            ("ShellUi22GroupAssFontsScalingAlignment", False,
             ["SubEmbeddedFonts", "SubAssScaleWithWindow", "SubAssForceMargins", "SubAssJustify"]),
            ("ShellUi22GroupAssStyleCustomization", True,
             ["SubAssStyleOverrides", "Mpv_sub_ass_styles", "SecondarySubAssOverride"]),
            ("ShellUi22GroupAssLibassDetails", True,
             ["SubAssUseVideoData", "SubAssVideoAspectOverride",
              "SubAssVsfilterColorCompat", "SubAssPruneDelay"]),
        ]),
    "subtitles-filter": (
        "SettingsBrowsePages.SubtitlesFilterPage", "BuildSubtitlesFilter",
        "Title = SettingsSemanticText.Caption(SettingsBrowsePages.SubtitlesFilterPage)", [
            ("ShellUi22GroupSubtitleRegexFilter", False,
             ["Mpv_sub_filter_regex_enable", "Mpv_sub_filter_regex"]),
            ("ShellUi22GroupSubtitleTimingRate", False,
             ["Mpv_sub_speed", "Mpv_sub_fps"]),
            ("ShellUi22GroupSubtitleTextDetails", True,
             ["Mpv_sub_filter_jsre", "Mpv_sub_filter_regex_plain",
              "Mpv_sub_filter_regex_warn", "Mpv_sub_vsfilter_bidi_compat"]),
            ("ShellUi22GroupSubtitleDurationEnd", True,
             ["Mpv_sub_stretch_durations", "Mpv_sub_fix_timing_keep", "Mpv_sub_past_video_end"]),
        ]),
    "http": (
        "NetworkHttpPage", "BuildNetworkHttp", "Title = lang.SectionNetworkHttp", [
            ("ShellUi22GroupHttpRequestHeaders", False,
             ["UserAgent", "Referrer", "HttpHeaderFields"]),
            ("ShellUi22GroupHttpCookiesSignin", False, ["Mpv_cookies", "CookiesFile"]),
            ("ShellUi22GroupHttpTlsCertificates", True,
             ["TlsVerify", "Mpv_tls_ca_file", "Mpv_tls_cert_file", "Mpv_tls_key_file"]),
        ]),
    "connection": (
        "NetworkConnectionPage", "BuildNetworkConnection", "Title = lang.SectionNetworkCurl", [
            ("ShellUi22GroupCurlBackendProtocol", False,
             ["Mpv_curl_enabled", "Mpv_curl_http_version"]),
            ("ShellUi22GroupCurlProxyTimeouts", False,
             ["HttpProxy", "NetworkTimeout", "CurlConnectTimeout"]),
            ("ShellUi22GroupCurlRedirectsRetries", True,
             ["CurlMaxRedirects", "CurlMaxRetries"]),
            ("ShellUi22GroupCurlBuffersRanges", True,
             ["CurlBufferSize", "CurlMaxRequestSize"]),
        ]),
}

EXPECTED_AUDIO_COUNTS = {
    "audio-volume": 16, "audio-output": 10, "audio-external": 6,
    "audio-quality": 18, "audio-cover": 6, "audio-online": 7,
}
EXPECTED_SUBTITLE_COUNTS = {
    "subtitles-behavior": 21, "subtitles-style": 25, "subtitles-position": 14,
    "subtitles-image": 6, "subtitles-ass": 14, "subtitles-filter": 11,
}
EXPECTED_NETWORK_COUNTS = {"cache": 21, "http": 9, "connection": 9, "stream": 7, "demuxer": 27}
RUNTIME_MUSIC_ACTIONS = {
    "ActionMusicOnlineLastFmKey", "ActionMusicOnlineCache",
    "ActionMusicRecognitionAppKey", "ActionMusicRecognitionUserKey",
}
PRESERVED_SEMANTIC_PAGES = ("AudioExternalPage", "AudioCoverPage", "AudioOnlinePage", "SubtitlesImagePage")
EXPECTED_STREAM_KEYS = [
    "Mpv_hls_bitrate", "Mpv_rtsp_transport", "Mpv_stream_dump",
    "Mpv_stream_record", "Mpv_ytdl", "Mpv_ytdl_format", "Mpv_ytdl_raw_options",
]

GROUP_RE = re.compile(
    r'Group\(\s*lang\.(\w+),\s*Rows\(\s*tree,\s*canReset,\s*'
    r'((?:"[A-Za-z0-9_]+"\s*,?\s*)+)\)\s*'
    r'(?:,\s*expander:\s*(true|false)\s*)?\)'
)
STREAM_GROUP_RE = re.compile(
    r'Group\(\s*string\.Empty,\s*Rows\(\s*tree,\s*canReset,\s*'
    r'((?:"[A-Za-z0-9_]+"\s*,?\s*)+)\)\s*\)'
)


def read(path):
    return path.read_text(encoding="utf-8-sig")


def require(ok, message):
    if not ok:
        raise SystemExit("FAIL: " + message)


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


def parse_semantic_array(source, name, consts):
    match = re.search(name + r"\s*=\s*\[(.*?)\n    \];", source, re.S)
    require(match is not None, f"cannot parse {name} table")
    table = {}
    for chunk in re.split(r"\bnew\(", match.group(1))[1:]:
        head = chunk.split(",", 1)[0].strip()
        page_id = consts.get(head, head)
        keys = re.findall(r'"([A-Za-z0-9_]+)"', chunk)
        require(len(keys) > 0, f"{name}/{page_id}: parsed zero keys")
        table[page_id] = keys
    return table


def main():
    designs = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
    browse = strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
    navigation = read(SETTINGS / "SettingsPage.Navigation.cs")
    shell = read(SETTINGS / "SettingsPage.Shell.cs")
    scope = read(SETTINGS / "SettingsPage.Scope.cs")
    actions_source = strip_comments(read(SETTINGS / "SettingsPage.Actions.cs"))
    row_source = read(SHELL / "SettingsShellRowControl.xaml.cs")
    host_source = read(SHELL / "SettingsShellPageHost.xaml.cs")
    factory_source = strip_comments(read(SHELL / "OptionEditorFactory.cs"))
    shell_styles = read(APP / "Styles" / "SettingsShell.xaml")
    used_source = read(SETTINGS / "SettingsPage.Options.MusicOnline.cs") + "\n" + read(
        SETTINGS / "SettingsPage.Options.MusicRecognition.cs")

    # ---- dispatch: six explicit UI22 arms, prior UI17 arms and fallback kept --
    design_for = method_body(designs, "internal static string? DesignFor(")
    build = method_body(designs, "internal static SettingsShellPage? Build(")
    for page_id, (arm, method, title_expr, groups) in EXPECTED.items():
        require(f"{arm} => {arm}" in design_for,
                f"{page_id}: missing explicit DesignFor arm to the shared Shell")
        require(f"{arm} => {method}(lang, tree, leafRows, canReset)" in build,
                f"{page_id}: missing Build switch arm to {method}")
        body = method_body(designs, "private static SettingsShellPage " + method + "(")
        require(title_expr in body, f"{page_id}: page title expression is missing or changed")
        require("AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList()," in body
                and "leafRows, canReset)" in body,
                f"{page_id}: leftover/empty-group fallback no longer passes leafRows and canReset")
        require("new SettingsShellGroup" not in body and "new()" not in body,
                f"{page_id}: UI22 groups must use the canonical Group(...) helper")
        require("NavigationTag" not in body and "Row(tree" not in body and "One(" not in body
                and "CustomContent" not in body and "wide:" not in body,
                f"{page_id}: an unexpected navigation/single-item/custom row was introduced")
        require("DefaultExpanded" not in body and "Note =" not in body,
                f"{page_id}: UI22 groups must default collapsed and carry no extra note")

    for old_arm, old_method in (
        ("SettingsBrowsePages.AudioVolumePage", "BuildAudioVolume"),
        ("SettingsBrowsePages.AudioQualityPage", "BuildAudioQuality"),
        ("SettingsBrowsePages.SubtitlesBehaviorPage", "BuildSubtitlesBehavior"),
        ("SettingsBrowsePages.SubtitlesStylePage", "BuildSubtitlesStyle"),
        ("NetworkCachePage", "BuildNetworkCache"),
        ("NetworkDemuxerPage", "BuildNetworkDemuxer"),
    ):
        require(f"{old_arm} => {old_method}(lang, tree, leafRows, canReset)" in build,
                f"UI17 builder route disappeared: {old_arm} -> {old_method}")
    require("NetworkCachePage => NetworkCachePage" in design_for
            and "NetworkDemuxerPage => NetworkDemuxerPage" in design_for,
            "UI17 network cache/demuxer routes disappeared")
    require("_ when SettingsBrowsePages.IsSemanticPage(groupKey) => groupKey" in design_for
            and "_ => null" in design_for,
            "the semantic/classic fallback arms changed")
    require("_ when SettingsBrowsePages.IsSemanticPage(design) =>" in build
            and "BuildSemanticDetail(design, tree, leafRows, canReset)" in build,
            "unrelated semantic pages no longer fall through to the shared semantic builder")
    require('internal const string NetworkCachePage = "cache";' in designs
            and 'internal const string NetworkDemuxerPage = "demuxer";' in designs
            and 'internal const string NetworkHttpPage = "http";' in designs
            and 'internal const string NetworkConnectionPage = "connection";' in designs,
            "network design ids drifted from the GroupOverride addresses")
    for symbol in PRESERVED_SEMANTIC_PAGES:
        require(f"SettingsBrowsePages.{symbol} =>" not in design_for
                and f"SettingsBrowsePages.{symbol} =>" not in build,
                f"{symbol}: intentionally preserved short page gained an explicit builder")
    require('internal const string NetworkStreamPage = "stream";' in designs
            and "NetworkStreamPage => NetworkStreamPage" in design_for
            and "NetworkStreamPage => BuildNetworkStream(lang, tree, leafRows, canReset)" in build,
            "the seven-row network/streaming short page must use the shared Shell")
    stream_body = method_body(designs, "private static SettingsShellPage BuildNetworkStream(")
    require("Title = lang.SectionGenStreamNetwork" in stream_body,
            "network/streaming shared page lost its existing localized title")
    require("AppendLeftovers(groups.Where(group => group.Items.Count > 0).ToList()," in stream_body
            and "leafRows, canReset)" in stream_body,
            "network/streaming page lost its leftover/empty-group fallback")
    require("NavigationTag" not in stream_body and "Row(tree" not in stream_body
            and "One(" not in stream_body and "CustomContent" not in stream_body
            and "wide:" not in stream_body and "DefaultExpanded" not in stream_body
            and "Note =" not in stream_body and "expander:" not in stream_body
            and "ShellUi22Group" not in stream_body,
            "network/streaming short page must stay one plain group reusing existing copy")
    stream_groups = list(STREAM_GROUP_RE.finditer(stream_body))
    require(len(stream_groups) == 1 and stream_body.count("Group(") == 1,
            "network/streaming short page must be exactly one uncaptioned group")
    stream_keys = re.findall(r'"([A-Za-z0-9_]+)"', stream_groups[0].group(1))
    require(stream_keys == EXPECTED_STREAM_KEYS,
            f"network/streaming short page rows changed: {stream_keys}")

    semantic_body = method_body(designs, "private static SettingsShellPage BuildSemanticDetail(")
    require(semantic_body.count("new()") == 1
            and "Caption = string.Empty" in semantic_body
            and "Items = Rows(tree, canReset, page.Keys)" in semantic_body
            and "AppendLeftovers(groups" in semantic_body,
            "the preserved audio/subtitle short pages must stay one uncaptioned shared-Shell group")

    # ---- authoritative live key tables and 63 + 91 + 73 totals -------------
    consts = dict(re.findall(r'internal const string (\w+(?:Page|Group))\s*=\s*"([^"]+)";', browse))
    audio_pages = parse_semantic_array(browse, "AudioPages", consts)
    subtitle_pages = parse_semantic_array(browse, "SubtitlesPages", consts)
    require(list(audio_pages) == list(EXPECTED_AUDIO_COUNTS)
            and {p: len(k) for p, k in audio_pages.items()} == EXPECTED_AUDIO_COUNTS,
            f"AudioPages table/order/counts changed: { {p: len(k) for p, k in audio_pages.items()} }")
    require(list(subtitle_pages) == list(EXPECTED_SUBTITLE_COUNTS)
            and {p: len(k) for p, k in subtitle_pages.items()} == EXPECTED_SUBTITLE_COUNTS,
            f"SubtitlesPages table/order/counts changed: { {p: len(k) for p, k in subtitle_pages.items()} }")
    for table_name, table in (("audio", audio_pages), ("subtitles", subtitle_pages)):
        flat = [key for keys in table.values() for key in keys]
        require(len(flat) == len(set(flat)), f"{table_name}: duplicate key across its semantic pages")
    all_audio = [key for keys in audio_pages.values() for key in keys]
    all_subtitles = [key for keys in subtitle_pages.values() for key in keys]
    require(len(all_audio) == 63 and len(all_subtitles) == 91,
            f"original audio/subtitle totals changed: {len(all_audio)} + {len(all_subtitles)}")

    network_block = browse[browse.index('"network" => key switch'):]
    network_block = network_block[:network_block.index("_ => null,")]
    explicit_network = {}
    for arm in re.finditer(r'((?:"[A-Za-z0-9_]+"\s*(?:or\s*)?)+)\s*=>\s*"([^"]+)"', network_block, re.S):
        for key in re.findall(r'"([A-Za-z0-9_]+)"', arm.group(1)):
            explicit_network[key] = arm.group(2)
    require(bool(explicit_network), "network GroupOverride explicit arm parsed to zero keys")
    section_network = dict(re.findall(r'_ when sectionId == "([^"]+)" => "([^"]+)"', network_block))
    require("SectionGenStreamCache" in section_network and "SectionGenStreamNetwork" in section_network
            and "SectionGenStreamDemuxer" in section_network,
            "a network section fallback arm disappeared")

    with tempfile.TemporaryDirectory() as temp:
        inventory_path = Path(temp) / "inventory.json"
        subprocess.run([sys.executable, str(ROOT / "tools" / "settings-inventory.py"),
                        "--json", str(inventory_path)], check=True, stdout=subprocess.DEVNULL)
        inv = json.loads(inventory_path.read_text(encoding="utf-8-sig"))
    rows = inv["rows"]
    by_key = {row["key"]: row for row in rows}
    require(len(by_key) == len(rows), "duplicate inventory keys prevent a full-key proof")

    network_groups = {}
    for row in rows:
        if row.get("browse_category") != "network":
            continue
        group = explicit_network.get(row["key"], section_network.get(row["section_id"], "section:" + str(row["section_id"])))
        network_groups.setdefault(group, []).append(row["key"])
    require({p: len(k) for p, k in network_groups.items()} == EXPECTED_NETWORK_COUNTS,
            f"network GroupOverride totals changed: { {p: len(k) for p, k in network_groups.items()} }")
    require(len(network_groups["stream"]) == 7
            and set(network_groups["stream"]) == set(stream_keys)
            and len(set(stream_keys)) == 7,
            "network/streaming single group no longer covers exactly its seven routed rows")
    all_network = [key for keys in network_groups.values() for key in keys]
    require(len(all_network) == len(set(all_network)) == 73, "network detail keys overlap or total != 73")
    combined = all_audio + all_subtitles + all_network
    require(len(combined) == 227 and len(set(combined)) == 227,
            "audio 63 + subtitle 91 + network 73 are not 227 distinct original keys")
    runtime_actions_present = set(audio_pages["audio-online"]) & RUNTIME_MUSIC_ACTIONS
    require(runtime_actions_present == RUNTIME_MUSIC_ACTIONS,
            "audio-online no longer routes all four runtime Action rows")
    for key in sorted(RUNTIME_MUSIC_ACTIONS):
        require(key in used_source, f"{key}: runtime Action definition disappeared")
    require("OptionType.Action" in used_source and "ActionHandler =" in used_source
            and "ActionStatus =" in used_source,
            "audio-online dynamic Action sources changed")
    missing_from_inventory = sorted(set(all_audio) - set(by_key))
    require(missing_from_inventory == sorted(RUNTIME_MUSIC_ACTIONS),
            "audio semantic rows differ from inventory beyond the known four runtime Actions: "
            f"{missing_from_inventory}")
    require(all(key in by_key for key in all_subtitles + all_network),
            "a subtitle/network routed key is missing from the live inventory")
    require(all(by_key[key].get("browse_category") == "subtitles" for key in all_subtitles)
            and all(by_key[key].get("browse_category") == "network" for key in all_network),
            "a subtitle/network table key is routed to the wrong category")
    for page_id, symbol in (
        ("audio-volume", "AudioVolumePage"), ("audio-output", "AudioOutputPage"),
        ("audio-external", "AudioExternalPage"), ("audio-quality", "AudioQualityPage"),
        ("audio-cover", "AudioCoverPage"), ("audio-online", "AudioOnlinePage"),
    ):
        require(consts.get(symbol) == page_id, f"{symbol}: semantic address drifted")
    for page_id, symbol in (
        ("subtitles-behavior", "SubtitlesBehaviorPage"), ("subtitles-style", "SubtitlesStylePage"),
        ("subtitles-position", "SubtitlesPositionPage"), ("subtitles-image", "SubtitlesImagePage"),
        ("subtitles-ass", "SubtitlesAssPage"), ("subtitles-filter", "SubtitlesFilterPage"),
    ):
        require(consts.get(symbol) == page_id, f"{symbol}: semantic address drifted")

    # ---- parse every UI22 builder and prove exact reviewed membership --------
    parsed_all = {}
    all_target_keys = []
    used_props = set()
    for page_id, (arm, method, _, expected_groups) in EXPECTED.items():
        body = method_body(designs, "private static SettingsShellPage " + method + "(")
        parsed = []
        for match in GROUP_RE.finditer(body):
            caption = match.group(1)
            keys = re.findall(r'"([A-Za-z0-9_]+)"', match.group(2))
            expander = match.group(3) == "true"
            parsed.append((caption, expander, keys))
        require(len(parsed) > 0, f"{page_id}: parsed zero groups")
        require(body.count("Group(lang.") == len(parsed),
                f"{page_id}: non-canonical group call not parseable by the UI22 contract")
        require(parsed == expected_groups,
                f"{page_id}: group caption/expander/membership differs from the reviewed UI22 layout: {parsed!r}")
        require(len(parsed) == len({caption for caption, _, _ in parsed}),
                f"{page_id}: duplicate group caption on one page")
        require(all(len(keys) >= 2 for _, _, keys in parsed),
                f"{page_id}: a one-row group was introduced")
        seen_expander = False
        for _, expander, _ in parsed:
            seen_expander |= expander
            require(not seen_expander or expander,
                    f"{page_id}: an ordinary group must precede every purpose-specific expander")
        flat = [key for _, _, keys in parsed for key in keys]
        require(len(flat) == len(set(flat)), f"{page_id}: a key is rendered more than once")
        if page_id in audio_pages:
            live = audio_pages[page_id]
        elif page_id in subtitle_pages:
            live = subtitle_pages[page_id]
        else:
            live = network_groups.get(page_id, [])
        require(len(live) > 0, f"{page_id}: live routing projection is empty")
        require(set(flat) == set(live),
                f"{page_id}: rendered key set differs from live routing: "
                f"missing={sorted(set(live) - set(flat))[:4]} extra={sorted(set(flat) - set(live))[:4]}")
        require(len(flat) == len(live), f"{page_id}: rendered count differs from live routing")
        parsed_all[page_id] = parsed
        used_props |= {caption for caption, _, _ in parsed}
        all_target_keys.extend(flat)
    require(len(all_target_keys) == len(set(all_target_keys)) == 67,
            "the six UI22 pages must cover 67 unique target keys")
    require(len(used_props) == 24, f"expected 24 distinct UI22 caption properties, got {len(used_props)}")

    # Every grouped key is on its real route and no route has moved categories.
    target_set = set(all_target_keys)
    for page_id in ("audio-output",):
        live = audio_pages[page_id]
        for key in live:
            require(SettingsBrowsePages_semantic_owner(audio_pages, key) == page_id,
                    f"{page_id}: {key} is not uniquely owned by AudioPages")
    for page_id in ("subtitles-position", "subtitles-ass", "subtitles-filter"):
        live = subtitle_pages[page_id]
        for key in live:
            require(SettingsBrowsePages_semantic_owner(subtitle_pages, key) == page_id,
                    f"{page_id}: {key} is not uniquely owned by SubtitlesPages")
    for page_id in ("http", "connection"):
        for key in network_groups[page_id]:
            row = by_key[key]
            group = explicit_network.get(key, section_network.get(row["section_id"]))
            require(group == page_id, f"{page_id}: {key} routes to {group!r}")

    # ---- conditional behavior, warnings and anchors stay on original Options -
    visible_body = method_body(actions_source, "private static bool ComputeVisible(")
    visibility_conditions = set(re.findall(r'nameof\(AppSettings\.(\w+)\)\s+when', visible_body))
    require(not (visibility_conditions & target_set),
            "a UI22 row gained a built-in visibility condition: "
            f"{sorted(visibility_conditions & target_set)}")
    enabled_body = method_body(actions_source, "private static bool ComputeEnabled(")
    enabled_conditions = set(re.findall(r'nameof\(AppSettings\.(\w+)\)\s+when', enabled_body))
    require(enabled_conditions & target_set == {"SubAssForceMargins"},
            f"UI22 enable rules changed: {sorted(enabled_conditions & target_set)}")
    require('nameof(AppSettings.SubAssForceMargins) when s.BlendSubtitles != "no" => false' in enabled_body,
            "ASS force-margins disable rule with subtitle blending was weakened")
    warning_body = method_body(actions_source, "private static string? ComputeWarning(")
    warning_conditions = set(re.findall(r'nameof\(AppSettings\.(\w+)\)\s+when', warning_body))
    require(warning_conditions & target_set == {"SubUseMargins", "SubAssForceMargins"},
            f"UI22 warning rules changed: {sorted(warning_conditions & target_set)}")
    require('nameof(AppSettings.SubUseMargins) when s.BlendSubtitles != "no"' in warning_body
            and 'nameof(AppSettings.SubAssForceMargins) when s.BlendSubtitles != "no"' in warning_body,
            "subtitle margin warning rules with subtitle blending were weakened")
    deps = method_body(actions_source, "private static readonly HashSet<string> WarningDependencyKeys")
    require("nameof(AppSettings.BlendSubtitles)" in deps,
            "BlendSubtitles no longer refreshes warning/disabled state")
    for caption, _, keys in parsed_all["subtitles-ass"]:
        if "SubAssForceMargins" in keys:
            require(set(keys) - {"SubAssForceMargins"},
                    f"{caption}: only conditioned row, group could become empty")
    for caption, _, keys in parsed_all["subtitles-position"]:
        if "SubUseMargins" in keys:
            require(set(keys) - {"SubUseMargins"},
                    f"{caption}: only warned row, group could become empty")

    # ---- shared Shell preservation: search, reset, editors, Action, focus ----
    require("if (_customizeMode || !string.IsNullOrWhiteSpace(SearchBox?.Text))" in navigation
            and "return null;" in navigation,
            "search/customize no longer falls back to the classic flat list (folded rows would be unreachable)")
    require("ShowDesignedPage(design, current)" in navigation and "ShowScopedOptions(rows);" in navigation,
            "designed/classic detail branches were removed")
    require("item.Setting?.IsVisible is false ? Visibility.Collapsed : Visibility.Visible" in row_source
            and "else if (e.PropertyName == nameof(Option.IsVisible))" in row_source
            and "Visibility = (sender as Option)?.IsVisible is false" in row_source,
            "shared rows no longer honor initial and dynamic IsVisible")
    require("if (setting.Type == OptionType.Action)" in row_source
            and "AddActionEditor(setting);" in row_source,
            "shared Shell row Action rendering was removed")
    require("_actionButtonsPanel = new SettingsFlowPanel" in row_source,
            "shared Action buttons no longer wrap in the FlowPanel")
    require("IsTabStop = true;" in row_source and "AutomationProperties.SetName(this, item.TitleText);" in row_source,
            "non-navigation row keyboard focus/name fallback was removed")
    require('Property="UseSystemFocusVisuals" Value="True"' in shell_styles,
            "shared Shell keyboard focus visuals were removed")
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
            "the page reset scope no longer filters by CanResetOption and current page keys")
    require("var editor = OptionEditorFactory.Create(setting);" in row_source
            and "Editor = editor;" in row_source,
            "shared rows no longer use OptionEditorFactory for the original Option control")
    require("_ when option.PickFolder || option.PickFile || option.OpenFolder => RowShape.Wide" in factory_source,
            "shared path editors lost their full-width shape")
    require("_ when option.Key == nameof(mpv_winui.AppContext.AppSetting.ScreenshotDirectory) => RowShape.Wide"
            in factory_source,
            "ScreenshotDirectory explicit Wide arm was removed")
    cookies_pos = read(SETTINGS / "SettingsPage.Options.Playback.cs").find(
        "Key = nameof(AppContext.AppSetting.CookiesFile)")
    require(cookies_pos >= 0, "CookiesFile definition disappeared")
    cookies_block = read(SETTINGS / "SettingsPage.Options.Playback.cs")[cookies_pos:cookies_pos + 1200]
    require("PickFile = true" in cookies_block and "OpenFolder = true" in cookies_block,
            "CookiesFile lost its picker/Open native edge on the new HTTP shared page")
    require("NetworkHttpPage => NetworkHttpPage" in design_for,
            "HTTP did not enter the shared Shell, leaving CookiesFile on the classic path")

    # ---- 24 captions: C# defaults, zh-CN/en-US, seven omit ------------------
    partial_path = LEXICON / "AppLang.Ui22Groups.cs"
    require(partial_path.exists(), "AppLang.Ui22Groups.cs is missing")
    partial_text = read(partial_path)
    applang = read(LEXICON / "AppLang.cs")
    declared_list = re.findall(r"public string (\w+) \{ get; set; \}", partial_text)
    declared = set(declared_list)
    require(len(declared_list) == len(declared) == 24,
            "AppLang.Ui22Groups.cs must declare exactly 24 unique properties")
    require(all(prop.startswith(PREFIX) for prop in declared),
            "UI22 partial contains a property outside the ShellUi22Group family")
    require(declared == used_props,
            "UI22 partial properties differ from captions used by the six builders: "
            f"{sorted(used_props ^ declared)}")
    default_matches = re.findall(
        r'public string (\w+) \{ get; set; \} = "((?:[^"\\]|\\.)*)";', partial_text)
    group_defaults = {name: json.loads('"' + value + '"') for name, value in default_matches}
    require(set(group_defaults) == declared, "every UI22 property must declare an English runtime default")
    require("internal void RestoreUi22GroupFallback()" in partial_text,
            "AppLang.Ui22Groups.cs lacks RestoreUi22GroupFallback")
    restore_body = method_body(partial_text, "internal void RestoreUi22GroupFallback()")
    for prop in declared:
        require(f"{prop} = defaults.{prop};" in restore_body,
                f"RestoreUi22GroupFallback omits {prop}")
    require(applang.count("RestoreUi22GroupFallback();") == 1,
            "AppLang.ApplyJson must restore the UI22 family exactly once before overlay")
    order_markers = [
        "RestoreSettingsGroupFallback();", "RestoreSettingsDetailGroupFallback();",
        "RestoreUi18GroupFallback();", "RestoreUi19Fallback();",
        "RestoreUi20GroupFallback();", "RestoreUi21GroupFallback();",
        "RestoreUi22GroupFallback();", "var map = WritablePropertyMap();",
    ]
    positions = [applang.find(marker) for marker in order_markers]
    require(all(pos >= 0 for pos in positions) and positions == sorted(positions),
            "the UI16..UI22 fallback restores must run in order before ApplyJson overlays the file")
    require(not partial_path.read_bytes().startswith(b"\xef\xbb\xbf")
            and b"\r" not in partial_path.read_bytes(),
            "AppLang.Ui22Groups.cs must stay UTF-8 without BOM and LF")

    lang_files = sorted(LANGUAGES.glob("*.json"))
    require(len(lang_files) == 9, f"expected 9 language files, found {len(lang_files)}")
    raw_langs = {path.stem: path.read_bytes() for path in lang_files}
    for stem in ("en-US", "zh-CN"):
        require(raw_langs[stem].startswith(b"\xef\xbb\xbf") and b"\r" not in raw_langs[stem],
                f"{stem}.json must keep its UTF-8 BOM + LF encoding")
    langs = {path.stem: json.loads(read(path)) for path in lang_files}
    require(set(langs) == {"en-US", "zh-CN", *NON_TARGET_LANGUAGES},
            f"language file set changed: {sorted(langs)}")
    for prop in sorted(declared):
        en_value = langs["en-US"].get(prop)
        zh_value = langs["zh-CN"].get(prop)
        require(isinstance(en_value, str) and en_value.strip(), f"en-US: empty or missing {prop}")
        require(isinstance(zh_value, str) and zh_value.strip(), f"zh-CN: empty or missing {prop}")
        require(group_defaults[prop] == en_value, f"C# English default differs from en-US for {prop}")
        require(zh_value != en_value, f"zh-CN must carry an authored caption, not copied English: {prop}")
        require(len(zh_value) <= 12, f"zh-CN caption too long: {prop}={zh_value!r}")
        require(len(en_value) <= 30, f"en-US caption too long: {prop}={en_value!r}")
        require("\n" not in zh_value and "\n" not in en_value, f"caption has a line break: {prop}")
        for stem in NON_TARGET_LANGUAGES:
            require(prop not in langs[stem],
                    f"{stem}: {prop} must be omitted so the scoped English fallback applies")
    require(len({langs["en-US"][prop] for prop in declared}) == 24, "English UI22 captions contain duplicates")
    require(len({langs["zh-CN"][prop] for prop in declared}) == 24, "Chinese UI22 captions contain duplicates")
    for stem in NON_TARGET_LANGUAGES:
        require(not any(str(key).startswith(PREFIX) for key in langs[stem]),
                f"{stem}: must not carry any UI22 caption copy")

    loc_checker = read(ROOT / "tools" / "check-localization.py")
    require("UI22_BILINGUAL_GROUP_KEYS = frozenset({" in loc_checker
            and "AppLang.Ui22Groups.cs" in loc_checker
            and all(f'"{prop}"' in loc_checker for prop in declared),
            "check-localization.py does not pin the exact UI22 family/partial")
    for old_family in ("UI16_BILINGUAL_GROUP_KEYS", "UI17_BILINGUAL_GROUP_KEYS",
                       "UI18_BILINGUAL_GROUP_KEYS", "UI19_BILINGUAL_KEYS",
                       "UI20_BILINGUAL_GROUP_KEYS", "UI21_BILINGUAL_GROUP_KEYS"):
        require(old_family in loc_checker, f"a prior localization fallback family was removed: {old_family}")

    # ---- summary -----------------------------------------------------------
    summaries = []
    total_direct = 0
    total_folded = 0
    for page_id in EXPECTED:
        groups = parsed_all[page_id]
        direct = sum(len(keys) for _, exp, keys in groups if not exp)
        folded = sum(len(keys) for _, exp, keys in groups if exp)
        total_direct += direct
        total_folded += folded
        summaries.append(f"{page_id} {sum(len(keys) for _, _, keys in groups)} "
                         f"in {len(groups)} groups ({sum(1 for _, exp, _ in groups if exp)} expanders)")
    print("UI22 OK: " + "; ".join(summaries)
          + f"; 67 unique keys; {total_direct} direct / {total_folded} folded rows; "
            "24 bilingual runtime captions; totals audio=63 subtitles=91 network=73 (227 unique); "
            "short external/cover/online/image pages preserved; stream is one uncaptioned shared-Shell group; "
            "conditions/reset/Action/search/focus/path-editor wiring intact")


def SettingsBrowsePages_semantic_owner(table, key):
    owners = [page_id for page_id, keys in table.items() if key in keys]
    require(len(owners) == 1, f"{key}: semantic owner count {len(owners)}")
    return owners[0]
if __name__ == "__main__":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    main()
