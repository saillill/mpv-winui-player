#!/usr/bin/env python3
"""UI-38 B01: home and navigation preferences contract."""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP = ROOT / "src" / "mpvw-app"
problems: list[str] = []


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig") if path.exists() else ""


def need(text: str, token: str, where: str) -> None:
    if token not in text:
        problems.append(f"{where}: missing {token!r}")


def forbid(text: str, token: str, where: str) -> None:
    if token in text:
        problems.append(f"{where}: forbidden {token!r}")


model = read(APP / "Domains/SettingsModel/HomeNavigationPreferences.cs")
settings = read(APP / "Domains/SettingsModel/AppSettings.Home.cs")
music = read(APP / "Domains/Playback/MpvPlayerPage.Library.Music.cs")
library = read(APP / "Domains/Playback/MpvPlayerPage_Library.cs")
home = read(APP / "Domains/Playback/MpvPlayerPage.HomePreferences.cs")
page_xaml = read(APP / "Domains/Playback/MpvPlayerPage.xaml")
shell = read(APP / "Shell/MainWindow.xaml.cs")
shell_style = read(APP / "Shell/MainWindow_Style.cs")
designs = read(APP / "Domains/Settings/Shell/SettingsShellDesigns.cs")
top_nav = read(APP / "Domains/Settings/Layout/SettingsTopNavigation.cs")
nav_text = read(APP / "Domains/Settings/SettingsTopNavigationText.cs")
nav_page = read(APP / "Domains/Settings/SettingsPage.Navigation.cs")
nav_control = read(APP / "Domains/Settings/Shell/HomeNavigationControl.cs")
lang_shell = read(APP / "Lexicon/Language/AppLang.Shell.cs")
lang = read(APP / "Lexicon/Language/AppLang.cs")
drift = read(ROOT / "tools/check-settings-drift.py")
loc = read(ROOT / "tools/check-localization.py")

# Model: versioned JSON, exact known ids, unknown preservation, safe sources.
for token in (
    "CurrentVersion = 1", "MaxSectionRows = 6", "LocalSource = \"local\"",
    "AllSources = \"all\"", "RemoteSourcePrefix = \"remote:\"",
    "Watched = \"watched\"", "Listened = \"listened\"",
    "OpenFile = \"open-file\"", "OpenFolder = \"open-folder\"", "OpenUrl = \"open-url\"",
    "Home = \"home\"", "Music = \"music\"", "Videos = \"videos\"",
    "Queue = \"queue\"", "Playlists = \"playlists\"",
    "CreateDefault()", "Normalize()", "Read(string? json)", "Serialize()",
    "CloneExcept", "AdditionalData", "MoveHomeSection", "SetHomeSectionVisible",
    "SetHomeSectionRows", "SetHomeSectionSource", "MoveQuickAction",
    "SetQuickActionVisible", "MoveNavigationItem", "SetNavigationVisible",
    "MatchesSource", "TryGetRemoteSourceId", "TakeCount",
):
    need(model, token, "HomeNavigationPreferences.cs")
for forbidden in ("RemoteMediaSource.Root", "JellyfinCredential", "password", "Token ="):
    forbid(model, forbidden, "HomeNavigationPreferences.cs")
need(settings, "HomeNavigationPreferences", "AppSettings.Home.cs")
need(settings, "_dataSetting.SetValue", "AppSettings.Home.cs")

# Home: section order/visibility/rows/source all come from one preference read.
for token in (
    "HomeNavigationPreferences", ".Read(AppContext.AppSetting.HomeNavigationPreferences)",
    "visibleSections", "HomeNavigationIds.HomeSections", "HomeNavigationPolicy.MatchesSource",
    "HomeNavigationIds.Listened", "section.Rows", "HomeNavigationPolicy.TakeCount",
    "HomeSectionCards_", "return shown;",
):
    need(music, token, "MpvPlayerPage.Library.Music.cs")
need(library, "HomeCandidateEntries()", "MpvPlayerPage_Library.cs")
need(library, "homeBandCount = BuildHomeSections(cards)", "MpvPlayerPage_Library.cs")
need(library, "ApplyHomeQuickActions(isHome && string.IsNullOrWhiteSpace(_libraryFilter))",
     "MpvPlayerPage_Library.cs")

# Candidate pool and source restriction: no fallback to local for a missing source.
for token in (
    "HomeCandidateEntries()", "includeLocal", "includeAllRemote", "sourceIds",
    "HomeNavigationPolicy.TryGetRemoteSourceId", "RemoteEntriesForHome",
    "seenPaths",
):
    need(home, token, "MpvPlayerPage.HomePreferences.cs")
for token in ("RemoteEntriesForHome", "sourceIds.Contains(source.Id)", "RemoteUp"):
    need(home, token, "MpvPlayerPage.HomePreferences.cs")

# Quick actions: ordered/visible, accessible, and narrow-window overflow.
for token in (
    "ApplyHomeQuickActions", "RebuildHomeQuickActions", "HomeQuickAvailableWidth",
    "HomeQuickOverflow", "HomeQuickMenu_", "HomeQuick_", "HomeOpenControls.Children.Clear()",
    "Auto", "allInOverflow", "DescriptiveMenuItem.Configure",
    "RunHomeQuickAction", "RefreshHomeNavigationPreferences",
):
    need(home, token, "MpvPlayerPage.HomePreferences.cs")
need(page_xaml, "x:Name=\"HomeOpenControls\"", "MpvPlayerPage.xaml")
need(page_xaml, "x:Name=\"LibraryHeadingGrid\"", "MpvPlayerPage.xaml")
need(page_xaml, "SizeChanged=\"LibraryHeader_SizeChanged\"", "MpvPlayerPage.xaml")
need(home, "LibraryHost.ActualWidth", "MpvPlayerPage.HomePreferences.cs")
need(home, "MpvLibraryHeaderMargin", "MpvPlayerPage.HomePreferences.cs")
for token in ("HomeOpenFileItem", "HomeOpenFolderItem", "HomeOpenUrlItem", "HomeOpenMenuButton"):
    forbid(page_xaml, token, "MpvPlayerPage.xaml")
forbid(home, "MpvIconFontFamily", "MpvPlayerPage.HomePreferences.cs")
forbid(nav_control, "MpvIconFontFamily", "HomeNavigationControl.cs")

# Navigation: one ordered projection, home fallback and immediate rebuild.
for token in (
    "HomeNavigationPreferences", "preferences.NavigationItems",
    "visible.Add(section)", "previousKey = \"home\"", "ShellNav.MenuItems.Clear()",
    "AutomationProperties.SetAutomationId(item, \"ShellNav_\"",
    "NavigationViewItemSeparator", "ShellNav.SelectedItem = restore",
):
    need(shell, token, "MainWindow.xaml.cs")
for token in ("HomeNavigationPreferences", "BuildShellNavigation()", "RefreshHomeNavigationPreferences"):
    need(shell_style, token, "MainWindow_Style.cs")
for token in ("OpenFileMenuItem", "OpenFolderMenuItem", "OpenUrlMenuItem"):
    need(shell, f"AutomationProperties.SetName({token}", "MainWindow.xaml.cs")

# Settings page under Appearance, not the paused generic layout editor.
for token in (
    "HomeNavigationPage", "AppearanceCategory", "Pages =",
    "new(HomeNavigationPage, AppearanceCategory)", "HomeNavigationPage => [",
):
    need(top_nav, token, "SettingsTopNavigation.cs")
for token in ("BrowseHomeNavigation", "HomeNavigationPage"):
    need(nav_text, token, "SettingsTopNavigationText.cs")
for token in (
    "IncludeHomeNavigationPage", "HomeNavigationPage",
    "nameof(AppSettings.HomeNavigationPreferences)",
    "SettingsTopNavigation.ControlBarPage",
):
    need(nav_page, token, "SettingsPage.Navigation.cs")
for token in ("IncludeHomeNavigationPage(categoryKey, pages)",):
    need(read(APP / "Domains/Settings/SettingsPage.Search.cs"), token, "SettingsPage.Search.cs")
for token in (
    "SettingsTopNavigation.HomeNavigationPage => BuildHomeNavigation",
    "BuildHomeNavigation", "HomeNavigationControl", "HomeSettingsSectionsTitle",
    "HomeSettingsQuickActionsTitle", "HomeSettingsQuickActionsNote",
    "HomeSettingsNavigationTitle", "HomeSettingsNavigationNote",
    "HomeNavigationReset",
):
    need(designs, token, "SettingsShellDesigns.cs")
for token in (
    "HomeNavigationControl", "HomeSettingsVisible", "HomeSettingsRows",
    "HomeSettingsSource", "HomeSettingsSourceLocal", "HomeSettingsSourceAll",
    "HomeSettingsSourceMissing", "HomeSettingsMoveUp", "HomeSettingsMoveDown",
    "HomeSettingsHomeRequired", "HomeSettingsRestoreDefaults",
    "HomeNavigationPolicy.SourceForRemote", "RemoteMediaSourceStore",
    "AutomationProperties.SetAutomationId", "Commit(",
    "var isNavigation = HomeNavigationIds.NavigationItems.Contains(id, StringComparer.Ordinal)",
):
    need(nav_control, token, "HomeNavigationControl.cs")

# Localization and drift classification.
for token in (
    "BrowseHomeNavigation", "BrowseHomeNavigationHint", "PageHelpHomeNavigation",
    "HomeSettingsSectionsTitle", "HomeSettingsVisible", "HomeSettingsRows",
    "HomeSettingsRowsAll", "HomeSettingsRowFormat", "HomeSettingsRowsFormat", "HomeSettingsSource",
    "HomeSettingsSourceLocal", "HomeSettingsSourceAll", "HomeSettingsSourceMissing",
    "HomeSettingsMoveUp", "HomeSettingsMoveDown", "HomeSettingsQuickActionsTitle",
    "HomeSettingsQuickActionsNote", "HomeSettingsNavigationTitle",
    "HomeSettingsNavigationNote", "HomeSettingsHomeRequired", "HomeSettingsRestoreDefaults",
):
    need(lang_shell, token, "AppLang.Shell.cs")
    need(lang, f"{token} = sampleDefaults.{token};", "AppLang.cs")
    need(loc, f'"{token}"', "check-localization.py")
need(drift, 'CUSTOM_UI_KEYS = {"HomeNavigationPreferences"}', "check-settings-drift.py")
need(drift, 'not_shown = appsettings - option_keys - CUSTOM_UI_KEYS', "check-settings-drift.py")

for language in ("zh-CN.json", "en-US.json"):
    path = APP / "Languages" / language
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    for token in (
        "BrowseHomeNavigation", "BrowseHomeNavigationHint", "PageHelpHomeNavigation",
        "HomeSettingsSectionsTitle", "HomeSettingsVisible", "HomeSettingsRows",
        "HomeSettingsRowsAll", "HomeSettingsRowFormat", "HomeSettingsRowsFormat", "HomeSettingsSource",
        "HomeSettingsSourceLocal", "HomeSettingsSourceAll", "HomeSettingsSourceMissing",
        "HomeSettingsMoveUp", "HomeSettingsMoveDown", "HomeSettingsQuickActionsTitle",
        "HomeSettingsQuickActionsNote", "HomeSettingsNavigationTitle",
        "HomeSettingsNavigationNote", "HomeSettingsHomeRequired", "HomeSettingsRestoreDefaults",
    ):
        if not isinstance(data.get(token), str) or not data[token].strip():
            problems.append(f"{language}: missing localized key {token}")

if problems:
    print("FAIL: UI-38 B01 home and navigation preference contract")
    for problem in problems:
        print("  -", problem)
    sys.exit(1)
print("OK: UI-38 B01 home/navigation preferences, source restriction, settings and responsive quick actions")