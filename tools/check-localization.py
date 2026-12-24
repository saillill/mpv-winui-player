#!/usr/bin/env python3
"""Check localization consistency for mpv-winui-player.

* Every writable AppLang property must exist in en-US/zh-CN and in each
  language file, except the exact UI16, UI17, UI18, UI19, UI20, UI21, UI22,
  UI25, UI26 and UI28 bilingual keys, which only the seven non-target files omit
  and resolve to their C# English defaults, plus the pinned P0j A-B action
  keys, which those seven omit and the player maps back to its original label.
* menus.json labelKey values must exist in AppLang; action values must be in
  the whitelist parsed from MpvPlayerPage_MenuBar.cs.
* menus.json structure must match tools/menus.schema.json (validated inline,
  without a jsonschema dependency).
* Optional --xaml-audit prints hardcoded UI strings found in XAML.

Exit code 1 on errors, 2 on internal failure.
"""

import argparse
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

# UI16 group captions are authored in zh-CN and English only. The other seven
# files omit these exact keys; AppLang.RestoreSettingsGroupFallback supplies the
# English defaults. This is deliberately a pinned key list and file list, never
# a prefix/pattern exemption: old keys and en-US/zh-CN remain fully mandatory.
UI16_BILINGUAL_FALLBACK_LANGUAGES = frozenset({
    "de-DE", "es-ES", "fr-FR", "ja-JP", "ko-KR", "ru-RU", "zh-TW",
})
UI16_BILINGUAL_GROUP_KEYS = frozenset({
    "ShellGroupWindowStartup", "ShellGroupWindowSize", "ShellGroupWindowLook",
    "ShellGroupWindowTitle", "ShellGroupPointerDrag", "ShellGroupTaskbarCapture",
    "ShellGroupWindowLimits", "ShellGroupWindowState", "ShellGroupDiscs",
    "ShellGroupPlaybackTime", "ShellGroupExtraFiles", "ShellGroupArchives",
    "ShellGroupTitleCover", "ShellGroupColorLevels", "ShellGroupAspectRotation",
    "ShellGroupZoomAlign", "ShellGroupBackgroundOverlay", "ShellGroupAspectDetails",
    "ShellGroupCropMargins", "ShellGroupFrameLatency", "ShellGroupHdrOutput",
    "ShellGroupIccCalibration", "ShellGroupIccDetails", "ShellGroupPeakDetection",
    "ShellGroupOutputTuning",
})

# P0j A-B action labels are authored only in zh-CN and en-US. The other seven
# files omit these exact keys; the player maps those languages back to
# ControlBarIconAbLoop, their original localized label.
AB_LOOP_ACTION_KEYS = frozenset({
    "ControlBarAbLoopSetStart",
    "ControlBarAbLoopSetEnd",
    "ControlBarAbLoopClear",
})

# UI17 detail-group captions use the same scoped fallback shape: zh-CN and
# en-US author them, the seven other files omit them, and AppLang restores
# only this separately pinned family before overlay.
UI17_BILINGUAL_GROUP_KEYS = frozenset({
    "ShellDetailGroupVolumeMute", "ShellDetailGroupLoudnessLeveling", "ShellDetailGroupSpeedSync", "ShellDetailGroupGainLimits",
    "ShellDetailGroupLoudnessDetails", "ShellDetailGroupPitchSyncTuning", "ShellDetailGroupBufferGapless", "ShellDetailGroupDownmixDynamics",
    "ShellDetailGroupStartupFallback", "ShellDetailGroupResampling", "ShellDetailGroupDecodeQueue", "ShellDetailGroupThreadsDemuxer",
    "ShellDetailGroupSubtitleLanguage", "ShellDetailGroupSubtitleLoading", "ShellDetailGroupSubtitleDisplay", "ShellDetailGroupSubtitleEncoding",
    "ShellDetailGroupSdhFilter", "ShellDetailGroupSubtitleSources", "ShellDetailGroupSubtitleFont", "ShellDetailGroupSubtitleEmphasis",
    "ShellDetailGroupSubtitleColorOutline", "ShellDetailGroupSubtitleScalingDetails", "ShellDetailGroupSubtitleFontDetails", "ShellDetailGroupSubtitleBorderBlur",
    "ShellDetailGroupSubtitleBitmapCache", "ShellDetailGroupNetworkCache", "ShellDetailGroupBufferWait", "ShellDetailGroupReadaheadPrefetch",
    "ShellDetailGroupResumeThresholds", "ShellDetailGroupCacheFilesShutdown", "ShellDetailGroupCachePlayback", "ShellDetailGroupBuffersThreads",
    "ShellDetailGroupDemuxerBasics", "ShellDetailGroupFormatProbing", "ShellDetailGroupLavfReadForwarding", "ShellDetailGroupMatroskaCompat",
    "ShellDetailGroupSubtitlePreroll", "ShellDetailGroupRawAudio", "ShellDetailGroupRawVideo",
})

# UI18 screen-display detail captions: same scoped fallback shape, separately
# pinned so a future edit cannot widen either exemption family.
UI18_BILINGUAL_GROUP_KEYS = frozenset({
    "ShellUi18GroupOsdSeekHints", "ShellUi18GroupOsdProgressScale", "ShellUi18GroupOsdStartupMessage",
    "ShellUi18GroupOsdTextInfo", "ShellUi18GroupOsdTextColors", "ShellUi18GroupOsdOutlineSelection",
    "ShellUi18GroupOsdBasicMetadata", "ShellUi18GroupOsdMediaTypes", "ShellUi18GroupOsdAutohideDetails",
    "ShellUi18GroupOsdTextLayout", "ShellUi18GroupOsdFontShaping", "ShellUi18GroupOsdProgressBar",
    "ShellUi18GroupOsdTextStatus", "ShellUi18GroupOsdCacheCleanup",
})

# UI19 configuration & tools copy: two short config-row descriptions and four
# component-centre labels. Same scoped fallback shape, separately pinned so it
# cannot widen UI16/17/18 or future exemptions.
UI19_BILINGUAL_KEYS = frozenset({
    "ShellUi19ConfigImportHelp", "ShellUi19ConfigMpvConfHelp", "ShellUi19CatalogTitle",
    "ShellUi19GroupComponents", "ShellUi19Details", "ShellUi19Notes",
})

# UI20 video detail captions: 29 short group headings, authored only in
# zh-CN/en-US with the same scoped fallback shape. The exact family and
# partial below are pinned separately; no prior exemption is widened.
UI20_BILINGUAL_GROUP_KEYS = frozenset({
    "ShellUi20GroupAntiRingPrecision", "ShellUi20GroupBackgroundComposition",
    "ShellUi20GroupColorDither", "ShellUi20GroupColorLut",
    "ShellUi20GroupD3d11Details", "ShellUi20GroupDecodeMemory",
    "ShellUi20GroupDecodeMode", "ShellUi20GroupDecodeQueue",
    "ShellUi20GroupDecodeThreads", "ShellUi20GroupDecoderBehavior",
    "ShellUi20GroupDisplayScale", "ShellUi20GroupFpsOverride",
    "ShellUi20GroupFrameDrop", "ShellUi20GroupFrameLatency",
    "ShellUi20GroupGraphicsApi", "ShellUi20GroupLegacyAvif",
    "ShellUi20GroupLegacyDirect3d", "ShellUi20GroupLegacyJpegPng",
    "ShellUi20GroupLegacyShotPaths", "ShellUi20GroupLegacyWebpJxl",
    "ShellUi20GroupPresentation", "ShellUi20GroupScaleAlgorithms",
    "ShellUi20GroupScheduleTags", "ShellUi20GroupShotBehavior",
    "ShellUi20GroupShotFormat", "ShellUi20GroupShotSave",
    "ShellUi20GroupSyncInterpolation", "ShellUi20GroupSyncTuning",
    "ShellUi20GroupTimingImage",
})

# UI21 desktop detail captions: 27 short group headings for appearance, input,
# playback, encoding, colour/GPU and configuration. Same scoped fallback shape;
# the exact family and partial below are pinned separately, no prior exemption
# is widened.
UI21_BILINGUAL_GROUP_KEYS = frozenset({
    "ShellUi21GroupAppearanceTheme", "ShellUi21GroupAppearanceBackdropFont",
    "ShellUi21GroupAppearanceControlBar", "ShellUi21GroupAppearanceMpvOverlay",
    "ShellUi21GroupInputKeyboard", "ShellUi21GroupInputPointer",
    "ShellUi21GroupInputMpvCapture", "ShellUi21GroupInputTouchWheel",
    "ShellUi21GroupInputKeyBuffer", "ShellUi21GroupPlaybackPause",
    "ShellUi21GroupPlaybackSchedule", "ShellUi21GroupPlaybackResume",
    "ShellUi21GroupPlaybackRenderSeek", "ShellUi21GroupPlaybackHistoryDetails",
    "ShellUi21GroupEncodingVideo", "ShellUi21GroupEncodingAudio",
    "ShellUi21GroupEncodingContainer", "ShellUi21GroupEncodingMetadata",
    "ShellUi21GroupColorManagement", "ShellUi21GroupColorGpuOutput",
    "ShellUi21GroupColorDetails", "ShellUi21GroupColorGpuBackendDetails",
    "ShellUi21GroupConfigFiles", "ShellUi21GroupConfigProfiles",
    "ShellUi21GroupConfigScripts", "ShellUi21GroupConfigBuiltinLoaders",
    "ShellUi21GroupConfigRunMode",
})

# UI22 remaining audio/subtitle/network detail captions: 24 short group
# headings authored only in zh-CN/en-US. Same scoped fallback shape; the exact
# family and partial below are pinned separately, no prior exemption widens.
UI22_BILINGUAL_GROUP_KEYS = frozenset({
    "ShellUi22GroupAudioDeviceExclusive", "ShellUi22GroupAudioChannelsPassthrough",
    "ShellUi22GroupAudioSampleFormat", "ShellUi22GroupAudioWasapiReporting",
    "ShellUi22GroupSubtitlePlacement", "ShellUi22GroupSubtitleDelay",
    "ShellUi22GroupSubtitleMargins", "ShellUi22GroupSubtitleTimingRepair",
    "ShellUi22GroupSubtitleSecondaryLayout", "ShellUi22GroupAssRenderingBlending",
    "ShellUi22GroupAssFontsScalingAlignment", "ShellUi22GroupAssStyleCustomization",
    "ShellUi22GroupAssLibassDetails", "ShellUi22GroupSubtitleRegexFilter",
    "ShellUi22GroupSubtitleTimingRate", "ShellUi22GroupSubtitleTextDetails",
    "ShellUi22GroupSubtitleDurationEnd", "ShellUi22GroupHttpRequestHeaders",
    "ShellUi22GroupHttpCookiesSignin", "ShellUi22GroupHttpTlsCertificates",
    "ShellUi22GroupCurlBackendProtocol", "ShellUi22GroupCurlProxyTimeouts",
    "ShellUi22GroupCurlRedirectsRetries", "ShellUi22GroupCurlBuffersRanges",
})

# UI25 customize-exit feedback: one short status message authored only in
# zh-CN/en-US. Same scoped fallback shape, separately pinned so no prior
# exemption can widen.
UI25_BILINGUAL_KEYS = frozenset({
    "CustomizeSaveFailedNotice",
})

# UI26 customize-layout surface captions: four short labels authored only in
# zh-CN/en-US. Same scoped fallback shape, separately pinned so no prior
# exemption can widen.
UI26_BILINGUAL_KEYS = frozenset({
    "CustomizeTreeTitle", "CustomizeTreeAdd", "CustomizeTreeAddHint",
    "CustomizeHiddenBadge",
})

# UI28 top-level settings categories and the split general-application card:
# twelve captions authored only in zh-CN/en-US. Same scoped fallback shape,
# separately pinned so no prior exemption can widen.
UI28_BILINGUAL_KEYS = frozenset({
    "ShellUi28CategoryGeneral", "ShellUi28CategoryAppearance",
    "ShellUi28CategoryPlayback", "ShellUi28CategoryVideo",
    "ShellUi28CategoryAudio", "ShellUi28CategorySubtitles",
    "ShellUi28CategoryMusic", "ShellUi28CategoryNetwork",
    "ShellUi28CategoryShortcutsActions", "ShellUi28CategoryComponents",
    "ShellUi28CategoryAbout", "ShellUi28GeneralApplicationDescription",
})

# UI32 settings-reset confirmation: one short scope-neutral format string
# authored only in zh-CN/en-US. Same scoped fallback shape, separately pinned
# so no prior exemption can widen.
UI32_BILINGUAL_KEYS = frozenset({
    "SettingsResetScopeConfirm",
})

for stream in (sys.stdout, sys.stderr):
    try:
        stream.reconfigure(encoding="utf-8", errors="replace")
    except (AttributeError, ValueError):
        pass


def parse_applang_props(src: Path) -> set[str]:
    text = src.read_text(encoding="utf-8")
    return set(re.findall(r"public string (\w+) \{ get; set; \}", text))


def parse_applang_props_all() -> set[str]:
    """AppLang properties from the hand-written class AND every partial.

    AppLang is spread over three files and all three must be read:

      * AppLang.cs               -- the hand-written vocabulary
      * AppLang.Gen.cs           -- the SchemaLabel_*/SchemaDesc_* the generator
                                    emits for the schema rows
      * AppLang.Sections.Gen.cs  -- the generated section captions and
                                    descriptions (SectionGen*/SectionDescGen*)

    Reading only the first inverts the result: generated properties that ARE
    claimed by AppLang get reported as "extra keys" in the language files, and
    the real gap -- the generated keys missing from every language file -- is
    hidden under that noise.

    Globbed rather than listed, so a fourth partial cannot reintroduce the bug.

    Note this deliberately does NOT include CustomizeStrings: those keys are a
    companion table *by design* (see its class docstring -- reflection cannot
    tell an English property default from a user-set value, so the customize
    shell keeps its own surface). They still show up as extra keys, which is
    now correct and expected; the message says so.
    """
    lang_dir = ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
    props: set[str] = set()
    for path in sorted(lang_dir.glob("AppLang*.cs")):
        props |= parse_applang_props(path)
    return props


def _summarise(keys) -> str:
    """Count keys by family: SchemaLabel_Mpv_x and SchemaLabel_Mpv_y are one line.

    A family is the leading CamelCase word -- matched lazily up to the next
    capital, which is what keeps `CustomizeAddCategoryOption` from collapsing to
    its whole self and `SchemaLabel_Mpv_ad` from doing the same. Without this, a
    systematic gap (724 keys) and an incidental one (6 keys) look the same on
    the console: an unreadable wall that people learn to scroll past, which is
    how the 724 stayed invisible for a week.
    """
    counts: dict[str, int] = {}
    for key in keys:
        m = re.match(r"([A-Z][a-z]+)", key)
        family = (m.group(1) + "*") if m else key
        counts[family] = counts.get(family, 0) + 1
    return ", ".join(f"{n}x {fam}" for fam, n in
                     sorted(counts.items(), key=lambda kv: (-kv[1], kv[0])))


def parse_menu_actions(src: Path) -> set[str]:
    text = src.read_text(encoding="utf-8")
    # Actions are registered via RegisterMenuAction("id", handler) in the
    # static constructor (no more switch case list).
    return set(re.findall(r'RegisterMenuAction\("([\w-]+)"', text))


def walk_menus(items, props: set[str], actions: set[str], errors: list[str], path: str = "root"):
    for item in items:
        if item.get("separator"):
            continue
        if "children" in item:
            walk_menus(
                item["children"],
                props,
                actions,
                errors,
                path + "/" + str(item.get("id", "?")),
            )
            continue
        label = item.get("labelKey")
        if label and label not in props:
            errors.append(f"menus.json: unknown labelKey '{label}' at {path}")
        action = item.get("action")
        if action and action not in actions:
            errors.append(f"menus.json: unknown action '{action}' at {path}")
        if not action and not item.get("mpvCommand"):
            errors.append(f"menus.json: item has neither action nor mpvCommand at {path}")


def validate_menu_schema(items, errors: list[str], path: str = "root"):
    """Structural validation mirroring tools/menus.schema.json.

    Kept dependency-free (no jsonschema package): every item is either a
    separator, a submenu (children), or a leaf with id + labelKey and one of
    action/mpvCommand.
    """
    for index, item in enumerate(items):
        item_path = f"{path}[{index}]"
        if not isinstance(item, dict):
            errors.append(f"menus.json: item at {item_path} is not an object")
            continue
        if item.get("separator") is True:
            continue
        if "children" in item:
            if not isinstance(item["children"], list):
                errors.append(f"menus.json: children at {item_path} is not an array")
                continue
            if not item.get("id"):
                errors.append(f"menus.json: submenu at {item_path} has no id")
            validate_menu_schema(
                item["children"],
                errors,
                item_path + "/" + str(item.get("id", "?")),
            )
            continue
        if not item.get("id"):
            errors.append(f"menus.json: item at {item_path} has no id")
        if not item.get("labelKey"):
            errors.append(f"menus.json: item at {item_path} has no labelKey")
        if not item.get("action") and not item.get("mpvCommand"):
            errors.append(f"menus.json: item at {item_path} has neither action nor mpvCommand")


def validate_scene_menus(props: set[str], errors: list[str], warnings: list[str]) -> None:
    """Check Menus/menus.scenes.json against AppLang, the action registry and
    the four scene registrations.

    What is checked, and why each one is a real failure mode:

      * every labelKey exists in AppLang -- a typo renders the raw property
        name in a right-click menu, which looks deliberate and is wrong;
      * every action is registered by one of the four scene tables -- the
        planner drops an unknown action at open time, so this is the only place
        a typo is caught before a user right-clicks and finds a missing line;
      * `hidden` is only used here, never in menus.json -- the menu bar builder
        does not read it, so putting it there is a silent no-op;
      * a leaf has exactly one of action / mpvCommand / componentId / dynamic;
      * ids are unique within a scene -- two entries with the same id make the
        editor's tree ambiguous and the file impossible to hand-edit safely.

    The action whitelist is read from the player page's four static arrays, so
    the check and the registration cannot drift: adding an id to the page without
    adding it here is caught by the "registered but unlisted" warning below.
    """
    scenes_path = ROOT / "src" / "mpvw-app" / "Menus" / "menus.scenes.json"
    if not scenes_path.exists():
        errors.append("menus.scenes.json missing (bundled scene defaults are required)")
        return

    scenes = json.loads(scenes_path.read_text(encoding="utf-8-sig"))
    if scenes.get("schemaVersion") != 1:
        errors.append(
            f"menus.scenes.json: unexpected schemaVersion {scenes.get('schemaVersion')!r}")

    scene_ids = scenes.get("scenes")
    if not isinstance(scene_ids, list) or not scene_ids:
        errors.append("menus.scenes.json: no scenes array")
        return

    known = parse_scene_action_ids()
    seen_scenes: set[str] = set()
    seen_actions: set[str] = set()

    def walk(items, scene: str, path: str) -> None:
        ids: set[str] = set()
        for index, item in enumerate(items):
            item_path = f"{path}[{index}]"
            if not isinstance(item, dict):
                errors.append(f"menus.scenes.json: {item_path} is not an object")
                continue
            if item.get("separator") is True:
                continue

            item_id = item.get("id")
            if item_id:
                if item_id in ids:
                    errors.append(
                        f"menus.scenes.json: duplicate id '{item_id}' in scene '{scene}'")
                ids.add(item_id)

            label = item.get("labelKey")
            if label and label not in props:
                errors.append(
                    f"menus.scenes.json: unknown labelKey '{label}' at {item_path}")

            if "children" in item:
                walk(item["children"], scene, item_path + "/" + str(item_id or "?"))
                continue

            if item.get("dynamic"):
                continue

            action = item.get("action")
            if action:
                seen_actions.add(action)
                if action not in known:
                    errors.append(
                        f"menus.scenes.json: action '{action}' is not registered by any "
                        f"scene action table ({item_path})")

            means = [bool(action), bool(item.get("mpvCommand")),
                     bool(item.get("componentId")), bool(item.get("dynamic"))]
            if sum(means) != 1:
                errors.append(
                    f"menus.scenes.json: {item_path} must have exactly one of "
                    f"action / mpvCommand / componentId / dynamic "
                    f"(has {sum(means)})")

            if not item.get("labelKey") and not item.get("label") and not item.get("componentId"):
                errors.append(
                    f"menus.scenes.json: {item_path} has no labelKey, label or componentId")

            if item.get("hidden") is not None and not isinstance(item.get("hidden"), bool):
                errors.append(
                    f"menus.scenes.json: {item_path} hidden must be true/false, "
                    f"not a string (the scene file has no expression evaluator)")

    for section in scene_ids:
        scene_name = section.get("id")
        if scene_name in seen_scenes:
            errors.append(f"menus.scenes.json: duplicate scene '{scene_name}'")
        seen_scenes.add(scene_name)
        if scene_name not in SCENE_WIRE_NAMES:
            errors.append(
                f"menus.scenes.json: unknown scene '{scene_name}' "
                f"(expected one of {', '.join(sorted(SCENE_WIRE_NAMES))})")
        walk(section.get("items") or [], str(scene_name), str(scene_name))

    if seen_scenes != SCENE_WIRE_NAMES:
        missing = SCENE_WIRE_NAMES - seen_scenes
        if missing:
            errors.append(
                f"menus.scenes.json: no defaults for scene(s) {', '.join(sorted(missing))}; "
                f"the store would render an empty menu there")

    # `hidden` is a scene-only field. menus.json is read by MenuBarBuilder, which
    # never looks at it, so an entry there would be silently visible-but-ignored.
    menus_path = ROOT / "src" / "mpvw-app" / "Menus" / "menus.json"
    if menus_path.exists():
        bar = json.loads(menus_path.read_text(encoding="utf-8-sig"))

        def find_hidden(items, path: str) -> None:
            for index, item in enumerate(items):
                if isinstance(item, dict) and "hidden" in item:
                    errors.append(
                        f"menus.json: 'hidden' at {path}[{index}] is a scene-only field; "
                        f"the menu bar builder ignores it")
                if isinstance(item, dict) and isinstance(item.get("children"), list):
                    find_hidden(item["children"], path + "/" + str(item.get("id", "?")))

        find_hidden(bar, "menus")

    unlisted = known - seen_actions
    if unlisted:
        warnings.append(
            f"scene actions registered but not used by the bundled defaults: "
            f"{', '.join(sorted(unlisted))}")


# The scene wire names, duplicated here on purpose: this script is the only
# thing that can tell a renamed scene in SceneKind.cs from a stale defaults file,
# and importing the C# would mean building it first.
SCENE_WIRE_NAMES = {"playerView", "libraryCard", "musicPage", "queue"}


def parse_scene_action_ids() -> set[str]:
    """Every action id the four scene tables register.

    Read from the arrays rather than by running the code, for the same reason
    parse_menu_actions reads RegisterMenuAction calls: the check runs without a
    build. Two files are read because the player-view ids live beside the menu
    bar's registry and the other three live with their surfaces.
    """
    src = ROOT / "src" / "mpvw-app" / "Domains" / "Playback"
    ids: set[str] = set()
    for name in ("MpvPlayerPage_SceneActions.cs", "MpvPlayerPage_SceneMenu.cs"):
        path = src / name
        if not path.exists():
            continue
        text = path.read_text(encoding="utf-8")
        for match in re.finditer(r'^\s*"([\w-]+)",\s*$', text, re.MULTILINE):
            ids.add(match.group(1))
    if not ids:
        # A check that parses zero ids is a broken check, not a passing one.
        raise SystemExit("check-localization: could not parse any scene action ids")
    return ids


def validate_scene_feature_catalog(props: set[str], errors: list[str]) -> None:
    """The menu editor's add-feature list is a discoverable superset of the
    scene action tables.  A stale label key here is just as user-visible as a
    stale bundled entry, but it lives in C# rather than in menus.scenes.json.
    """
    catalog = ROOT / "src" / "mpvw-app" / "Domains" / "Menu" / "MenuEditor" / "SceneFeatureCatalog.cs"
    planner = ROOT / "src" / "mpvw-app" / "Domains" / "Menu" / "Scene" / "SceneMenuPlanner.cs"
    if not catalog.exists():
        errors.append("SceneFeatureCatalog.cs missing (menu editor has no add-feature list)")
        return

    text = catalog.read_text(encoding="utf-8-sig")
    pattern = re.compile(
        r'new\("([^"]+)",\s*"([^"]+)",\s*(null|"[^"]*"),\s*(null|"[^"]*")')
    matches = list(pattern.finditer(text))
    if len(matches) < 20:
        errors.append(f"SceneFeatureCatalog: parsed only {len(matches)} entries")
        return

    known_actions = parse_scene_action_ids()
    block_text = planner.read_text(encoding="utf-8-sig")
    block_match = re.search(
        r'class SceneDynamicBlocks\s*\{(.*?)\n\}',
        block_text,
        re.DOTALL,
    )
    known_blocks = (
        set(re.findall(r'public const string \w+\s*=\s*"([^"]+)"', block_match.group(1)))
        if block_match else set()
    )
    if not known_blocks:
        errors.append("SceneFeatureCatalog: could not parse SceneDynamicBlocks")

    seen_ids: set[str] = set()
    catalog_actions: set[str] = set()
    for match in matches:
        item_id, label_key, action_literal, command_literal = match.groups()
        if item_id in seen_ids:
            errors.append(f"SceneFeatureCatalog: duplicate id '{item_id}'")
        seen_ids.add(item_id)
        if label_key not in props:
            errors.append(f"SceneFeatureCatalog: unknown labelKey '{label_key}' for '{item_id}'")
        action = None if action_literal == "null" else action_literal.strip('"')
        command = None if command_literal == "null" else command_literal.strip('"')
        if action:
            catalog_actions.add(action)
            if action not in known_actions:
                errors.append(
                    f"SceneFeatureCatalog: action '{action}' is not registered by a scene action table")
        elif command is None and item_id not in known_blocks:
            errors.append(
                f"SceneFeatureCatalog: '{item_id}' has no action, command or dynamic block")

    for action in sorted(known_actions - catalog_actions):
        errors.append(f"SceneFeatureCatalog: registered scene action '{action}' is not offered in the editor")
    for block in sorted(known_blocks - seen_ids):
        errors.append(f"SceneFeatureCatalog: dynamic block '{block}' is not offered in the editor")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--xaml-audit",
        action="store_true",
        help="also scan XAML for hardcoded UI strings",
    )
    parser.add_argument(
        "--languages",
        default="",
        metavar="zh-CN,en-US",
        help=(
            "only check these language files (comma-separated stems). The default "
            "checks all nine, which is the honest state: the generated Schema* "
            "layer and the seven non-CJK languages are known-incomplete and "
            "registered as an exception in docs/settings-contract.md §4."
        ),
    )
    args = parser.parse_args()

    props = parse_applang_props_all()
    if not props:
        print("ERROR: could not parse AppLang properties", file=sys.stderr)
        return 2

    errors: list[str] = []
    warnings: list[str] = []
    group_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                     / "AppLang.SettingsGroups.cs")
    declared_group_contract = set()
    if group_partial.exists():
        declared_group_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", group_partial.read_text(encoding="utf-8-sig")))
    if declared_group_contract != UI16_BILINGUAL_GROUP_KEYS:
        errors.append(
            "AppLang.SettingsGroups.cs differs from the pinned UI16 bilingual fallback contract: "
            + str(sorted(declared_group_contract ^ UI16_BILINGUAL_GROUP_KEYS)))
    # Even if the partial drifts, never let the exemption exceed the pinned list.
    allowed_fallback_keys = declared_group_contract & UI16_BILINGUAL_GROUP_KEYS
    allowed_fallback_keys |= AB_LOOP_ACTION_KEYS
    detail_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                      / "AppLang.SettingsDetailGroups.cs")
    declared_detail_contract = set()
    if detail_partial.exists():
        declared_detail_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", detail_partial.read_text(encoding="utf-8-sig")))
    if declared_detail_contract != UI17_BILINGUAL_GROUP_KEYS:
        errors.append(
            "AppLang.SettingsDetailGroups.cs differs from the pinned UI17 bilingual fallback contract: "
            + str(sorted(declared_detail_contract ^ UI17_BILINGUAL_GROUP_KEYS)))
    # Never let a drifted UI17 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_detail_contract & UI17_BILINGUAL_GROUP_KEYS
    ui18_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui18Groups.cs")
    declared_ui18_contract = set()
    if ui18_partial.exists():
        declared_ui18_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui18_partial.read_text(encoding="utf-8-sig")))
    if declared_ui18_contract != UI18_BILINGUAL_GROUP_KEYS:
        errors.append(
            "AppLang.Ui18Groups.cs differs from the pinned UI18 bilingual fallback contract: "
            + str(sorted(declared_ui18_contract ^ UI18_BILINGUAL_GROUP_KEYS)))
    # Never let a drifted UI18 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui18_contract & UI18_BILINGUAL_GROUP_KEYS
    ui19_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui19.cs")
    declared_ui19_contract = set()
    if ui19_partial.exists():
        declared_ui19_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui19_partial.read_text(encoding="utf-8-sig")))
    if declared_ui19_contract != UI19_BILINGUAL_KEYS:
        errors.append(
            "AppLang.Ui19.cs differs from the pinned UI19 bilingual fallback contract: "
            + str(sorted(declared_ui19_contract ^ UI19_BILINGUAL_KEYS)))
    # Never let a drifted UI19 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui19_contract & UI19_BILINGUAL_KEYS
    ui20_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui20Groups.cs")
    declared_ui20_contract = set()
    if ui20_partial.exists():
        declared_ui20_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui20_partial.read_text(encoding="utf-8-sig")))
    if declared_ui20_contract != UI20_BILINGUAL_GROUP_KEYS:
        errors.append(
            "AppLang.Ui20Groups.cs differs from the pinned UI20 bilingual fallback contract: "
            + str(sorted(declared_ui20_contract ^ UI20_BILINGUAL_GROUP_KEYS)))
    # Never let a drifted UI20 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui20_contract & UI20_BILINGUAL_GROUP_KEYS
    ui21_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui21Groups.cs")
    declared_ui21_contract = set()
    if ui21_partial.exists():
        declared_ui21_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui21_partial.read_text(encoding="utf-8-sig")))
    if declared_ui21_contract != UI21_BILINGUAL_GROUP_KEYS:
        errors.append(
            "AppLang.Ui21Groups.cs differs from the pinned UI21 bilingual fallback contract: "
            + str(sorted(declared_ui21_contract ^ UI21_BILINGUAL_GROUP_KEYS)))
    # Never let a drifted UI21 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui21_contract & UI21_BILINGUAL_GROUP_KEYS
    ui22_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui22Groups.cs")
    declared_ui22_contract = set()
    if ui22_partial.exists():
        declared_ui22_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui22_partial.read_text(encoding="utf-8-sig")))
    if declared_ui22_contract != UI22_BILINGUAL_GROUP_KEYS:
        errors.append(
            "AppLang.Ui22Groups.cs differs from the pinned UI22 bilingual fallback contract: "
            + str(sorted(declared_ui22_contract ^ UI22_BILINGUAL_GROUP_KEYS)))
    # Never let a drifted UI22 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui22_contract & UI22_BILINGUAL_GROUP_KEYS
    ui25_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui25.cs")
    declared_ui25_contract = set()
    if ui25_partial.exists():
        declared_ui25_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui25_partial.read_text(encoding="utf-8-sig")))
    if declared_ui25_contract != UI25_BILINGUAL_KEYS:
        errors.append(
            "AppLang.Ui25.cs differs from the pinned UI25 bilingual fallback contract: "
            + str(sorted(declared_ui25_contract ^ UI25_BILINGUAL_KEYS)))
    # Never let a drifted UI25 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui25_contract & UI25_BILINGUAL_KEYS
    ui26_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui26.cs")
    declared_ui26_contract = set()
    if ui26_partial.exists():
        declared_ui26_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui26_partial.read_text(encoding="utf-8-sig")))
    if declared_ui26_contract != UI26_BILINGUAL_KEYS:
        errors.append(
            "AppLang.Ui26.cs differs from the pinned UI26 bilingual fallback contract: "
            + str(sorted(declared_ui26_contract ^ UI26_BILINGUAL_KEYS)))
    # Never let a drifted UI26 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui26_contract & UI26_BILINGUAL_KEYS
    ui28_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui28.cs")
    declared_ui28_contract = set()
    if ui28_partial.exists():
        declared_ui28_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui28_partial.read_text(encoding="utf-8-sig")))
    if declared_ui28_contract != UI28_BILINGUAL_KEYS:
        errors.append(
            "AppLang.Ui28.cs differs from the pinned UI28 bilingual fallback contract: "
            + str(sorted(declared_ui28_contract ^ UI28_BILINGUAL_KEYS)))
    # Never let a drifted UI28 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui28_contract & UI28_BILINGUAL_KEYS
    ui32_partial = (ROOT / "src" / "mpvw-app" / "Lexicon" / "Language"
                    / "AppLang.Ui32.cs")
    declared_ui32_contract = set()
    if ui32_partial.exists():
        declared_ui32_contract = set(re.findall(
            r"public string (\w+) \{ get; set; \}", ui32_partial.read_text(encoding="utf-8-sig")))
    if declared_ui32_contract != UI32_BILINGUAL_KEYS:
        errors.append(
            "AppLang.Ui32.cs differs from the pinned UI32 bilingual fallback contract: "
            + str(sorted(declared_ui32_contract ^ UI32_BILINGUAL_KEYS)))
    # Never let a drifted UI32 partial exceed its independently pinned list.
    allowed_fallback_keys |= declared_ui32_contract & UI32_BILINGUAL_KEYS
    # R1 samples author only English and Simplified Chinese. A missing restore would
    # leave Chinese text on screen after switching to a language without these keys.
    sample_keys = {"ComponentSourceInvalid", "ComponentRemovePrompt", "LibraryFolderAddFailed", "ComponentsFind", "ComponentsAvailableGroup",
                   "ComponentsNoMatch", "LibraryFoldersHelp",
                   "QuickPin", "QuickUnpin", "QueueWiden", "QueueFloat", "QueueNoRoom", "ListNewName", "ListCreateAction", "ListNameMissing", "ListNameIllegal", "ListWriteFailed",
                   "LibraryHomeRecentWatched", "LibraryHomeRecentListened"}
    sample_keys.update({
        "QuickEffects", "QuickScope", "QuickGlobal", "QuickReadError",
        "QuickWriteError", "QuickMainSub", "QuickSecondSub", "QuickResetPosition",
        "QuickNoRuntime", "QuickNoCore", "QuickDevice", "QuickNoIni",
        "QuickRetry", "QuickRife", "QuickEditDefaults", "QuickFile",
        "QuickBack", "QuickReset",
        "QuickFilterScope", "QuickFilterFailed", "QuickShaderFailed", "QuickShaderEmpty",
        "QuickShaderUnknown", "QuickShaderManage",
        "QuickCompareHold", "QuickCompareHoldHint", "QuickCompareHolding", "QuickPresetsTitle",
        "QuickPresetNone", "QuickPresetNamePlaceholder", "QuickPresetSave", "QuickPresetCopy",
        "QuickPresetRename", "QuickPresetDelete", "QuickPresetExport", "QuickPresetSaved",
        "QuickPresetDeleted", "QuickPresetErrorName", "QuickPresetErrorLimit",
        "QuickPresetErrorRead", "QuickPresetErrorStorage", "QuickPresetErrorSelect",
        "QuickPresetApplied", "QuickPresetAppliedWithMissing", "QuickPresetErrorApply",
        "QuickPresetConfirmDeleteFormat", "QuickPresetExported", "QuickPresetExportFailed",
    })
    # A11 menu management lives in Settings under Shortcuts & actions.
    sample_keys.update({
        "SceneMenuManagementGroup", "SceneMenuEditEntryLabel", "SceneMenuEditEntryHelp",
        "SceneMenuEditorsHelp", "SceneMenuEditMenuBar",
    })
    # R7 A11 completion: the complete scene-menu vocabulary is authored in
    # zh-CN/en-US and falls back to the English sample defaults elsewhere.
    sample_keys.update({
        "SceneMenuChapters",
        "SceneMenuSeek",
        "SceneMenuBack5",
        "SceneMenuForward5",
        "SceneMenuBack30",
        "SceneMenuForward30",
        "SceneMenuRotate",
        "SceneMenuDelayDown",
        "SceneMenuDelayUp",
        "SceneMenuDelayReset",
        "SceneMenuStatistics",
        "SceneMenuConsole",
        "SceneMenuMoreTools",
        "SceneMenuPlayNext",
        "SceneMenuAddToPlaylist",
        "SceneMenuAlbumCover",
        "SceneMenuMusicSettings",
        "SceneMenuOpenAlbum",
        "SceneMenuOpenArtist",
        "SceneMenuRefreshFolder",
        "SceneMenuRefreshSource",
        "SceneMenuSubtitleTracks",
        "SceneMenuTrackFallback",
        "SceneMenuLocalFileOnly",
        "SceneMenuMissingFile",
        "SceneMenuNoActiveMedia",
        "SceneMenuCurrentItem",
        "SceneMenuMove",
        "SceneMenuUnavailable",
    })
    # B01 home and navigation preferences are authored in zh-CN/en-US.
    sample_keys.update({
        "BrowseHomeNavigation", "BrowseHomeNavigationHint", "PageHelpHomeNavigation",
        "HomeSettingsSectionsTitle", "HomeSettingsVisible", "HomeSettingsRows",
        "HomeSettingsRowsAll", "HomeSettingsRowFormat", "HomeSettingsRowsFormat", "HomeSettingsSource",
        "HomeSettingsSourceLocal", "HomeSettingsSourceAll", "HomeSettingsSourceMissing",
        "HomeSettingsMoveUp", "HomeSettingsMoveDown",
        "HomeSettingsQuickActionsTitle", "HomeSettingsQuickActionsNote",
        "HomeSettingsNavigationTitle", "HomeSettingsNavigationNote",
        "HomeSettingsHomeRequired", "HomeSettingsRestoreDefaults",
    })    # B02 editor uses English defaults on secondary locales.
    sample_keys.update({
        "BarVideo", "BarMusic", "BarFollowVideo", "BarLayout",
        "BarDisplay", "BarLeft", "BarRight", "BarHidden",
        "BarUp", "BarDown", "BarDrag", "BarDefault",
        "BarAutoHide", "BarDelay", "BarRemaining", "BarPreview",
        "BarPreviewOff", "BarChapters", "BarBuffer", "BarAB",
        "BarBackground", "BarAutomatic", "BarSolid", "BarGradient",
        "BarOpacity", "BarWidth", "BarNormal", "BarNarrow",
        "BarError", "BarStyle", "BarFollow",
        "PageHelpLanguage",
        "PageHelpAssociations",
        "PageHelpShell",
        "PageHelpConfig",
        "PageHelpTroubleshooting",
        "PageHelpPreview",
        "PageHelpControls",
        "PageHelpWindow",
        "PageHelpOsd",
        "PageHelpRepeat",
        "PageHelpSeeking",
        "PageHelpQueue",
        "PageHelpHistory",
        "PageHelpTracks",
        "PageHelpDecode",
        "PageHelpOutput",
        "PageHelpPicture",
        "PageHelpHDR",
        "PageHelpNvidia",
        "PageHelpMotion",
        "PageHelpScreenshot",
        "PageHelpEncode",
        "PageHelpSound",
        "PageHelpGain",
        "PageHelpExternal",
        "PageHelpSync",
        "PageHelpSubStyle",
        "PageHelpSubTiming",
        "PageHelpBitmap",
        "PageHelpMusic",
        "PageHelpCover",
        "PageHelpConnection",
        "PageHelpBuffer",
        "PageHelpNetwork",
        "PageHelpKeys",
        "PageHelpPointer",
        "PageHelpUpdates",
        "BrowseApp", "BrowseAppHint",
        "BrowseAssociations", "BrowseAssociationsHint",
        "BrowseSystem", "BrowseSystemHint",
        "BrowseConfig", "BrowseConfigHint",
        "BrowseDiagnostics", "BrowseDiagnosticsHint",
        "BrowseTheme", "BrowseThemeHint",
        "BrowseControls", "BrowseControlsHint",
        "BrowseWindow", "BrowseWindowHint",
        "BrowseFullscreen", "BrowseFullscreenHint",
        "BrowseOsd", "BrowseOsdHint",
        "BrowseBehavior", "BrowseBehaviorHint",
        "BrowseQueue", "BrowseQueueHint",
        "BrowseHistory", "BrowseHistoryHint",
        "BrowseChapters", "BrowseChaptersHint",
        "BrowseOutput", "BrowseOutputHint",
        "BrowseScreenshot", "BrowseScreenshotHint",
        "BrowseChannels", "BrowseChannelsHint",
        "BrowseAudioSync", "BrowseAudioSyncHint",
        "BrowsePosition", "BrowsePositionHint",
        "BrowseTiming", "BrowseTimingHint",
        "BrowseInfo", "BrowseInfoHint",
        "BrowseRecognition", "BrowseRecognitionHint",
        "BrowseCover", "BrowseCoverHint",
        "BrowseKeyboard", "BrowseKeyboardHint",
        "BrowseMouse", "BrowseMouseHint",
        "BrowseTouch", "BrowseTouchHint",
        "BrowseBindings", "BrowseBindingsHint",
        "BrowseUpdates", "BrowseUpdatesHint",
    })
    overlay = (ui32_partial.parent / "AppLang.cs").read_text(encoding="utf-8-sig")
    for key in sorted(sample_keys):
        if key not in props or f"{key} = sampleDefaults.{key};" not in overlay:
            errors.append("R1 missing declared English fallback reset: " + key)
        else:
            allowed_fallback_keys.add(key)
    lang_dir = ROOT / "src" / "mpvw-app" / "Languages"
    lang_files = sorted(lang_dir.glob("*.json"))

    selected = [s.strip() for s in args.languages.split(",") if s.strip()]
    if selected:
        wanted = {s.lower() for s in selected}
        lang_files = [p for p in lang_files if p.stem.lower() in wanted]
        unknown = wanted - {p.stem.lower() for p in lang_files}
        if unknown:
            print(f"ERROR: --languages names files that do not exist: {sorted(unknown)}",
                  file=sys.stderr)
            return 2
        if not lang_files:
            print("ERROR: --languages selected no files", file=sys.stderr)
            return 2
    en_data: dict[str, str] = {}
    for path in lang_files:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        keys = set(data.keys())
        missing = props - keys
        if path.stem in UI16_BILINGUAL_FALLBACK_LANGUAGES:
            missing -= allowed_fallback_keys
        extra = keys - props
        if missing:
            # Summarise by family when the gap is systematic. A list of 724
            # names tells you nothing; "362x SchemaLabel_*, 362x SchemaDesc_*"
            # tells you the generated layer was never translated, which is the
            # actual state. Families are the leading CamelCase word followed by
            # "_", so SchemaLabel_Mpv_x -> SchemaLabel_*.
            #
            # Schema* is reported separately: it is generated from mpv's own
            # option table, so "746 missing" is one decision about the generated
            # layer, while a missing Shell* or Library* key is a label a person
            # still has to write.
            generated = {k for k in missing if k.startswith(("SchemaLabel_", "SchemaDesc_"))}
            hand_written = missing - generated
            if hand_written:
                errors.append(
                    f"{path.name}: missing {len(hand_written)} hand-written AppLang key(s): "
                    f"{_summarise(hand_written)}"
                    + (f" (e.g. {sorted(hand_written)[0]})" if len(hand_written) > 12 else ""))
            if generated:
                warnings.append(
                    f"{path.name}: missing {len(generated)} generated Schema* key(s) "
                    f"(known exception, see settings-contract §4)")
        if extra:
            # Two very different things ended up in `extra`, and reporting them
            # as one "expected" warning is how eleven dead keys stayed in the
            # tree: every file carried them, the checker said "expected", and
            # nothing distinguished them from the customize table that really
            # does live here on purpose.
            #
            #   * the customize-mode shell's companion table (CustomizeStrings)
            #     plus ApplyAndExit -- read by CustomizeStrings.Load, and having
            #     no AppLang property is the design (see its class docstring);
            #   * everything else -- no AppLang property AND no reader. Those
            #     are keys nothing asks for: a setting that was removed, or a
            #     generated section that no longer exists. They are dead weight
            #     in nine files that every future translator pays for.
            expected = {k for k in extra
                        if k.startswith("Customize") or k == "ApplyAndExit"}
            stale = extra - expected
            if expected:
                warnings.append(
                    f"{path.name}: {len(expected)} companion-table key(s) with no AppLang "
                    f"property (expected): {_summarise(expected)}")
            if stale:
                errors.append(
                    f"{path.name}: {len(stale)} stale key(s) with no AppLang property and "
                    f"no reader: {_summarise(stale)}"
                    + (f" (e.g. {sorted(stale)[0]})" if len(stale) > 12 else ""))
        if path.name == "en-US.json":
            en_data = data

    # Translation completeness: a translated value is one that differs from
    # the English source. Keys whose value still equals en-US are either
    # intentional (proper nouns, identical spelling) or untranslated residue.
    if en_data:
        for path in lang_files:
            if path.name == "en-US.json":
                continue
            data = json.loads(path.read_text(encoding="utf-8-sig"))
            untranslated = [
                key for key in en_data
                if key in data and data[key] == en_data[key] and key in props
            ]
            total = len(props)
            translated = total - len(untranslated)
            pct = translated / total * 100 if total else 100
            print(
                f"COMPLETENESS {path.stem}: {translated}/{total} ({pct:.0f}%); "
                f"residue: {', '.join(sorted(untranslated)[:6])}{'…' if len(untranslated) > 6 else ''}"
            )

    menus_path = ROOT / "src" / "mpvw-app" / "Menus" / "menus.json"
    if menus_path.exists():
        menus = json.loads(menus_path.read_text(encoding="utf-8-sig"))
        actions = parse_menu_actions(
            ROOT / "src" / "mpvw-app" / "Domains" / "Playback" / "MpvPlayerPage_MenuBar.cs"
        )
        validate_menu_schema(menus, errors)
        walk_menus(menus, props, actions, errors)
    else:
        warnings.append("menus.json not found (bundled default missing)")

    validate_scene_menus(props, errors, warnings)
    validate_scene_feature_catalog(props, errors)

    if args.xaml_audit:
        pattern = re.compile(r'(?:Text|Title|ToolTipService\.ToolTip)="([^"{][^"]*)"')
        xaml_dir = ROOT / "src" / "mpvw-app"
        for xaml in sorted(xaml_dir.rglob("*.xaml")):
            rel = xaml.relative_to(ROOT)
            if any(part in {"bin", "obj", "publish"} for part in rel.parts):
                continue
            for line_no, line in enumerate(xaml.read_text(encoding="utf-8").splitlines(), 1):
                for match in pattern.finditer(line):
                    print(f"XAML {xaml.relative_to(ROOT)}:{line_no}: {match.group(0)}")

    for warning in warnings:
        print(f"WARNING: {warning}")
    for error in errors:
        print(f"ERROR: {error}", file=sys.stderr)
    if errors:
        return 1
    print(f"OK: {len(props)} AppLang props, {len(lang_files)} language files")
    return 0


if __name__ == "__main__":
    sys.exit(main())
