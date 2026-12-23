#!/usr/bin/env python3
"""Inventory every settings row the settings window can build.

The settings tree has two halves (hand-written `SettingsPage.Options*.cs` and
generated `SettingsPage.Options.Gen.cs`), and five tables decide how a row is
placed and rendered (`categoryOrder`, `optionOrder`, `sectionOrder`,
`sectionMap`, `advancedSections`). Two families of runtime keys are added after
the static tree (`Shortcut:` rows and the user's own `custom-section:` rows), so
they are reported separately and never counted as static rows.

This tool computes, from the code and not from comments:

  * every static row with its key, declared type, category caption, section
    caption and browse classification,
  * the OptionType -> template -> renderer mapping, read out of
    `OptionTemplateSelector` and the DataTemplates in `OptionListControl.xaml`,
  * placements that would break the page at open time (a row with no
    `sectionMap` entry) or silently de-order it (a row with no `optionOrder`),
  * duplicate keys, which mean one of the two rows is unreachable,
  * the browse (sidebar) category each row lands in, derived with the same
    rules the page uses.

Usage:
    python tools/settings-inventory.py                     # summary to stdout
    python tools/settings-inventory.py --json <path>       # machine-readable dump
    python tools/settings-inventory.py --markdown <path>   # report for a human
    python tools/settings-inventory.py --check             # exit 1 on a defect

Exit code 1 means a real defect (duplicate key, unplaced row, unrenderable
type). Counts alone never fail: they are the baseline the next change is
diffed against.
"""

import argparse
import json
import re
import sys
from collections import Counter, OrderedDict
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
APP = REPO / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"

for stream in (sys.stdout, sys.stderr):
    try:
        stream.reconfigure(encoding="utf-8", errors="replace")
    except (AttributeError, ValueError):
        pass


def read_text(path):
    return path.read_text(encoding="utf-8-sig")


def strip_comments(text):
    """Remove // and /* */ comments, keeping string literals intact.

    A commented-out row is not a row: several files keep old rows in comments
    while the replacements sit beside them, and counting the comments produces
    a tree with rows nobody can reach.
    """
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


def brace_blocks(text, opener="new Option"):
    """Yield the body of every `new Option { ... }` initializer, balanced."""
    for match in re.finditer(re.escape(opener) + r"\s*\{", text):
        depth = 0
        start = text.index("{", match.start())
        for i in range(start, len(text)):
            if text[i] == "{":
                depth += 1
            elif text[i] == "}":
                depth -= 1
                if depth == 0:
                    yield text[start + 1:i]
                    break


CATEGORY = re.compile(r'Category\s*=\s*(?:lang\.(\w+)|AppContext\.AppLang\.(\w+)|(\w+)|"([^"]*)")')
SECTION = re.compile(r'\bSection\s*=\s*(?:lang\.(\w+)|AppContext\.AppLang\.(\w+)|(\w+)|"([^"]*)")')
LOCAL = re.compile(r'var (\w+)\s*=\s*(?:AppContext\.)?(?:AppLang|lang)\.(Section\w+|Settings\w+);')
CONST_STRING = re.compile(r'private const string (\w+)\s*=\s*"([^"]+)";')
TYPE = re.compile(r'\bType\s*=\s*OptionType\.(\w+)')
KEY_NAMEOF = re.compile(r'Key\s*=\s*nameof\(AppContext\.AppSetting\.(\w+)\)')
KEY_NAMEOF_LOCAL = re.compile(r'Key\s*=\s*nameof\(AppSettings\.(\w+)\)')
KEY_LITERAL = re.compile(r'Key\s*=\s*"([^"]+)"')
KEY_CONST = re.compile(r'Key\s*=\s*([A-Z]\w+Key)\b')
ADVANCED = re.compile(r'AdvancedSection\s*=\s*true')


def declared_key(body):
    for pattern, kind in (
        (KEY_NAMEOF, "app"),
        (KEY_NAMEOF_LOCAL, "app"),
        (KEY_LITERAL, "literal"),
        (KEY_CONST, "const"),
    ):
        match = pattern.search(body)
        if match:
            return match.group(1), kind
    return None, None


def lang_property_map():
    """AppLang property name -> en-US literal, for a caption we can print."""
    props = {}
    for path in (APP / "Lexicon" / "Language").glob("AppLang*.cs"):
        text = read_text(path)
        for name, value in re.findall(
            r'public\s+string\s+(\w+)\s*\{\s*get;\s*set;\s*\}\s*=\s*"([^"]*)"', text
        ):
            props.setdefault(name, value)
    return props


def hand_rows():
    """Rows from the partial files that are not the generated one.

    Category and Section are frequently written as a local (`Category = video`)
    that the file binds once at the top, so the locals are resolved per file
    before the row is recorded: reading only `lang.X` missed all of them.

    The glob is `SettingsPage*.cs`, not `SettingsPage.Options*.cs`: rows also
    live in `SettingsPage.Nvidia.Dlss5.cs` and `SettingsPage.Interpolation.cs`,
    and a scan limited to the Options family reported both groups as missing
    from the tree -- which is the exact false negative this tool exists to
    prevent.
    """
    rows = []
    sources = [(path, read_text(path)) for path in sorted(SETTINGS.glob("SettingsPage*.cs"))]
    # A key constant can live in another partial: FileAssociationCheckListKey is
    # declared in SettingsPage.Actions.cs while its row is built in
    # SettingsPage.Options.Program.cs. Resolve constants across the whole
    # settings partial set, or the inventory reports the identifier as the key
    # and a designed-page key comparison silently misses that row.
    all_constants = {}
    for _, source in sources:
        all_constants.update(CONST_STRING.findall(source))
    for path, raw in sources:
        if path.name.endswith(".Gen.cs"):
            continue
        locals_ = dict(LOCAL.findall(raw))
        constants = {**all_constants, **dict(CONST_STRING.findall(raw))}
        text = strip_comments(raw)
        for body in brace_blocks(text):
            key, kind = declared_key(body)
            key = constants.get(key, key) if kind == "const" else key
            if not key:
                continue
            category = next(
                (a or b or c or d for a, b, c, d in CATEGORY.findall(body)), None
            )
            section = next((a or b or c or d for a, b, c, d in SECTION.findall(body)), None)
            rows.append(
                {
                    "key": key,
                    "key_kind": kind,
                    "type": (TYPE.search(body).group(1) if TYPE.search(body) else None),
                    "category": locals_.get(category, category) if category else None,
                    "section": locals_.get(section, section) if section else None,
                    "advanced": bool(ADVANCED.search(body)),
                    "file": path.name,
                    "generated": False,
                }
            )
    return rows


def generated_rows():
    path = SETTINGS / "SettingsPage.Options.Gen.cs"
    raw = read_text(path)
    locals_ = dict(LOCAL.findall(raw))
    rows = []
    for body in brace_blocks(strip_comments(raw)):
        key, kind = declared_key(body)
        if not key:
            continue
        category = next((a or b or c or d for a, b, c, d in CATEGORY.findall(body)), None)
        rows.append(
            {
                "key": key,
                "key_kind": kind,
                "type": (TYPE.search(body).group(1) if TYPE.search(body) else None),
                "category": locals_.get(category, category) if category else None,
                "section": None,
                "advanced": bool(ADVANCED.search(body)),
                "file": path.name,
                "generated": True,
            }
        )
    return rows


def section_map():
    """key -> section caption property, from both halves of the tree."""
    text = strip_comments(read_text(SETTINGS / "SettingsPage.Options.cs"))
    locals_ = dict(re.findall(r'var (\w+) = AppContext\.AppLang\.(Section\w+);', text))

    def resolve(name):
        return locals_.get(name, name)

    hand = {}
    for key, literal, const, local in re.findall(
        r'\[(?:nameof\(AppSettings\.(\w+)\)|"([^"]+)"|([A-Z]\w+Key))\]\s*=\s*(s\w+),', text
    ):
        hand[key or literal or const] = resolve(local)
    generated = dict(
        re.findall(
            r'sectionMap\[nameof\(AppContext\.AppSetting\.(\w+)\)\]\s*=\s*lang\.(\w+);',
            read_text(SETTINGS / "SettingsPage.Sections.Gen.cs"),
        )
    )
    hand.update(generated)
    return hand, locals_


def tables():
    text = strip_comments(read_text(SETTINGS / "SettingsPage.Options.cs"))
    result = {}
    for name in ("categoryOrder", "optionOrder", "sectionOrder"):
        match = re.search(
            r"var " + name + r"\s*=\s*new(?:\[\]|\(\)| Dictionary<[^>]+>\(StringComparer\.Ordinal\))\s*\{([^{}]*)\}",
            text,
            re.S,
        )
        if name == "categoryOrder":
            identifiers = re.findall(r"\b(\w+)\b", match.group(1)) if match else []
            result[name] = len(identifiers)
            result[name + "_items"] = [(token, None, None, None) for token in identifiers]
        else:
            result[name] = len(re.findall(r"\[", match.group(1))) if match else None
            result[name + "_items"] = re.findall(
                r'\[(?:nameof\(AppSettings\.(\w+)\)|"([^"]+)"|lang\.(\w+)|([A-Z]\w+Key))\]',
                match.group(1),
            ) if match else []
    return result


def section_catalog():
    """Section id -> (caption property, icon) from the one identity table."""
    text = strip_comments(read_text(SETTINGS / "Layout" / "SettingsSections.cs"))
    rows = re.findall(
        r'new\("(Section\w+)",\s*"((?:\\u[0-9A-Fa-f]{4})+|\\.)",\s*l\s*=>\s*l\.(\w+),\s*l\s*=>\s*l\.(\w+)\)',
        text,
    )
    catalog = OrderedDict()
    for section_id, icon, caption, description in rows:
        catalog[section_id] = {"caption": caption, "description": description, "icon": icon}
    return catalog


def categories():
    """Category key -> caption property, from the one category table."""
    text = strip_comments(read_text(SETTINGS / "Layout" / "SettingsSections.cs"))
    block = re.search(r"Category\[\] Categories\s*=\s*\[(.*?)\n\s*\];", text, re.S)
    if not block:
        return {}
    return dict(re.findall(r'new\("(\w+)",\s*l\s*=>\s*l\.(\w+)\)', block.group(1)))


def browse_order():
    text = strip_comments(read_text(SETTINGS / "Layout" / "SettingDescriptor.cs"))
    block = re.search(r"BrowseCategoryOrder\s*=\s*\{(.*?)\n\s*\};", text, re.S)
    return re.findall(r'"(\w+)"', block.group(1)) if block else []


def template_renderers():
    """OptionType -> (template key, control) read out of the code that uses them."""
    selector = read_text(SETTINGS / "Controls" / "OptionTemplateSelector.cs")
    mapping = dict(re.findall(r"OptionType\.(\w+)\s*=>\s*(\w+Template)", selector))
    templates = read_text(SETTINGS / "Controls" / "OptionListControl.xaml")
    renderers = {}
    for name, body in re.findall(
        r'<DataTemplate x:Key="(\w+Template)".*?>(.*?)</DataTemplate>', templates, re.S
    ):
        control = re.search(r"<ctl:(Option\w+Control|ComponentCenterControl)", body)
        if control:
            renderers[name] = control.group(1)
    return [
        {"type": option_type, "template": template, "control": renderers.get(template)}
        for option_type, template in sorted(mapping.items())
    ]


def category_overrides():
    """key -> source category key, from SettingDescriptor's override table."""
    text = strip_comments(read_text(SETTINGS / "Layout" / "SettingDescriptor.cs"))
    block = re.search(r"CategoryOverrides\s*=\s*new\([^)]*\)\s*\{(.*?)\n\s*\};", text, re.S)
    return dict(re.findall(r'\["([^"]+)"\]\s*=\s*"(\w+)"', block.group(1))) if block else {}


def browse_category(row, overrides, property_to_key):
    """The sidebar category a row lands in, using the page's own rules."""
    source = overrides.get(row["key"])
    if source is None:
        source = property_to_key.get(row["category"])
    if source is None:
        return None
    # SettingDescriptor.BrowseCategoryKey: three source keys merge into desktop.
    return "desktop" if source in ("program", "window", "input") else source


def build():
    lang = lang_property_map()
    rows = hand_rows() + generated_rows()
    smap, section_locals = section_map()
    tbl = tables()
    catalog = section_catalog()
    category_table = categories()
    property_to_key = {prop: key for key, prop in category_table.items()}
    overrides = category_overrides()

    option_order = {
        key or literal or const for key, literal, const, _ in tbl["optionOrder_items"]
    }

    for row in rows:
        section_prop = smap.get(row["key"])
        row["section_id"] = section_prop
        row["section_caption"] = (catalog.get(section_prop) or {}).get("caption") or section_prop
        row["section_caption_en"] = lang.get(row["section_caption"], None)
        row["category_en"] = lang.get(row["category"], None) if row["category"] else None
        row["placed"] = row["key"] in smap
        row["ordered"] = row["key"] in option_order
        row["browse_category"] = browse_category(row, overrides, property_to_key)

    duplicates = sorted(
        key for key, count in Counter(row["key"] for row in rows).items() if count > 1
    )
    # A runtime key (shortcut binding, user folder) is not in the static tables by
    # design; only a static row missing its placement is a defect.
    unplaced = sorted(
        row["key"]
        for row in rows
        if not row["placed"]
        and row["key_kind"] != "const"
        and not row["key"].startswith(("Shortcut:", "custom-section:"))
    )
    unordered = sorted(
        row["key"]
        for row in rows
        if not row["generated"] and row["placed"] and not row["ordered"]
    )
    untyped = sorted(row["key"] for row in rows if not row["type"])
    renderers = template_renderers()
    renderable = {item["type"] for item in renderers if item["control"]}
    unrenderable = sorted(
        {row["type"] for row in rows if row["type"] and row["type"] not in renderable}
    )

    return {
        "rows": rows,
        "counts": {
            "hand": sum(1 for r in rows if not r["generated"]),
            "generated": sum(1 for r in rows if r["generated"]),
            "total": len(rows),
            "sections": len(catalog),
            "categories": len(categories()),
            "categoryOrder": tbl["categoryOrder"],
            "optionOrder": tbl["optionOrder"],
            "sectionOrder": tbl["sectionOrder"],
            "sectionMap": len(smap),
            "by_type": dict(sorted(Counter(r["type"] or "default(Integer)" for r in rows).items())),
            "by_category": dict(sorted(Counter(r["category"] or "?" for r in rows).items())),
            "by_browse_category": dict(
                sorted(Counter(r["browse_category"] or "?" for r in rows).items())
            ),
            "by_section": dict(
                sorted(Counter(r["section_caption"] or "?" for r in rows).items())
            ),
            "duplicates": duplicates,
            "unplaced": unplaced,
            "unordered": unordered,
            "untyped": untyped,
            "unrenderable": unrenderable,
            "dynamic_keys": {
                "Shortcut:": "generated per input.conf row at runtime (SettingsPage.Options.cs shortcutOrder)",
                "custom-section:": "user-created folders from the stored layout (SettingsPage.Options.Layout.cs)",
            },
        },
        "renderers": renderers,
        "sections": catalog,
        "sidebar": {
            "categories_in_table": categories(),
            "browse_order": browse_order(),
        },
    }


def summary_lines(data):
    counts = data["counts"]
    lines = [
        "settings inventory",
        f"  rows: {counts['total']} (hand {counts['hand']} + generated {counts['generated']})",
        f"  tables: categoryOrder {counts['categoryOrder']}, optionOrder {counts['optionOrder']}, "
        f"sectionOrder {counts['sectionOrder']}, sectionMap {counts['sectionMap']}",
        f"  sections {counts['sections']}, categories {counts['categories']}",
        "  by type: " + ", ".join(f"{k}={v}" for k, v in counts["by_type"].items()),
        "  by category: " + ", ".join(f"{k}={v}" for k, v in counts["by_category"].items()),
        "  by browse category: "
        + ", ".join(f"{k}={v}" for k, v in counts["by_browse_category"].items()),
        f"  duplicates: {len(counts['duplicates'])} {counts['duplicates'] if counts['duplicates'] else ''}",
        f"  unplaced (no sectionMap): {len(counts['unplaced'])} {counts['unplaced'] if counts['unplaced'] else ''}",
        f"  unordered (no optionOrder): {len(counts['unordered'])}",
        f"  no explicit Type (defaults to Integer): {len(counts['untyped'])}",
        f"  types with no renderer: {counts['unrenderable'] or 'none'}",
    ]
    return lines


def markdown(data):
    counts = data["counts"]
    out = [
        "# 设置清单（由 `tools/settings-inventory.py` 生成）",
        "",
        "本文由代码解析生成，不是人工清点。重算：",
        "",
        "```bash",
        "python tools/settings-inventory.py --markdown evidence/<dir>/settings-inventory.md",
        "```",
        "",
        "## 1. 规模",
        "",
        "| 项 | 值 |",
        "|---|---:|",
        f"| 静态设置行 | **{counts['total']}**（手写 {counts['hand']} + 生成 {counts['generated']}） |",
        f"| `categoryOrder` | {counts['categoryOrder']} |",
        f"| `optionOrder` | {counts['optionOrder']} |",
        f"| `sectionOrder` | {counts['sectionOrder']} |",
        f"| `sectionMap` | {counts['sectionMap']} |",
        f"| 分区（SettingsSections） | {counts['sections']} |",
        f"| 分类（SettingsSections.Categories） | {counts['categories']} |",
        f"| 重复 key | {len(counts['duplicates'])} |",
        f"| 缺少 sectionMap 的行 | {len(counts['unplaced'])} |",
        f"| 缺少 optionOrder 的行 | {len(counts['unordered'])} |",
        "",
        "运行时键（不进入静态表）：`Shortcut:*` 由 input.conf 生成、`custom-section:*` 由用户布局生成。",
        "",
        "## 2. 控件映射（代码实测）",
        "",
        "| OptionType | DataTemplate | 渲染控件 |",
        "|---|---|---|",
    ]
    for item in data["renderers"]:
        out.append(
            f"| {item['type']} | `{item['template']}` | `{item['control'] or '?'}` |"
        )
    out += ["", "## 3. 按类型", "", "| 类型 | 行数 |", "|---|---:|"]
    for name, count in counts["by_type"].items():
        out.append(f"| {name} | {count} |")
    out += ["", "## 4. 按分区（sectionMap 解析后）", "", "| 分区 | 行数 |", "|---|---:|"]
    for name, count in counts["by_section"].items():
        out.append(f"| {name} | {count} |")
    out += ["", "## 5. 按侧栏浏览分类（页面实际规则）", "", "| 分类 key | 行数 |", "|---|---:|"]
    for name, count in counts["by_browse_category"].items():
        out.append(f"| {name} | {count} |")
    if counts["duplicates"]:
        out += ["", "## 6. 重复 key（其中一行不可达）", ""]
        out += [f"- `{key}`" for key in counts["duplicates"]]
    if counts["unplaced"]:
        out += ["", "## 7. 缺少 sectionMap 的行（打开设置页会抛异常）", ""]
        out += [f"- `{key}`" for key in counts["unplaced"]]
    if counts["unordered"]:
        out += ["", "## 8. 缺少 optionOrder 的行（排序落到末尾）", ""]
        out += [f"- `{key}`" for key in counts["unordered"]]
    return "\n".join(out) + "\n"


def video_page_coverage(data):
    """Every video row lands on exactly one page of the video category.

    The video category no longer offers an 高级设置 branch, so a row whose
    section is not collected by one of the pages in `SettingsBrowsePages.VideoPages`
    (and whose key is not one of the four enhancement leaves' rows) would be
    unreachable. That failure is silent in the UI: the row still exists, it just
    appears on no page. This is the only place that can see it, because it is the
    only place that knows both halves: the parsed tree and the page table.
    """
    text = strip_comments(read_text(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
    constants = dict(re.findall(r'internal const string (\w+)\s*=\s*"([^"]+)";', text))

    pages = {}
    block = re.search(r"VideoPages\s*=\s*\[(.*?)\n\s*\];", text, re.S)
    if block:
        for chunk in re.split(r"\bnew\(", block.group(1))[1:]:
            head = chunk.split(",", 1)[0].strip()
            page_id = constants.get(head, head)
            pages[page_id] = re.findall(r'"(Section\w+)"', chunk)

    leaves = set()
    block = re.search(r"VideoLeaves\s*=\s*\[(.*?)\n\s*\];", text, re.S)
    if block:
        for line in block.group(1).splitlines():
            leaves.update(re.findall(r'"([A-Za-z0-9_]+)"', line))

    section_page = {}
    for page_id, sections in pages.items():
        for section in sections:
            section_page.setdefault(section, page_id)

    uncovered = [
        (row["key"], row["section_id"])
        for row in data["rows"]
        if row["browse_category"] == "video"
        and row["key"] not in leaves
        and row["section_id"] not in section_page
    ]
    return pages, leaves, uncovered


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--json", type=Path, help="write the full dump here")
    parser.add_argument("--markdown", type=Path, help="write a readable report here")
    parser.add_argument("--check", action="store_true", help="exit 1 on a real defect")
    args = parser.parse_args()

    data = build()
    if args.json:
        args.json.parent.mkdir(parents=True, exist_ok=True)
        args.json.write_text(json.dumps(data, ensure_ascii=False, indent=1), encoding="utf-8")
    if args.markdown:
        args.markdown.parent.mkdir(parents=True, exist_ok=True)
        args.markdown.write_text(markdown(data), encoding="utf-8")

    for line in summary_lines(data):
        print(line)

    counts = data["counts"]
    if args.check:
        problems = []
        if counts["duplicates"]:
            problems.append(f"duplicate keys: {', '.join(counts['duplicates'])}")
        if counts["unplaced"]:
            problems.append(f"rows with no sectionMap entry: {', '.join(counts['unplaced'])}")
        if counts["unrenderable"]:
            problems.append(f"OptionType with no renderer: {', '.join(counts['unrenderable'])}")
        if counts["total"] < 500:
            problems.append(f"parsed only {counts['total']} rows")
        pages, leaves, uncovered = video_page_coverage(data)
        print(f"  video pages: {len(pages)}, leaf keys: {len(leaves)}, uncovered rows: {len(uncovered)}")
        if len(pages) < 10:
            problems.append(f"parsed only {len(pages)} video pages; the table parse is broken")
        if len(leaves) < 20:
            problems.append(f"parsed only {len(leaves)} video leaf keys; the leaf parse is broken")
        for key, section in uncovered:
            problems.append(f"video row '{key}' belongs to no video page (section {section})")
        if problems:
            for problem in problems:
                print(f"FAIL: {problem}", file=sys.stderr)
            return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
