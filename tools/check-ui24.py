#!/usr/bin/env python3
"""UI24 settings-search contract: real index, rendered paths, reveal and return.

The semantic ranker is exercised by tests/conf/SettingsSearchTests.cs. This
checker pins the bridge between that pure logic and the WinUI page: entries are
built from real option fields/paths, groups are rendered above the existing
editable SettingsCard rows, a path click re-resolves the live page and target
row, a collapsed diagnostics group is expanded before BringIntoView, and Back /
clear / UI23 component-centre and shader-chain safety remain in place.
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

for stream in (sys.stdout, sys.stderr):
    try:
        stream.reconfigure(encoding="utf-8", errors="replace")
    except (AttributeError, ValueError):
        pass

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app"
SETTINGS = APP / "Domains" / "Settings"
CONTROLS = SETTINGS / "Controls"
SHELL = SETTINGS / "Shell"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def normalized(path: Path) -> str:
    return read(path).replace("\r\n", "\n")


def require(ok: bool, message: str) -> None:
    if not ok:
        raise SystemExit("FAIL: " + message)


def method_body(source: str, marker: str) -> str:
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


search = normalized(SETTINGS / "Layout" / "SettingsSearch.cs")
vocabulary = normalized(SETTINGS / "Layout" / "BilingualSearchVocabulary.cs")
page = normalized(SETTINGS / "SettingsPage.xaml.cs")
search_page = normalized(SETTINGS / "SettingsPage.Search.cs")
scope = normalized(SETTINGS / "SettingsPage.Scope.cs")
navigation = normalized(SETTINGS / "SettingsPage.Navigation.cs")
option_list = normalized(CONTROLS / "OptionListControl.xaml.cs")
option_xaml = normalized(CONTROLS / "OptionListControl.xaml")
selector = normalized(CONTROLS / "OptionTemplateSelector.cs")
result_model = normalized(CONTROLS / "SettingsSearchResultGroup.cs")
host = normalized(SHELL / "SettingsShellPageHost.xaml.cs")
designs = normalized(SHELL / "SettingsShellDesigns.cs")
row_control = normalized(SHELL / "SettingsShellRowControl.xaml.cs")

# ---- pure ranker/grouping is UI-free and keeps the promised fields --------
for token in (
        "internal sealed record SettingsSearchPath(",
        "internal sealed class OptionSearchEntry",
        "internal static List<OptionSearchEntry> Search(",
        "internal static List<SettingsSearchGroup> BuildGroups(",
        "internal static SettingsBrowsePage? ResolvePage(",
        "internal static string Canonical(",
        "IsSeparator(char ch)",
        "ContainsSubsequence(query, label)", "ContainsSubsequence(query, mpv)",
        "ContainsSubsequence(query, key)", "!literal || hit.Rank != RankFuzzy",
        "RankLabelExact", "RankMpvExact", "RankKeyExact", "RankPageExact",
        "RankGroupExact", "RankCategoryExact", "RankAliasExact", "RankDescription",
        "RankValues", "OrderedRanks"):
    require(token in search, "pure search contract missing: " + token)
for forbidden in ("Microsoft.UI.Xaml", "System.IO", "Registry", "Credential",
                  "AppSetting", "Getter", "ChoicesProvider", "CheckItemsProvider"):
    require(forbidden not in search, "pure search must not read UI/live/stored input: " + forbidden)
resolve = method_body(search, "internal static SettingsBrowsePage? ResolvePage(")
for token in ("!path.CanNavigate", "path.PageAddress", "targetKey",
              "SettingsRouting.PageFor(pages, path.PageAddress)",
              "page.Keys.Contains(targetKey, StringComparer.Ordinal)"):
    require(token in resolve, "path resolver lost a truthfulness guard: " + token)
groups_body = method_body(search, "internal static List<SettingsSearchGroup> BuildGroups(")
for token in ("orderedPaths", "buckets[entry.Path]", "new SettingsSearchGroup(path, buckets[path])"):
    require(token in groups_body, "path grouping lost its deterministic bucket: " + token)

# ---- authored zh/en vocabulary, no live/stored input ----------------------
for token in (
        "internal sealed class BilingualSearchVocabulary",
        "typeof(AppLang)", "BindingFlags.Public | BindingFlags.Instance",
        "internal BilingualSearchVocabulary(AppLang current, params AppLang[] others)",
        "internal IReadOnlyList<string> AlternativesFor(string? value)",
        "property.GetValue(current) as string", "property.GetValue(other) as string"):
    require(token in vocabulary, "bilingual vocabulary contract missing: " + token)
for forbidden in ("Microsoft.UI.Xaml", "System.IO", "Registry", "Credential",
                  "AppSetting", "Getter", "ChoicesProvider", "CheckItemsProvider"):
    require(forbidden not in vocabulary, "bilingual vocabulary must stay authored-only: " + forbidden)

# ---- index builder: every option, real fields, no live values -------------
rebuild = method_body(page, "private void RebuildSearchIndex()")
require(rebuild.find("RebuildSearchPaths();") >= 0
        and rebuild.find("RebuildSearchPaths();") < rebuild.find("foreach (var option in ScopedSettings())"),
        "search paths are not rebuilt before entries")
require("foreach (var option in ScopedSettings())" in rebuild
        and "_optionSearchIndex[option.Key] = BuildSearchEntry(option);" in rebuild,
        "not every scoped option feeds the index")
require("new BilingualSearchVocabulary(" in rebuild
        and "EnglishSearchVocabulary.Value" in rebuild
        and "ChineseSearchVocabulary.Value" in rebuild,
        "search entries no longer receive both authored zh-CN/en-US vocabularies")
require('ResolveFilePath("en-US")' in page and 'ResolveFilePath("zh-CN")' in page,
        "search vocabularies must come from the real authored language files")
build = method_body(page, "private OptionSearchEntry BuildSearchEntry(Option option)")
for token in ("option.Label", "option.Description", "option.Descriptor?.MpvName",
              "option.Section", "option.Choices", "CheckItems", "option.Key",
              "SearchPathFor(option)", "GetCategoryAliases(category)",
              "ComponentCenterSearch.SearchText(", "BrowseSectionCaption(option)",
              "AddAlternatives(option.Label)", "AddAlternatives(option.Description)",
              "AddAlternatives(path.CategoryCaption)", "AddAlternatives(path.PageCaption)",
              "AddAlternatives(path.GroupCaption)", "vocabulary.AlternativesFor(localized)",
              "Path = path", "Key = option.Key", "MpvName = mpvName",
              "Aliases =", "Values =", "Order = Settings.IndexOf(option)"):
    require(token in build, "search entry missing indexed field: " + token)
for forbidden in ("option.Getter", "ChoicesProvider", "CheckItemsProvider",
                  "AppContext.AppSetting", "SafeInvoke", "Credential", "MusicOnlineKey"):
    require(forbidden not in build, "search entry reads live/stored/credential input: " + forbidden)
ranked = method_body(page, "private List<OptionSearchEntry> RankedSearchEntries(")
require("SettingsSearch.Search(" in ranked and "ScopedSettings().Where(option => option.IsVisible)" in ranked,
        "ranked entries no longer filter visible live options through the pure ranker")

# ---- path map comes from the live page model, not invented captions -------
path_rebuild = method_body(search_page, "private void RebuildSearchPaths()")
for token in (
        "_searchPaths.Clear()", "visibleCategories = _displayedCategoryKeys.ToHashSet",
        "BrowsePagesForCategory(categoryKey)", "var categoryCaption = ScopeCategoryCaption(categoryKey)",
        "SettingsShellDesigns.DesignFor(page.GroupId)",
        "design != SettingsShellDesigns.NavigationHome",
        "SettingsShellDesigns.BuildProjected(\n                        design, tree, leafRows, [], CanResetOption, null, SourcePage, page.Caption)",
        "if (item.NavigationTag is not null || item.Setting is not { } setting", "rendered.Add(setting.Key)",
        "page.Address, page.Caption", "group.Caption ?? string.Empty", "group.IsExpander",
        "visibleCategories.Contains(categoryKey)", "!setting.IsHiddenByUser", "setting.IsVisible",
        "foreach (var option in leafRows.Where(option => !rendered.Contains(option.Key)))",
        "BrowseContentGroupCaptionFor(option, categoryKey)",
        "option.IsHiddenByUser", "page.Keys.Contains(option.Key, StringComparer.Ordinal)"):
    require(token in path_rebuild, "real rendered path builder marker missing: " + token)
require("string.Empty, false, false" in path_rebuild,
        "unlocatable search paths are not explicitly non-navigable/plain")
# No display path is hard-coded: captions come only from ScopeCategoryCaption /
# the actual built SettingsShellGroup.Caption / page.Caption.
require(not re.search(r'"[^"\n]*[\u4e00-\u9fff][^"\n]*"', path_rebuild),
        "a localized path caption was hard-coded in the search path builder")

browse_for = method_body(search_page, "private List<SettingsBrowsePage> BrowsePagesForCategory(")
for token in ("CategoryRowsFor(categoryKey)", "option.IsHiddenByUser",
              "IsAdvancedBrowseRow(option)", "BrowseSectionCaption(option)",
              "HasCustomBrowseSection(option)", "BrowseGroupId(option, caption, advanced, custom)",
              "SettingsTopNavigation.PageOrder(categoryKey, row.GroupId)",
              "return SettingsBrowsePages.Build(rows);"):
    require(token in browse_for, "search path projection no longer mirrors real browsing: " + token)
group_build = method_body(search_page, "private List<SettingsSearchResultGroup> BuildSearchGroups(")
require("SettingsSearch.BuildGroups(RankedSearchEntries(query))" in group_build
        and "byKey.GetValueOrDefault(entry.Key)" in group_build
        and ".Where(option => option.IsVisible)" in group_build,
        "search groups no longer map ranked keys back to visible live Options")

# ---- click resolver / reveal / Back / clear --------------------------------
click = method_body(search_page, "private void SearchPathRequested(SettingsSearchPath path, string targetKey)")
for token in (
        'if (_customizeMode || string.IsNullOrWhiteSpace(SearchBox?.Text))',
        "SettingsSearch.ResolvePage(\n            BrowsePagesForCategory(path.CategoryKey), path, targetKey)",
        "option?.IsVisible is not true", "return;", "_pendingSearchRevealKey = targetKey;",
        "if (page.Keys.Contains(SettingsComponentCenter.PageKey, StringComparer.Ordinal))",
        "ShowComponentCenter(focusDlss5: moved);", "ShowBrowseLocation(path.CategoryKey, page.Address);",
        "RevealPendingSearchTarget();"):
    require(token in click, "search path click lost resolver/reveal marker: " + token)
require(click.find("return;") < click.find("_pendingSearchRevealKey = targetKey;"),
        "failed path resolution no longer leaves search/results intact")
require("focusDlss5: true" not in click and "SettingsComponentCenter.IsDlss5Moved(row.Key)" in click
        and "SettingsSearch.Canonical(row.Key) == query" in click and "!row.IsHiddenByUser" in click,
        "only a moved DLSS command may request its detail")
for forbidden in ("ShowComponentCenter(focusDlss5: true)", "WriteManagedMpvConfig", "ResetOptions",
                  "ActionHandler", "ApplySaved", "RefreshCatalog", "InstallAsync", "ApplyMpv",
                  "AppContext.AppSetting", ".Setter", ".Getter"):
    require(forbidden not in search_page, "search path handling runs configuration/action code: " + forbidden)
reveal = method_body(search_page, "private void RevealPendingSearchTarget()")
for token in ("_pendingSearchRevealKey is not { Length: > 0 } key", "_pendingSearchRevealKey = null;",
              "_shellHost is not null && ShellHost.Visibility == Visibility.Visible",
              "_shellHost.RevealKey(key)", "OptionsControl.ScrollToOption(key);"):
    require(token in reveal, "pending search reveal lost a target path: " + token)

scope_show = method_body(scope, "private void ShowScopedOptions(")
require("OptionsControl.IsSearchResultList = searchResults;" in scope_show
        and "OptionsControl.OptionList = options;" in scope_show
        and scope_show.find("IsSearchResultList = searchResults;") < scope_show.find("OptionList = options;"),
        "ShowScopedOptions lost its search-mode ordering")
require("OptionsControl.SearchGroups = searchResults ? OptionsControl.SearchGroups : [];" in scope_show,
        "leaving search no longer clears stale path groups")
browse_nav = method_body(navigation, "private void UpdateBrowseNavigation()")
require("OptionsControl.IsSearchResultList = false;" in browse_nav and "OptionsControl.SearchGroups = [];" in browse_nav,
        "ordinary navigation no longer resets search result rendering")
update = method_body(page, "private void UpdateOptions()")
require(update.count("ShowScopedOptions(RankedSearchMatches(query), searchResults: true);") == 1,
        "search render call must occur once in UpdateOptions")
require("OptionsControl.SearchGroups = BuildSearchGroups(query);" in update,
        "UpdateOptions no longer assigns search groups")
require(update.find("OptionsControl.SearchGroups = BuildSearchGroups(query);") >= 0
        and update.find("OptionsControl.SearchGroups = BuildSearchGroups(query);")
        < update.find("ShowScopedOptions(RankedSearchMatches(query), searchResults: true);"),
        "search groups are not set before the result list rebuilds")
for token in ("_selectedSection = null;", "_browsingAdvanced = false;"):
    require(token in method_body(page, "private void ApplySearchQuery(string query)"),
            "search no longer leaves drill-down: " + token)
go_back = method_body(navigation, "internal void GoBack()")
for token in ("_pendingSearchQuery = previous.Query;", "search.Text = previous.Query;",
              "SettingsTopNavigation.ResolveRoute(previous.Category, previous.Anchor)",
              "_selectedSection = restored.Section;", "UpdateOptions();"):
    require(token in go_back, "Back no longer restores search query/leaf: " + token)
require("RememberLastCategory(restored.Category);" in go_back,
        "Back no longer remembers the restored valid category")
clear = method_body(page, "internal void SearchBox_TextChanged(")
for token in ("if (string.IsNullOrEmpty(query))", "_pendingSearchQuery = string.Empty;",
              "RestoreSearchHistorySuggestions();", "UpdateOptions();"):
    require(token in clear, "clear-search path changed: " + token)

# ---- search-only path header uses existing cards; no nested card/scroll ----
for token in ("public sealed class SearchPathHeaderItem", "DisplayText", "CanNavigate",
              "NavigateVisibility", "DirectVisibility", "internal string TargetKey",
              "internal static SearchPathHeaderItem From("):
    require(token in result_model, "search path header model missing: " + token)
require(option_xaml.count('x:Key="SearchPathTemplate"') == 1, "expected one search path template")
template = option_xaml[option_xaml.find('x:Key="SearchPathTemplate"'):]
template = template[:template.find("</DataTemplate>") + len("</DataTemplate>")]
for token in (
        '<Button', 'Click="SearchPath_Click"', 'Tag="{x:Bind}"',
        'AutomationProperties.Name="{x:Bind AccessibleName, Mode=OneTime}"',
        'ToolTipService.ToolTip="{x:Bind AccessibleName, Mode=OneTime}"',
        'Visibility="{x:Bind NavigateVisibility, Mode=OneTime}"',
        'TextWrapping="Wrap"', 'Visibility="{x:Bind DirectVisibility, Mode=OneTime}"'):
    require(token in template, "search path template missing focus/accessibility/wrap marker: " + token)
for forbidden in ("<Expander", "<ScrollViewer", "<SettingsCard", "SettingsShellRowControl"):
    require(forbidden not in template, "path caption became a nested card/scroller or shell row: " + forbidden)
require("public DataTemplate? SearchPathTemplate" in selector
        and "item is SearchPathHeaderItem && SearchPathTemplate is not null" in selector,
        "template selector lost the search path template branch")
require('SearchPathTemplate="{StaticResource SearchPathTemplate}"' in option_xaml,
        "OptionTemplateSelector was not given SearchPathTemplate")
require("internal IReadOnlyList<SettingsSearchResultGroup> SearchGroups { get; set; } = [];" in option_list
        and "internal event Action<SettingsSearchPath, string>? SearchPathRequested;" in option_list,
        "OptionListControl lost its search-groups/channel API")
click_path = method_body(option_list, "private void SearchPath_Click(")
require("SearchPathHeaderItem { CanNavigate: true }" in click_path
        and "SearchPathRequested?.Invoke(header.Path, header.TargetKey);" in click_path,
        "search path click is not gated on the locatable flag")
for token in (
        "var searchGroups = IsSearchResultList && !CustomizeMode && SearchGroups.Count > 0;",
        "var visibleByKey = visible", "var placed = new HashSet<string>(StringComparer.Ordinal);",
        "searchHeaders[groupOptions[0].Key] = SearchPathHeaderItem.From(",
        "group.Path, groupOptions[0].Key, AppContext.AppLang.ShellOpenDetails);",
        "if (searchHeaders.TryGetValue(option.Key, out var pathHeader))",
        "var showHeaders = !searchGroups && sectionCount >= 2;",
        "var componentSearchResults = IsSearchResultList && !CustomizeMode;",
        "var componentNavigation = componentSearchResults"):
    require(token in option_list, "OptionListControl search grouping marker missing: " + token)
require(option_list.count("new SectionCardItem") == 1,
        "component-centre single navigation card construction drifted")
comp = re.search(r"if \(componentNavigation\)\s*\{(?P<body>.*?)\n\s*continue;\s*\n\s*\}", option_list, re.S)
require(comp is not None and "SectionId = ComponentCenterSearch.ResultAddress" in comp.group("body"),
        "component-centre unique navigation result was replaced by a live editor")
require("SettingsShellRowControl" not in option_xaml[option_xaml.find('x:Key="SearchPathTemplate"'):option_xaml.find('x:Key="SearchPathTemplate"')+2500],
        "path header nests a shell row unexpectedly")

# ---- shared Shell: expand the actual owning block, then scroll-------------
require("private readonly Dictionary<string, Expander> _rowExpanders" in host,
        "shared Shell does not track expander owners")
detach = method_body(host, "internal void DetachRows()")
require("_rowExpanders.Clear();" in detach and "row.Detach();" in detach and "_rows.Clear();" in detach,
        "shared Shell detach no longer clears rows, expanders and subscriptions")
reveal_host = method_body(host, "internal bool RevealKey(string key)")
for token in (
        "string.Equals(candidate.Item?.Key, key, StringComparison.Ordinal)",
        "_rowExpanders.TryGetValue(key, out var expander)",
        "expander.IsExpanded = true;",
        "row.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>",
        "row.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });",
        "var retries = 3;",
        "var timer = row.DispatcherQueue.CreateTimer();",
        "timer.Interval = TimeSpan.FromMilliseconds(90);",
        "timer.IsRepeating = true;",
        "if (--retries <= 0 || row.XamlRoot is null)",
        "timer.Stop();",
        "timer.Start();",
        "return true;"):
    require(token in reveal_host, "shared Shell reveal/expand marker missing: " + token)
expand_at = reveal_host.find("expander.IsExpanded = true;")
queue_at = reveal_host.find("row.DispatcherQueue.TryEnqueue(")
scroll_at = reveal_host.find("row.StartBringIntoView(")
timer_at = reveal_host.find("var timer = row.DispatcherQueue.CreateTimer();")
retry_scroll_at = reveal_host.find("row.StartBringIntoView(", scroll_at + 1)
require(0 <= expand_at < queue_at < scroll_at < timer_at < retry_scroll_at,
        "shared Shell must expand, make the initial deferred request, then schedule the non-animated layout-settle retries")
require(reveal_host.count("row.DispatcherQueue.TryEnqueue(") == 1
        and reveal_host.count("row.StartBringIntoView(") == 2
        and "expander.UpdateLayout();" not in reveal_host,
        "shared Shell reveal must use one deferred path plus its timer retry, without a synchronous layout call")
require("if (_rowExpanders.TryGetValue(key, out var expander))" in reveal_host,
        "shared Shell must expand the real owning block before requesting the reveal")
require("_rowExpanders[item.Key] = expander;" in host,
        "expander rows are not mapped to their owner")
require("foreach (var item in group.Items)" in method_body(host, "private Expander BuildExpander("),
        "expander builder no longer enumerates its real rows")
require("internal void Detach()" in row_control and "EditorHost.Content = null;" in row_control
        and "Editor = null;" in row_control,
        "UI23 reusable row detach contract changed")

# ---- UI23 shader-control reuse and null-safe model projection --------------
require("shaderList ?? new FiltersShellListControl" not in designs,
        "path model projection still constructs a throwaway shader control")
require("new FiltersShellListControl" not in designs,
        "SettingsShellDesigns must only receive the page-owned shader list")
filters = method_body(designs, "private static SettingsShellPage BuildFilters(")
for token in ("var chain = shaderList;", "if (chain is not null && tree.TryGetValue(\"GlslShaders\", out var shaderOption))",
              "chain.Bind(shaderOption);", "CustomContent = () => chain,",
              "Setting = tree.GetValueOrDefault(\"GlslShaders\")"):
    require(token in filters, "filters page lost its UI23 chain binding/lifecycle: " + token)
require(designs.count("CustomContent =") == 1,
        "expected exactly one live custom-content host (the shader chain)")

print("UI24 OK: pure bilingual search + real paths/groups render above editable Windows Settings cards; "
      "path clicks re-resolve live pages, expand and reveal real rows; Back restores query, "
      "clear returns to the category root, component-centre/shader lifecycle stay intact")
