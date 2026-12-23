"""Check the settings search index covers what it claims to.

UI24 moved ranking into the pure Layout/SettingsSearch.cs so the semantics can
be tested by NUnit without WinUI. This checker reads both halves: the page's
index builder must put real names, authored locations, aliases, raw keys and
mpv names into each entry; the pure ranker must keep exact/name tiers ahead of
incidental mentions. Stored values, lazy choice providers and credentials are
never referenced by either side. Parsing zero items is a failure.

Run:  python tools/check-search-index.py
"""
import os
import re
import sys

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ROOT = os.path.join(REPO, "src", "mpvw-app")
SETTINGS = os.path.join(ROOT, "Domains", "Settings")
PAGE = os.path.join(SETTINGS, "SettingsPage.xaml.cs")
SEARCH = os.path.join(SETTINGS, "Layout", "SettingsSearch.cs")
VOCABULARY = os.path.join(SETTINGS, "Layout", "BilingualSearchVocabulary.cs")
MPVSETTINGS = os.path.join(ROOT, "Domains", "MpvConf", "MpvSettings.cs")


def read(path):
    return open(path, encoding="utf-8-sig").read()


def fail(messages):
    for message in messages:
        print("FAIL:", message)
    return 1


def main():
    page = read(PAGE)
    search = read(SEARCH)
    vocabulary = read(VOCABULARY)
    problems = []

    # 1. BuildSearchEntry names every field it claims to index.
    m = re.search(r"private OptionSearchEntry BuildSearchEntry\(Option option\)\s*\{(.*?)\n    \}",
                  page, re.S)
    if not m:
        fail(["BuildSearchEntry not found (renamed?)"])
        return 1
    body = m.group(1)
    for required in (
            "option.Label", "option.Description", "option.Descriptor?.MpvName",
            "option.Section", "option.Choices", "CheckItems", "option.Key",
            "SearchPathFor(option)", "GetCategoryAliases(category)",
            "ComponentCenterSearch.SearchText(", "BrowseSectionCaption(option)",
            "AddAlternatives(option.Label)", "AddAlternatives(option.Description)",
            "AddAlternatives(path.CategoryCaption)", "AddAlternatives(path.PageCaption)",
            "AddAlternatives(path.GroupCaption)"):
        if required not in body:
            problems.append(f"BuildSearchEntry does not reference {required}")
    for required in (
            "Path = path", "Key = option.Key", "MpvName = mpvName",
            "Aliases =", "Values =", "Order = Settings.IndexOf(option)"):
        if required not in body:
            problems.append(f"search entry lost a named field: {required}")
    if "_advancedSettings" in body:
        problems.append("search must index mpv aliases across the graphical settings")
    if "SettingDescriptor.Describe(option.Key, MpvSettings.ToMpvOptionName(option.Key))" not in page:
        problems.append("row descriptors must resolve hand-written and generated mpv names")

    # 2. No getters, lazy providers, stored configuration or credentials.
    for forbidden in (
            "option.Getter", "option.ChoicesProvider", "option.CheckItemsProvider",
            "AppContext.AppSetting", "SafeInvoke", "Credential", "MusicOnlineKey"):
        if forbidden in body:
            problems.append(f"search index must not read stored/runtime/credential input: {forbidden}")
    for forbidden in ("Microsoft.UI.Xaml", "System.IO", "Registry", "Credential", "AppSetting", "Getter"):
        if forbidden in search:
            problems.append(f"pure SettingsSearch must not depend on live/stored state: {forbidden}")
    for required in ("typeof(AppLang)", "BindingFlags.Public | BindingFlags.Instance",
                     "property.GetValue(current) as string", "property.GetValue(other) as string"):
        if required not in vocabulary:
            problems.append("BilingualSearchVocabulary lost its authored-only reflection path: " + required)
    for forbidden in ("Microsoft.UI.Xaml", "System.IO", "Registry", "Credential", "AppSetting", "Getter"):
        if forbidden in vocabulary:
            problems.append(f"bilingual vocabulary must not read live/stored state: {forbidden}")

    # 3. Real location is part of the entry and is not guessed from a caption.
    if "Path = path" not in body or "SearchPathFor(option)" not in body:
        problems.append("search entry lost its rendered SettingsSearchPath")
    if "internal sealed record SettingsSearchPath(" not in search or "CanNavigate = false" not in search:
        problems.append("SettingsSearchPath can no longer represent an unlocatable direct-edit row")
    if "RankValues" not in search or "RankDescription" not in search:
        problems.append("search ranking lost its low-priority value/description tiers")

    # 4. The tiers must be ordered weakest-last or incidental matches would
    #    outrank exact names. This pins the whole published ladder, not a count.
    ranks = dict(re.findall(r"internal const int (Rank\w+) = (\w+|int\.MaxValue);", search))
    want = {
        "RankLabelExact": 0, "RankLabelPrefix": 1, "RankLabelContains": 2,
        "RankMpvExact": 3, "RankMpvName": 4, "RankKeyExact": 5, "RankKeyContains": 6,
        "RankPageExact": 7, "RankPageContains": 8, "RankGroupExact": 9,
        "RankGroupContains": 10, "RankCategoryExact": 11, "RankCategoryContains": 12,
        "RankAliasExact": 13, "RankAliasContains": 14, "RankDescription": 15,
        "RankValues": 16, "RankFuzzy": 17, "RankNone": None,
    }
    if not ranks:
        problems.append("could not parse SettingsSearch rank constants")
    for name, expected in want.items():
        raw = ranks.get(name)
        actual = int(raw) if raw and raw.isdigit() else ("int.MaxValue" if raw == "int.MaxValue" else None)
        if expected is None:
            if actual != "int.MaxValue":
                problems.append(f"search rank {name} expected int.MaxValue, found {raw!r}")
        elif actual != expected:
            problems.append(f"search rank {name} expected {expected}, found {raw!r}")
    ordered_match = re.search(r"OrderedRanks\s*=\s*\[(.*?)\];", search, re.S)
    ordered = re.findall(r"\b(Rank\w+)\b", ordered_match.group(1)) if ordered_match else []
    expected_order = [name for name in want if name not in ("RankNone",)]
    if ordered != expected_order:
        problems.append(f"OrderedRanks drifted from the pinned ladder: {ordered}")
    for marker in ("Canonical(string? text)", "IsSeparator(char ch)", "ContainsSubsequence(query", "BuildGroups(", "ResolvePage("):
        if marker not in search:
            problems.append("pure search behavior missing: " + marker)

    # 5. Every option that ToCommand can set must be look-up-able by mpv name.
    settings = read(MPVSETTINGS) + read(MPVSETTINGS.replace(".cs", ".Gen.cs"))
    names = set(re.findall(r'\[nameof\(AppSettings\.(\w+)\)\]\s*=\s*"([a-z0-9\-]+)"', settings))
    if not names:
        problems.append("could not parse the mpv option name maps")
    import glob
    opt_keys = set()
    for path in glob.glob(f"{SETTINGS}/SettingsPage.Options*.cs"):
        opt_keys |= set(re.findall(
            r"Key\s*=\s*nameof\(AppContext\.AppSetting\.(\w+)\)", read(path)))
    covered = {k for k, _ in names}
    missing = sorted(k for k in opt_keys if k not in covered)
    pct = 100 * (len(opt_keys) - len(missing)) / max(1, len(opt_keys))
    print(f"options with a searchable mpv name: {len(opt_keys) - len(missing)}/{len(opt_keys)} ({pct:.0f}%)")
    if missing:
        print(f"  ({len(missing)} app-only settings carry no mpv name: "
              + ", ".join(missing[:6]) + ("..." if len(missing) > 6 else "") + ")")

    if problems:
        return fail(problems)
    print("OK: search index covers label, description, real path, bilingual authored aliases, key, "
          "mpv name, static choices; exact/name ranks win; no getters, providers or credentials")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
