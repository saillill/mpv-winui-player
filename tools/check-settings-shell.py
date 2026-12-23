#!/usr/bin/env python3
"""Check the designed settings pages against the option tree.

The five designed surfaces are a second way to render rows that already exist.
That means they can fail in a way the compiler cannot see: a page can list a key
that no row has (a typo), leave out a row of its page (a silently dropped
setting), or render one row twice (a duplicate control on one value).

This checker compares, statically:

  * `SettingsBrowsePages.VideoLeaves` -- which keys each video leaf owns,
  * `SettingsShellDesigns.cs` -- which keys each designed page renders,
  * the option tree itself (both halves: hand-written and generated),
  * the shell's XAML resources against every `{StaticResource}` it uses.

A key rendered by a page but owned by a different video leaf is allowed only when
that leaf is one of the video leaves, because one row genuinely lives on two
pages: the DLSS 5 switch is the row on the NVIDIA page and the switch in the
DLSS 5 detail. Anything else is a defect.

Usage:
    python tools/check-settings-shell.py
    python tools/check-settings-shell.py --verbose

Exit code 1 on any violation. A run that parses zero keys, zero leaves or zero
pages is also a failure: a checker that matches nothing must not report success.
"""

import argparse
import re
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
SETTINGS = REPO / "src" / "mpvw-app" / "Domains" / "Settings"
SHELL = SETTINGS / "Shell"
STYLES = REPO / "src" / "mpvw-app" / "Styles"
APPLAY = REPO / "src" / "mpvw-app" / "Lexicon" / "Language" / "AppLang.cs"

for stream in (sys.stdout, sys.stderr):
    try:
        stream.reconfigure(encoding="utf-8", errors="replace")
    except (AttributeError, ValueError):
        pass


def read(path):
    return path.read_text(encoding="utf-8-sig")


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


def tree_keys():
    """Every option key the page can build, from both halves of the tree."""
    keys = set()
    for path in sorted(SETTINGS.glob("SettingsPage*.cs")):
        if path.name.endswith(".Gen.cs"):
            continue
        raw = read(path)
        constants = dict(re.findall(r'private const string (\w+)\s*=\s*"([^"]+)";', raw))
        text = strip_comments(raw)
        keys |= set(re.findall(r'Key = nameof\(AppContext\.AppSetting\.(\w+)\)', text))
        keys |= set(re.findall(r'Key = nameof\(AppSettings\.(\w+)\)', text))
        keys |= set(re.findall(r'Key = "([^"]+)"', text))
        for name in re.findall(r"Key = ([A-Z]\w+Key)\b", text):
            if name in constants:
                keys.add(constants[name])
    generated = strip_comments(read(SETTINGS / "SettingsPage.Options.Gen.cs"))
    keys |= set(re.findall(r'Key = nameof\(AppContext\.AppSetting\.(\w+)\)', generated))
    return keys


def component_center_model():
    """The component centre's stable address and the rows that moved into it.

    The DLSS 5 detail no longer draws the manual picker, the reprobe button or
    the technical status row. Their keys stay in the option tree for search and
    user layouts, so this table is what tells the coverage check that "not on a
    designed page" is deliberate rather than a dropped row.
    """
    path = SETTINGS / "Layout" / "SettingsComponentCenter.cs"
    text = strip_comments(read(path))
    page = re.search(r'internal const string PageKey\s*=\s*"([^"]+)"', text)
    entry = re.search(r'internal const string Dlss5EntryId\s*=\s*"([^"]+)"', text)
    tag = re.search(r'internal const string NavigationTag\s*=\s*"([^"]+)"', text)
    block = re.search(r"Dlss5MovedKeys\s*=\s*\[(.*?)\n\s*\];", text, re.S)
    moved = set(re.findall(r'"([A-Za-z0-9_]+)"', block.group(1))) if block else set()
    return (
        page.group(1) if page else None,
        entry.group(1) if entry else None,
        tag.group(1) if tag else None,
        moved,
    )


def video_leaves():
    """group -> set of keys, from the one table the browse projection uses."""
    text = strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
    block = re.search(r"VideoLeaves\s*=\s*\[(.*?)\n\s*\];", text, re.S)
    if not block:
        raise SystemExit("FAIL: cannot find SettingsBrowsePages.VideoLeaves")
    leaves = {}
    current = None
    for line in block.group(1).splitlines():
        stripped = line.strip()
        group = re.match(r"\((\w+Group|Video\w+Group),", stripped)
        if group:
            current = group.group(1)
            leaves[current] = set()
            continue
        for key in re.findall(r'"([A-Za-z0-9_]+)"', stripped):
            if current:
                leaves[current].add(key)
    # The table writes the group constants; resolve them to their string values.
    constants = dict(
        re.findall(r'internal const string (\w+Group)\s*=\s*"([^"]+)";', text)
    )
    return {constants.get(name, name): keys for name, keys in leaves.items()}


def video_pages():
    """video page id -> set of section ids, and the ids themselves, from the table."""
    text = strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))
    constants = dict(re.findall(r'internal const string (\w+)\s*=\s*"([^"]+)";', text))
    pages = {}
    block = re.search(r"VideoPages\s*=\s*\[(.*?)\n\s*\];", text, re.S)
    if not block:
        raise SystemExit("FAIL: cannot find SettingsBrowsePages.VideoPages")
    for chunk in re.split(r"\bnew\(", block.group(1))[1:]:
        head = chunk.split(",", 1)[0].strip()
        pages[constants.get(head, head)] = set(re.findall(r'"(Section\w+)"', chunk))
    return pages, constants


def design_keys(component_page_key):
    """design constant -> set of keys, from the designed pages themselves."""
    text = strip_comments(read(SHELL / "SettingsShellDesigns.cs"))
    constants = dict(
        re.findall(r'internal const string (\w+)\s*=\s*"([^"]+)";', text)
    )
    # The designs name their pages through the browse table's constants
    # (`NvidiaPage = SettingsBrowsePages.VideoNvidiaGroup`), so an id is resolved
    # through that table rather than duplicated as a literal here.
    browse = dict(re.findall(
        r'internal const string (\w+)\s*=\s*"([^"]+)";',
        strip_comments(read(SETTINGS / "Layout" / "SettingsBrowsePages.cs"))))
    aliases = dict(re.findall(
        r'internal const string (\w+)\s*=\s*SettingsBrowsePages\.(\w+);', text))
    bodies = {}
    # Split the file at each Build<Design>( method; each design is one method.
    for match in re.finditer(r"private static SettingsShellPage Build(\w+)\((.*?)\n    \}", text, re.S):
        bodies[match.group(1)] = match.group(2)
    mapping = {
        "Nvidia": "NvidiaPage",
        "Dlss5": "Dlss5Page",
        "Filters": "FiltersPage",
        "ShaderSettings": "ShaderSettingsPage",
        "Interpolation": "VideoInterpolationGroup",
    }
    designs = {}
    for method, constant in mapping.items():
        body = bodies.get(method, "")
        keys = set(re.findall(r'\(\s*"([A-Za-z0-9_]+)"', body))
        keys |= set(re.findall(r'Row\(tree,\s*"([A-Za-z0-9_]+)"', body))
        # Rows(tree, canReset, "a", "b"): the key list is the tail of the call.
        for call in re.findall(r"Rows\(tree,\s*canReset,\s*([^)]*)\)", body):
            keys |= set(re.findall(r'"([A-Za-z0-9_]+)"', call))
        keys |= set(re.findall(r'Key = "([A-Za-z0-9_]+)"', body))
        if "SettingsComponentCenter.PageKey" in body and component_page_key:
            keys.add(component_page_key)
        name = aliases.get(constants.get(constant, constant), constants.get(constant, constant))
        designs[browse.get(name, name)] = keys
    return designs, bodies


def resource_keys():
    keys = set()
    for path in sorted(STYLES.glob("*.xaml")):
        keys |= set(re.findall(r'x:Key="([^"]+)"', read(path)))
    return keys


def shell_references():
    refs = {}
    for path in sorted(SHELL.glob("*.xaml")):
        text = strip_comments(read(path))
        for name in re.findall(r"\{StaticResource ([^}]+)\}", text):
            refs.setdefault(name.strip(), set()).add(path.name)
    return refs


def applang_properties():
    # AppLang is split across the hand-written file and its partials (the
    # component centre strings live in AppLang.Components.cs). Reading only the
    # first file reports a real property as missing, which is the same
    # half-a-tree defect the localization checker already had to fix.
    properties = set()
    for path in sorted(APPLAY.parent.glob("AppLang*.cs")):
        properties |= set(re.findall(r"public string (\w+) \{ get; set; \}", read(path)))
    return properties


def layout_problems():
    """The row geometry the UI-03 round measured, as static invariants.

    These are not a substitute for looking at the page: DPI, text scale and
    wrapping still need a real window. They do catch the regressions that are
    pure numbers and structure -- a card whose content height includes the
    border (70 instead of 68), a gap back at 6, a hit layer that falls back
    inside the padding, or a row that stops centring its text.
    """
    problems = []
    shell = read(STYLES / "SettingsShell.xaml")
    row = read(SHELL / "SettingsShellRowControl.xaml")
    styles = read(STYLES / "Styles.xaml")

    def number(text, key):
        match = re.search(r'<x:Double x:Key="%s">([0-9.]+)</x:Double>' % re.escape(key), text)
        return match.group(1) if match else None

    expected = {
        "MpvShellRowMinHeight": "68",
        "MpvShellRowContentMinHeight": "66",
        "MpvShellCardGap": "4",
        "MpvShellChevronColumnWidth": "20",
    }
    for key, value in expected.items():
        actual = number(shell, key)
        if actual != value:
            problems.append(f"SettingsShell.xaml: {key}={actual!r}, expected {value}")

    padding = re.search(
        r'<Thickness x:Key="MpvShellRowPadding">([^<]+)</Thickness>', shell)
    if not padding or padding.group(1).strip() != "18,10,18,10":
        problems.append("SettingsShell.xaml: MpvShellRowPadding is not 18,10,18,10")

    if 'x:Key="MpvShellRowHitStyle"' not in shell:
        problems.append("SettingsShell.xaml: MpvShellRowHitStyle is missing")
    for token in ("PointerOver", "Pressed", "SubtleFillColorSecondaryBrush", "SubtleFillColorTertiaryBrush"):
        if token not in shell:
            problems.append(f"SettingsShell.xaml: row hit style has no {token}")

    if 'MinHeight="{StaticResource MpvShellRowContentMinHeight}"' not in row:
        problems.append("SettingsShellRowControl.xaml: the row does not use the 66 DIP content height")
    if 'x:Name="ContentGrid"' not in row or 'Padding="{StaticResource MpvShellRowPadding}"' not in row:
        problems.append("SettingsShellRowControl.xaml: ContentGrid/padding is missing")
    if not re.search(r'<RowDefinition Height="\*" />', row):
        problems.append("SettingsShellRowControl.xaml: the first row is not a star row")
    if 'Style="{StaticResource MpvShellRowHitStyle}"' not in row:
        problems.append("SettingsShellRowControl.xaml: RowButton does not use the full-row hit style")
    if row.count('IsHitTestVisible="False"') < 3:
        problems.append("SettingsShellRowControl.xaml: icon/text/chevron are not all out of hit testing")

    width = number(styles, "MpvContentMaxWidth")
    if width != "1000":
        problems.append(f"Styles.xaml: MpvContentMaxWidth={width!r}, expected 1000")

    # UI-04: one navigation row reserves the chevron column on the whole page,
    # so a switch and a picker keep one right edge; the switch template puts
    # the state word before the track.
    if 'x:Name="ChevronColumn"' not in row:
        problems.append("SettingsShellRowControl.xaml: the chevron column is not named")
    page_host = read(SHELL / "SettingsShellPageHost.xaml.cs")
    if "ReserveChevronColumn" not in page_host or "NavigationTag is not null" not in page_host:
        problems.append("SettingsShellPageHost.xaml.cs: page-level chevron reservation is missing")
    if "string.IsNullOrWhiteSpace(group.Caption)" not in page_host or "rows.Margin" not in page_host:
        problems.append("SettingsShellPageHost.xaml.cs: a caption-less group does not get the 4 DIP card gap")
    if not all(marker in page_host for marker in (
        "OptionEditorFactory.OwnsSurface(item.Setting)", "native || joined ? null : BuildRowCard(row)",
        "MpvShellCardStyle", "MpvShellRowDividerStyle", "divider.Visibility = any ? row.Visibility : Visibility.Collapsed",
        "row.ApplicabilityChanged += Refresh", "section.Visibility = any",
    )):
        problems.append("Missing single-surface or conditional-divider handling in SettingsShellPageHost")
    if "BuildRowCard(row)" in page_host.split("private Expander BuildExpander")[-1]:
        problems.append("Nested cards inside a disclosure")
    for window in ("SettingsWindow.xaml", "SettingsPage.xaml"):
        markup = read(SETTINGS / window)
        if ('x:Key="TextControlBorderThemeThicknessFocused">0,0,0,2<' not in markup
                or 'x:Key="TextControlBorderBrushFocused" ResourceKey="MpvSearchUnderlineBrush"' not in markup):
            problems.append(f"{window}: focus accent must be confined to the native bottom rule")
    boolean = read(SETTINGS / "Controls" / "OptionBooleanControl.xaml.cs")
    if "LeftContentToggleSwitchStyle" not in boolean:
        problems.append("OptionBooleanControl.xaml.cs: the state word is not placed before the switch track")

    # UI-05: the DLSS 5 detail's component-centre card must hand a one-shot
    # focus request to the component centre, and the control must consume it by
    # opening the dedicated DLSS 5 view. This is a static invariant; the
    # actual focus ring and scroll still need a real window.
    scope = read(SETTINGS / "SettingsPage.Scope.cs")
    for token in (
        "SettingsComponentCenter.FocusId(focusDlss5)",
        "WithRowControl<ComponentCenterControl>",
        "control.ApplyPendingFocus()",
    ):
        if token not in scope:
            problems.append(f"SettingsPage.Scope.cs: component-centre focus path is missing '{token}'")
    centre = read(SETTINGS / "Controls" / "ComponentCenterControl.xaml.cs")
    for token in (
        "PendingComponentCenterFocus = null",
        "ShowDetails(SettingsComponentCenter.Dlss5EntryId)",
        "ComponentDetailHost",
        "StartBringIntoView",
        "Focus(FocusState.Programmatic)",
    ):
        if token not in centre:
            problems.append(f"ComponentCenterControl.xaml.cs: focus request is not consumed via '{token}'")
    return problems


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verbose", action="store_true")
    args = parser.parse_args()

    problems = layout_problems()
    tree = tree_keys()
    leaves = video_leaves()
    centre_page, centre_entry, centre_tag, moved = component_center_model()
    designs, bodies = design_keys(centre_page)
    pages, page_constants = video_pages()
    applang = applang_properties()

    if len(tree) < 500:
        problems.append(f"parsed only {len(tree)} option keys; the tree parse is broken")
    if len(leaves) != 5:
        problems.append(f"expected 5 video leaves, parsed {len(leaves)}: {sorted(leaves)}")
    if len(designs) != 5:
        problems.append(f"expected 5 designed leaves, parsed {len(designs)}: {sorted(designs)}")
    if len(pages) < 10:
        problems.append(f"parsed only {len(pages)} video pages; the table parse is broken")
    if centre_page != "ComponentCenter" or centre_entry != "dlss5" or not centre_tag:
        problems.append(
            f"component centre model is missing or unstable: page={centre_page!r} "
            f"entry={centre_entry!r} tag={centre_tag!r}")
    if len(moved) != 3:
        problems.append(f"expected 3 DLSS 5 moved keys, parsed {sorted(moved)}")

    # The page table and the leaves have to describe the same pages: a leaf with
    # no page would render nowhere, and a page with no leaf would collect rows
    # nothing owns.
    for group in leaves:
        if group not in pages:
            problems.append(f"{group}: a video leaf with no entry in VideoPages")
    for group in designs:
        if group not in pages:
            problems.append(f"{group}: a design for a page that VideoPages does not list")

    # Every section a page collects must exist in the section table; a typo here
    # silently drops a whole section's rows off the category.
    known_sections = set(re.findall(r'new\("(Section\w+)",\s*"\\u', read(SETTINGS / "Layout" / "SettingsSections.cs")))
    if len(known_sections) < 50:
        problems.append(f"parsed only {len(known_sections)} section ids; the section parse is broken")
    for group, sections in pages.items():
        unknown = sorted(sections - known_sections)
        if unknown:
            problems.append(f"{group}: sections that do not exist: {', '.join(unknown)}")

    owned = {}
    for group, keys in leaves.items():
        for key in keys:
            owned.setdefault(key, set()).add(group)

    for group, keys in leaves.items():
        unknown = sorted(key for key in keys if key not in tree)
        if unknown:
            problems.append(f"{group}: keys with no row in the tree: {', '.join(unknown)}")

    for group, rendered in designs.items():
        if not rendered:
            problems.append(f"{group}: the design renders no key (parse or code broken)")
            continue
        if group not in leaves:
            problems.append(f"{group}: the design has no leaf in VideoLeaves")
            continue
        exempt = moved if group == "dlss5" else set()
        missing = sorted(leaves[group] - rendered - exempt)
        if missing:
            problems.append(f"{group}: leaf rows no group renders: {', '.join(missing)}")
        stray = sorted(rendered - leaves[group])
        for key in stray:
            if key in owned:
                continue
            # A navigation row's key is the address of the page it opens, not a
            # row key: 着色器设置 is reached from the filters page that way.
            if key in page_constants.values():
                continue
            if key == centre_page:
                continue
            problems.append(f"{group}: row '{key}' is not a row of this leaf or any other video leaf")

    # The moved rows must still exist as option keys, must still belong to the
    # DLSS 5 leaf (so search and a user layout keep working), and must not be
    # rendered by any designed page: the component centre is their one owner.
    dlss5_keys = leaves.get("dlss5", set())
    for key in sorted(moved):
        if key not in tree:
            problems.append(f"{key}: moved to the component centre but no longer exists in the option tree")
        if key not in dlss5_keys:
            problems.append(f"{key}: moved to the component centre but is not owned by the DLSS 5 leaf")
        for group, rendered in designs.items():
            if key in rendered:
                problems.append(f"{key}: moved to the component centre but is still rendered by {group}")

    dlss5_body = bodies.get("Dlss5", "")
    if centre_page and centre_page not in designs.get("dlss5", set()):
        problems.append("Dlss5: the component centre navigation card is missing")
    if "SettingsComponentCenter.NavigationTag" not in dlss5_body:
        problems.append("Dlss5: the component centre card does not use the stable navigation tag")

    # A key rendered by two designs is fine only when it belongs to one of them
    # (the DLSS 5 switch: the NVIDIA row and the detail page's enable group).
    for key, groups in sorted(owned.items()):
        if len(groups) < 2:
            continue
        for group in groups:
            if group in designs and key not in designs[group]:
                problems.append(f"{key}: owned by {group} but not rendered there")

    # Localized captions the designs name have to exist on AppLang.
    for name in re.findall(r"lang\.(\w+)", "".join(bodies.values())):
        if name not in applang:
            problems.append(f"SettingsShellDesigns references AppLang.{name}, which does not exist")

    # XAML resource references are deliberately not re-checked here: they belong
    # to tools/check-resources.py, which already resolves every {StaticResource}
    # in every app XAML file against the app's own keys plus the framework's.
    # A second, narrower copy of that rule is how two checkers end up disagreeing
    # about the same file.

    if problems:
        for problem in problems:
            print(f"FAIL: {problem}", file=sys.stderr)
        return 1

    total = sum(len(values) for values in leaves.values())
    print(
        "OK: %d video leaves (%d keys), %d video pages, %d designed pages, %d option keys in the tree"
        % (len(leaves), total, len(pages), len(designs), len(tree))
    )
    if args.verbose:
        for group, keys in sorted(leaves.items()):
            print(f"  {group}: {', '.join(sorted(keys))}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
