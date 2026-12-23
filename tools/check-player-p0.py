#!/usr/bin/env python3
"""Static contract for the Player bottom-bar P0 implementation.

The conf suite links ControlBarAdaptiveLayout.cs and exercises the pure width
solver. WinUI command wiring cannot run in that net10 test host, so this checker
ties the menu table to the real switch, verifies the scope guard, and checks the
timeline/theme resources that XAML compilation alone would not keep aligned.
"""

from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parent.parent
APP = ROOT / "src" / "mpvw-app"
ADAPTIVE = APP / "Domains" / "Playback" / "ControlBarAdaptiveLayout.cs"
CONTROL_BAR = APP / "Domains" / "Playback" / "PlayerControl.ControlBar.cs"
CONTROL_XAML = APP / "Domains" / "Playback" / "PlayerControl.xaml"
STYLES = APP / "Styles" / "Styles.xaml"
PLAYBACK = APP / "Domains" / "Playback"


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def fail(message: str) -> None:
    print("FAIL: " + message)
    raise SystemExit(1)


adaptive = read(ADAPTIVE)
control_bar = read(CONTROL_BAR)
xaml = read(CONTROL_XAML)

# Scope guard: the P0 resolver must never take over PiP, audio-mini, or music.
guard = re.search(r"private bool IsVideoP0Layout\s*=>\s*([^;]+);", control_bar)
if not guard:
    fail("IsVideoP0Layout guard is missing")
for token in ("_compactMode", "_isPiPHost", "_isAudioMiniHost", "_audioOnly"):
    if token not in guard.group(1):
        fail("IsVideoP0Layout no longer excludes " + token)

if "ControlBarAdaptiveLayout.ResolveVideo(" not in control_bar:
    fail("ApplyVideoControlBarLayout does not call the tested resolver")
if "PrimaryCommands" not in control_bar or "SlotIds(" not in control_bar:
    fail("the resolver is not fed the live CommandBar order")
if re.search(r"videoTools\s*=\s*videoP0\s*\?\s*\[([^\]]+)\]", control_bar, re.S) is None:
    fail("videoTools catalogue is missing")
tools_match = re.search(r"videoTools\s*=\s*videoP0\s*\?\s*\[([^\]]+)\]", control_bar, re.S)
for tool in ("PlaybackRateButton", "EqualizerButton", "DelayButton", "AbLoopButton"):
    if tool not in tools_match.group(1):
        fail(tool + " is not retained in the video P0 command pipeline")
if control_bar.count(".. orderedRightMovable, .. videoTools, MoreButton") < 2:
    fail("modernx and classic video paths must both append tools then More")
for tool in ("rate", "equalizer", "delay", "ab-loop"):
    if ('"%s"' % tool) not in re.search(r"VideoMoreFirstIds\s*=\s*\[(.*?)\];", adaptive, re.S).group(1):
        fail("progressive disclosure catalogue missing " + tool)
if "exposeAllVideoTools" in control_bar:
    fail("production PlayerControl must not enable the dense geometry-stress mode")
if 'visible.Remove("skip-back")' not in adaptive or 'visible.Remove("skip-forward")' not in adaptive:
    fail("centred secondary seek buttons must be demoted as a symmetric pair")
if "ApplyCommandBarColumnGeometry(layout, videoP0)" not in control_bar:
    fail("column geometry is not selected from the live layout")
if "GridLength.Auto" not in control_bar or "GridUnitType.Star" not in control_bar:
    fail("classic/modernx column geometry is missing")
if re.search(r"if \(IsVideoP0Layout\)\s*\{\s*_currentSegment\s*=\s*\(int\)TierForWidth\(w\);\s*ApplyVideoControlBarLayout\(w\);\s*return;\s*\}", control_bar, re.S) is None:
    fail("resize does not recompute video P0 within the same legacy tier")

# Menu table and switch must cover exactly the same ids, with no live duplicates.
entries_block = re.search(r"OverflowEntries\s*=\s*\[(.*?)\];", adaptive, re.S)
if not entries_block:
    fail("OverflowEntries table not found")
entries = re.findall(r'\(\s*"([^"]+)"\s*,\s*(true|false)\s*\)', entries_block.group(1))
if len(entries) < 17:
    fail("OverflowEntries parse unexpectedly short: %d" % len(entries))
table = dict(entries)
if len(table) != len(entries):
    fail("duplicate id in OverflowEntries")
for required in ("panel", "tracks", "pip", "fullscreen", "equalizer", "delay", "ab-loop", "music-queue"):
    if required not in table:
        fail("More table lost " + required)
for movable in ("tracks", "random", "panel", "aspect", "pip", "fullwindow", "fullscreen"):
    if table.get(movable) != "true":
        fail("user-hideable " + movable + " must not be re-offered by More")

switch_start = control_bar.index("OverflowUiFor(string id) =>")
switch_end = control_bar.index("};", switch_start) + 2
switch = control_bar[switch_start:switch_end]
case_ids = []
for literal in re.findall(r'^\s*"([^"]+)"\s*=>', switch, re.M):
    case_ids.append(literal)
for constant in re.findall(r"^\s*ControlBarButtonPolicy\.MusicLyricsId\s*=>", switch, re.M):
    case_ids.append("music-lyrics")
if len(case_ids) != len(set(case_ids)):
    fail("duplicate OverflowUiFor case")
if set(case_ids) != set(table):
    fail("OverflowUiFor keys != OverflowEntries: missing=%s extra=%s" %
         (sorted(set(table) - set(case_ids)), sorted(set(case_ids) - set(table))))

required_wiring = {
    "skip-back": "Backward",
    "skip-forward": "Forward",
    "random": "OnPlaybackModeClick",
    "rate": "BuildPlaybackRateSubmenu",
    "aspect": "BuildZoomSubmenu",
    "previous": "PreviousTrackButton_Click",
    "next": "NextTrackButton_Click",
    "fullwindow": "ToggleFullWindow",
    "tracks": "OpenTrackSelectorFromMore",
    "panel": "ControlPanelButton_Click",
    "pip": "OnPiPClick",
    "fullscreen": "ToggleFullScreen",
    "equalizer": "ShowEqualizerFlyoutFromMore",
    "delay": "ShowDelayFlyoutFromMore",
    "ab-loop": "ToggleAbLoopFromMore",
    "music-queue": "OnMusicQueueClick",
    "music-lyrics": "ToggleMusicLyricsFromMenu",
}
all_playback = "\n".join(read(p) for p in sorted(PLAYBACK.glob("PlayerControl*.cs")))
control_code = read(PLAYBACK / "PlayerControl.xaml.cs")
for retained in (
    "ProgressSlider.PointerPressed += ProgressSlider_PointerPressed;",
    "ProgressSlider.PointerReleased += ProgressSlider_PointerReleased;",
    "ProgressSlider.Tapped += ProgressSlider_Tapped;",
    "ProgressSlider.PointerMoved += ProgressSlider_PointerMoved;",
    "_showRemainingTime = !_showRemainingTime;",
):
    if retained not in control_code:
        fail("existing progress/time interaction was dropped: " + retained)
for menu_id, action in required_wiring.items():
    row = next((line for line in switch.splitlines()
                if re.match(r'\s*(?:"%s"|ControlBarButtonPolicy\.MusicLyricsId)\s*=>' % re.escape(menu_id), line)), None)
    if row is None and menu_id == "music-lyrics":
        row = next((line for line in switch.splitlines() if "ControlBarButtonPolicy.MusicLyricsId" in line), None)
    if row is None or action not in row or re.search(r",\s*null\s*,\s*null\s*\)", row):
        fail("%s is not wired to %s in OverflowUiFor" % (menu_id, action))
    if re.search(r"\b%s\s*\(" % re.escape(action), all_playback) is None:
        fail("overflow action %s has no PlayerControl handler" % action)
if "videoPlan.OverflowIds" not in control_bar or "OffersInOverflow(id, userHidden)" not in control_bar:
    fail("MoreFlyout_Opening does not consume the resolved overflow ids")
if "_trackSelectorAnchor ?? TrackSelectionButton" not in all_playback:
    fail("track popup from More is not anchored to MoreButton")
if "EqualizerFlyout.ShowAt(MoreButton)" not in control_bar or "DelayFlyout.ShowAt(MoreButton)" not in control_bar:
    fail("tool flyouts are not shown at the visible More button")

# Timeline structure and keyboard time toggle.
if xaml.count('Typography.NumeralAlignment="Tabular"') < 2:
    fail("both time labels must use tabular numerals")
if 'x:Name="TimeRemainingButton"' not in xaml or 'Click="TimeRemainingElement_Click"' not in xaml:
    fail("the remaining-time toggle is not a Button with a Click handler")
if "PointerPressed=\"TimeRemainingElement_PointerPressed\"" in xaml:
    fail("the pointer-only time toggle is still present")
if "void TimeRemainingElement_Click" not in read(PLAYBACK / "PlayerControl.xaml.cs"):
    fail("TimeRemainingElement_Click handler is missing")
for key in ("TimeElapsedElement", "TimeRemainingElement"):
    marker = 'x:Name="%s"' % key
    if marker not in xaml:
        fail("missing timeline label " + key)
time_style = re.search(r'<Style\s+x:Key="MpvTransportTimeButtonStyle".*?</Style>', xaml, re.S)
if not time_style or not re.search(r'Property="Width"\s+Value="64"', time_style.group(0)):
    fail("remaining-time button must be a fixed 64 DIP hit target")
elapsed = re.search(r'<TextBlock\s+x:Name="TimeElapsedElement".*?/>', xaml, re.S)
if not elapsed or not re.search(r'\sWidth="64"', elapsed.group(0)):
    fail("elapsed time must share the 64 DIP column width")

positions = [xaml.index('x:Name="%s"' % name) for name in
             ("ProgressSlider", "ChapterMarksCanvas", "BufferingProgressBar", "AbLoopMarksCanvas")]
if positions != sorted(positions):
    fail("timeline layers must be Slider -> chapters -> buffer -> AB markers")
for obsolete in ('Background="#FFFF8C00"', 'Background="#FF00BFFF"'):
    if obsolete in xaml:
        fail("hard-coded AB marker colour survived: " + obsolete)
if 'Style="{StaticResource MpvTransportProgressSliderStyle}"' not in xaml:
    fail("progress slider is not using the themed style")

# Theme resources: all six P0 brushes must exist in each explicit dictionary.
required_brushes = {
    "MpvTransportTrackBrush", "MpvTransportProgressBrush", "MpvTransportBufferBrush",
    "MpvAbLoopMarkABrush", "MpvAbLoopMarkBBrush", "MpvAbLoopMarkTextBrush",
}
for key in required_brushes:
    if ("{ThemeResource %s}" % key) not in xaml:
        fail("PlayerControl.xaml does not consume " + key)

xroot = ET.fromstring(read(STYLES))
xns = "http://schemas.microsoft.com/winfx/2006/xaml"
themes = xroot.find(".//{http://schemas.microsoft.com/winfx/2006/xaml/presentation}ResourceDictionary.ThemeDictionaries")
if themes is None:
    fail("Styles.xaml ThemeDictionaries not found")
found = {}
for dictionary in list(themes):
    theme_name = dictionary.get("{%s}Key" % xns)
    keys = {el.get("{%s}Key" % xns) for el in list(dictionary)}
    found[theme_name] = keys
for theme_name in ("Light", "Dark", "HighContrast"):
    missing = required_brushes - found.get(theme_name, set())
    if missing:
        fail("%s theme dictionary missing %s" % (theme_name, ", ".join(sorted(missing))))

if 'x:Key="MpvTransportProgressSliderStyle"' not in xaml or 'BasedOn="{StaticResource DefaultSliderStyle}"' not in xaml:
    fail("progress slider style must keep the platform template (focus/keyboard semantics)")

print("OK: player P0 scope guard, live order resolver, More wiring, timeline order, tabular times and 3-theme resources")
