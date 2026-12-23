#!/usr/bin/env python3
"""Static regression for the UI-07 quick-control panel shell and DLSS 5 wiring."""

from __future__ import annotations

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "mpvw-app" / "Domains" / "Playback"
SETTINGS = ROOT / "src" / "mpvw-app" / "Domains" / "Settings"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def require(condition: bool, message: str) -> None:
    if not condition:
        raise SystemExit(f"FAIL: {message}")


xaml = read(APP / "QuickControlPanel.xaml")
code = read(APP / "QuickControlPanel.xaml.cs")
panel = read(APP / "PlayerControl.ControlPanel.cs")
video = read(APP / "QuickControlPanel.Video.cs")
audio = read(APP / "QuickControlPanel.Audio.cs")
subtitles = read(APP / "QuickControlPanel.Subtitles.cs")
music = read(APP / "QuickControlPanel.Music.cs")
settings_page = read(SETTINGS / "SettingsPage.Scope.cs")
settings_window = read(SETTINGS / "SettingsWindow.xaml.cs")
main_window = read(ROOT / "src" / "mpvw-app" / "Shell" / "MainWindow.xaml.cs")

for name in ("ContentRoot", "HeaderRow", "HeaderTitle", "SectionScroll",
             "SectionBar", "PageScroll", "PageHost", "FooterRow", "PlaybackDefaultsLink",
             "CloseButton"):
    require(f'x:Name="{name}"' in xaml, f"QuickControlPanel.xaml lacks {name}")
require(xaml.count('x:Name="PageScroll"') == 1, "page content must have one scroll owner")

require("panel.SetPages(pages)" in panel, "host must hand pages to the panel shell")
require("PanelPreferredContentHeight" in panel and "panel.Height" in panel,
        "host must give the panel one stable preferred height")
require("new ScrollViewer" not in panel, "host must not create a scroller per page")
require("BuildPlaybackScope" not in panel, "old page-owned scope row must be gone")
require("pages.Add(new(lang." in panel, "host must use the shared page record")

require("new ToggleSwitch" in video, "DLSS 5 must use a native ToggleSwitch")
require('SubtitleTextBlockStyle' in xaml, "panel title must use the higher subtitle ramp")
require('HeaderScope' not in xaml, "redundant header description must stay removed")
require("TryBeginPreview" in video, "DLSS 5 toggle must use the UI06 shared start path")
require(not re.search(r"(?<!Try)BeginPreview\s*\(", video),
        "DLSS 5 panel must not bypass the shared gate with BeginPreview")
require("SettingsDlss5NeedsVideo" in video, "blocked DLSS start must show the no-video hint")
require("PanelDlss5Starting" in video, "DLSS start must use the short starting status")
require("PanelDlss5Probing" in video and "PanelDlss5Available" in video
        and "PanelDlss5Check" in video,
        "DLSS status must use short probe/ready/check phrases")
require("SettingsDlss5UseBlocked" not in video,
        "technical feature-18 status must not be shown in the panel")
require("SettingsDlss5Actions.ReprobeAsync" in video,
        "first video page must trigger the shared on-demand probe")
require("_panelProbeRequested" in video and "_panelProbeInFlight" in video,
        "panel probe request must be deduplicated")
require("OnContent = string.Empty" in video and "OffContent = string.Empty" in video,
        "the switch must not repeat On/Off text")
gear_start = video.index('Glyph = "\\uE713"')
gear_start = video.rfind("Content = new FontIcon", 0, gear_start)
gear_end = video.index("},", gear_start)
require("FontFamily" not in video[gear_start:gear_end],
        "gear must use the standard system settings glyph, not the panel icon font")
require("Dlss5SettingsRequested" in video, "DLSS gear must raise the direct-settings request")
require("AutomationProperties.SetAutomationId(_panelDlss5Toggle" in video,
        "DLSS toggle needs a stable automation id")

require("panel.Dlss5SettingsRequested" in panel, "host must handle the DLSS gear")
require("showDlss5Detail: true" in panel, "DLSS gear must ask for the detail page")
require("OpenSettingWindow(showDlss5Detail: true)" in panel or
        "OpenSettingWindow(showDlss5Detail: true);" in panel,
        "DLSS gear must use the direct settings route")

require("ShowDlss5Detail" in settings_page and "SettingsBrowsePages.VideoDlss5Group" in settings_page,
        "settings page must support direct DLSS 5 detail navigation")
require("ShowDlss5Detail" in settings_window, "settings window must expose direct DLSS 5 detail")
require("showDlss5Detail" in main_window, "main window must pass the direct detail request")

video_add = panel.index("pages.Add(new(lang.SettingsCategoryVideo")
audio_add = panel.index("pages.Add(new(lang.SettingsCategoryAudio")
sub_add = panel.index("pages.Add(new(lang.SettingsCategorySubtitles")
require(video_add < audio_add < sub_add, "video page must be first, then audio and subtitles")
require("if (_audioOnly)" in panel and "SettingsCategoryVideo" in panel,
        "video pages must be behind the audio-only branch")

require("lang.SectionVideoImage" in video, "video page needs a unified group caption")
require("PanelExpander(lang.MoreSettings" in video, "video page needs progressive disclosure")
require("lang.SettingsGroupAudioOutput" in audio, "audio page needs a unified group caption")
require("PanelExpander(lang.PanelEqualizer" in audio, "audio equalizer must be progressive")
require("lang.SettingsGroupSubtitleText" in subtitles, "subtitle page needs a unified group caption")
require("PanelExpander" in subtitles, "subtitle position must be progressive")
require("lang.SettingsCategoryPlayback" in music and "lang.PanelQuality" in music
        and "PanelEqualizer" in music + read(APP / "QuickControlPanel.Builders.cs"),
        "music pages must keep playback, quality and equalizer groups")

require("PanelGroupWithCard" in read(APP / "QuickControlPanel.Builders.cs"),
        "shared group/card builder missing")

print("OK: UI-07 quick panel shell, page order, progressive groups and DLSS 5 wiring")
