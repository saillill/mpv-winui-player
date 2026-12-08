#!/usr/bin/env python3
"""Audit dispositions of the settings rows present before the redesign."""
import argparse
import csv
import json
import re
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
APP = REPO / "src/mpvw-app"
SETTINGS = APP / "Domains/Settings"
KEY = re.compile(
    r'^\s*Key\s*=\s*(?:nameof\(AppContext\.AppSetting\.(\w+)\)|"([^"]+)"|(FileAssociationCheckListKey)),',
    re.M,
)


def read(path):
    return path.read_text(encoding="utf-8-sig")


def app_defaults():
    defaults = {}
    for path in (APP / "Domains/SettingsModel").glob("AppSettings*.cs"):
        for key, value in re.findall(
            r'_dataSetting\.GetValue\(nameof\((\w+)\),\s*([^\r\n]+?)\)(?:;|\.|\s*\?)', read(path)
        ):
            defaults.setdefault(key, value.strip())
    return defaults


def rows():
    descriptor = read(SETTINGS / "Layout/SettingDescriptor.cs")
    category_overrides = dict(re.findall(r'\["(\w+)"\]\s*=\s*"(\w+)"', descriptor))
    if not category_overrides:
        raise ValueError("No category overrides found in SettingDescriptor")

    section_map = read(SETTINGS / "SettingsPage.Options.cs")
    section_locals = dict(re.findall(r'var (\w+) = AppContext\.AppLang\.(Section\w+);', section_map))
    hand_sections = {
        key or literal: section_locals.get(local, local)
        for key, literal, local in re.findall(
            r'\[(?:nameof\(AppSettings\.(\w+)\)|"([^"]+)")\] = (s\w+),', section_map
        )
    }
    generated = read(SETTINGS / "SettingsPage.Sections.Gen.cs")
    generated_sections = dict(re.findall(
        r'sectionMap\[nameof\(AppContext\.AppSetting\.(\w+)\)\] = lang\.(\w+);', generated
    ))
    hand_sections.update(generated_sections)
    advanced_match = re.search(r'var advancedSections = new HashSet<string>[^\n]*\n\s*\{(.*?)\n\s*\};', section_map, re.S)
    pinned_match = re.search(r'var pinnedOverviewOptions = new HashSet<string>[^\n]*\n\s*\{(.*?)\n\s*\};', section_map, re.S)
    if not generated_sections or advanced_match is None or pinned_match is None:
        raise ValueError("Cannot resolve both generated and hand-written navigation tiers")
    advanced_ids = {
        section_locals[token] for token in re.findall(r'\b(s\w+)\b', advanced_match[1])
        if token in section_locals
    }
    advanced_ids.update(re.findall(r'advancedSections\.Add\(lang\.(\w+)\)', generated))
    pinned_keys = set(re.findall(r'nameof\(AppSettings\.(\w+)\)', pinned_match[1]))
    if not advanced_ids or not pinned_keys:
        raise ValueError("Navigation tiers or ordinary-row exceptions parsed as empty")
    # The audit's browse tier is for the shipped Chinese default layout.
    # Runtime grouping uses localized captions, including existing aliases.
    route_labels = json.loads(read(APP / "Languages/zh-CN.json"))
    advanced_captions = {route_labels.get(section, section) for section in advanced_ids}
    task_captions = read(SETTINGS / "SettingsPage.Scope.cs")
    category_aliases = {}
    for aliases, target in re.findall(r'^\s*((?:"\w+" or )*"\w+") => "(\w+)",', task_captions, re.M):
        for alias in re.findall(r'"(\w+)"', aliases):
            category_aliases[alias] = target
    task_sections = {}
    for group, condition, label in re.findall(
        r'"(\w+)"(?: when (.+?))? => lang\.(\w+),', task_captions
    ):
        for key in re.findall(r'"(\w+)"', condition):
            task_sections[group, key] = label
        if not condition:
            task_sections[group, ""] = label

    labels = json.loads(read(APP / "Languages/en-US.json"))
    labels.update({
        key: value
        for key, value in re.findall(
            r'public string (\w+) \{ get; set; \} = "([^"]*)";',
            read(APP / "Lexicon/Language/AppLang.cs"),
        )
        if key not in labels
    })
    engine = APP / "Domains/MpvConf"
    mpv_names = dict(re.findall(
        r'\[nameof\(AppSettings\.(\w+)\)\]\s*=\s*"([a-z0-9-]+)"',
        read(engine / "MpvSettings.cs") + read(engine / "MpvSettings.Gen.cs"),
    ))
    defaults = app_defaults()
    result = {}
    for path in sorted(SETTINGS.glob("SettingsPage.Options*.cs")):
        source = read(path)
        matches = list(KEY.finditer(source))
        for index, match in enumerate(matches):
            key = next(group for group in match.groups() if group)
            if key == "FileAssociationCheckListKey":
                key = "FileAssociationCheckList"
            option = source[match.end(): matches[index + 1].start() if index + 1 < len(matches) else len(source)]
            label = re.search(r"^\s*Label\s*=\s*lang\.(\w+)", option, re.M)
            editor = re.search(r"^\s*Type\s*=\s*OptionType\.(\w+)", option, re.M)
            category = re.search(r"^\s*Category\s*=\s*(\w+)", option, re.M)
            if key in result or not editor or not category:
                raise ValueError(f"Missing or duplicate row definition for {key} in {path.name}")
            mpv_name = mpv_names.get(key, "")
            category_override = category_overrides.get(key)
            destination, reason = "功能分类", "现有编辑器保留在普通二级页或高级三级页"
            if key.startswith("Mpv_"):
                if not mpv_name:
                    raise ValueError(f"Missing compatibility mapping for {key}")
                if category_override:
                    reason = "恢复常用图形入口，沿用旧编辑器和 mpv.conf 映射"
                else:
                    destination, reason = "配置文件", "手册生成项，保留存储映射并通过 mpv.conf 编辑"
            elif key == "TestSignal":
                destination, reason = "兼容保留", "诊断信号会替换当前媒体，保留旧值与代码入口"
            old_section = hand_sections.get(key, "")
            advanced = route_labels.get(old_section, old_section) in advanced_captions and key not in pinned_keys
            section = old_section
            if category_override and not advanced and old_section != "SectionLibraryFolders":
                section = task_sections.get((category_override, key),
                    task_sections.get((category_override, ""), old_section))
            if old_section in ("SectionScreenshotLocation", "SectionScreenshotQuality"):
                section = "SettingsGroupScreenshotLocation" if old_section.endswith("Location") else "SettingsGroupScreenshotQuality"
            browse_category = category_override or category_aliases.get(category[1], category[1])
            browse_category = category_aliases.get(browse_category, browse_category)
            if browse_category == "desktop":
                advanced = False
                if key in ("ControlBarLayout", "PlayerStyle"):
                    section = "SettingsPlaybackControlsSection"
                elif old_section == "SectionPlayerAppearance":
                    section = old_section
                elif key in ("CurrentLanguage", "CheckForUpdates") or old_section == "SectionProgramLanguageLog":
                    section = "SettingsApplicationSection"
                elif key == "InputIme":
                    section = "SectionGenInputBehavior"
                else:
                    section = old_section
            purpose = labels.get(label[1], label[1]) if label else mpv_name or key
            graphical = destination == "功能分类"
            timing = "待实机核验"
            if graphical and editor[1] == "Action":
                timing = "执行命令"
            elif not graphical:
                timing = ""
            result[key] = {
                "stable_id": key,
                "purpose": purpose,
                "destination": destination,
                "reason": reason,
                "category": browse_category,
                "section": section,
                "previous_section": old_section,
                "browse_depth_zh_CN": ("3" if advanced else "2") if graphical else "",
                "card": key if graphical else "",
                "editor": editor[1] if graphical else "",
                "default": defaults.get(key, "参见设置存储" if graphical and editor[1] != "Action" else ""),
                "dependencies": "SettingsPage.ComputeEnabled / ComputeWarning" if graphical else "",
                "ownership": "mpv.conf 优先" if mpv_name else "应用或系统",
                "effect": timing,
                "mpv_option": mpv_name,
                "source": f"{path.name}:{source.count(chr(10), 0, match.start()) + 1}",
            }
    if len(result) < 600:
        raise ValueError(f"Parsed only {len(result)} legacy definitions")
    if missing := category_overrides.keys() - result.keys():
        raise ValueError(f"Unresolved category override IDs: {', '.join(sorted(missing))}")
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("inventory", type=Path)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    current = rows()
    if args.write:
        with args.inventory.open("w", newline="", encoding="utf-8-sig") as file:
            writer = csv.DictWriter(file, fieldnames=list(next(iter(current.values()))))
            writer.writeheader()
            writer.writerows(current[key] for key in sorted(current))
    with args.inventory.open(newline="", encoding="utf-8-sig") as file:
        listed = list(csv.DictReader(file))
    by_key = {row["stable_id"]: row for row in listed}
    if len(listed) != len(by_key) or set(by_key) != set(current):
        raise ValueError("Inventory must name every legacy setting ID exactly once")
    required = {"destination", "editor", "category", "section", "mpv_option", "browse_depth_zh_CN"}
    if listed and (missing_fields := required - listed[0].keys()):
        raise ValueError("Inventory is missing routing fields: " + ", ".join(sorted(missing_fields)))
    for key, expected in current.items():
        if any(by_key[key][field] != expected[field]
               for field in ("destination", "editor", "category", "section", "mpv_option", "browse_depth_zh_CN")):
            raise ValueError(f"Inventory has stale routing metadata for {key}")
    print(f"OK: audited {len(current)} static settings IDs with one destination each")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

