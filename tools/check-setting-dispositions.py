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
    basic = dict(re.findall(r'\["(\w+)"\]\s*=\s*"(\w+)"', descriptor))
    if not basic:
        raise ValueError("No common-card assignments found in SettingDescriptor")

    section_map = read(SETTINGS / "SettingsPage.Options.cs")
    section_locals = dict(re.findall(r'var (\w+) = AppContext\.AppLang\.(Section\w+);', section_map))
    hand_sections = {
        key or literal: section_locals.get(local, local)
        for key, literal, local in re.findall(
            r'\[(?:nameof\(AppSettings\.(\w+)\)|"([^"]+)")\] = (s\w+),', section_map
        )
    }
    task_captions = read(SETTINGS / "SettingsPage.Scope.cs")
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
            basic_category = basic.get(key)
            destination, reason = "进阶卡片", "现有手写编辑器，保留在所属任务的进阶卡片"
            if basic_category:
                destination, reason = "常用卡片", "属于方案指定的常用任务"
            elif key.startswith("Mpv_"):
                destination, reason = "配置文件", "手册生成项，保留存储映射并通过 mpv.conf 编辑"
                if not mpv_name:
                    raise ValueError(f"Missing compatibility mapping for {key}")
            elif key == "TestSignal":
                destination, reason = "兼容保留", "诊断信号会替换当前媒体，保留旧值与代码入口"
            old_section = hand_sections.get(key, "")
            if key.startswith("Mpv_"):
                rendered = re.search(r"^\s*Section\s*=\s*(\w+)", option, re.M)
                old_section = rendered[1] if rendered else ""
            section = old_section
            if basic_category and old_section != "SectionLibraryFolders":
                section = task_sections.get((basic_category, key),
                    task_sections.get((basic_category, ""), old_section))
            purpose = labels.get(label[1], label[1]) if label else mpv_name or key
            graphical = destination in {"常用卡片", "进阶卡片"}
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
                "category": basic_category or category[1],
                "section": section,
                "previous_section": old_section,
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
    if missing := basic.keys() - result.keys():
        raise ValueError(f"Unresolved common card IDs: {', '.join(sorted(missing))}")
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
    for key, expected in current.items():
        if any(by_key[key][field] != expected[field]
               for field in ("destination", "editor", "category", "section", "mpv_option")):
            raise ValueError(f"Inventory has stale routing metadata for {key}")
    print(f"OK: audited {len(current)} static settings IDs with one destination each")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

