#!/usr/bin/env python3
"""Player P0c: transport icons are Windows system symbols, never bundled glyphs.

Supersedes the P0b check (which accidentally blessed the bundled Fluent icon
font for the queue button).  The contract covers:

* the live inline PlayerControl.xaml tree, including the primary play/pause
  pair, every AppBar button/toggle (hidden and visible), and the artwork
  fallback glyph;
* every VisualState Glyph setter (play mode, volume tiers, full-screen and
  full-window restore);
* runtime glyph writes and runtime-created transport buttons in PlayerControl
  partials, plus the PiP subtitle source that feeds the compact transport bar;
* the two dormant PlayerStyle ControlTemplates and their own overflow menus;
* all semantic code points against the real Segoe Fluent Icons and
  Segoe MDL2 Assets cmaps installed with Windows.

It deliberately does not bless or rewrite unrelated UI: bundled Fluent icons
remain valid in libraries, settings previews, the quick panel's internal tab
strip, and the PiP window's own top chrome.
"""

from __future__ import annotations

import hashlib
import logging
import os
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parent.parent
APP = ROOT / "src" / "mpvw-app"
PLAYBACK = APP / "Domains" / "Playback"
ACTIVE_PATH = PLAYBACK / "PlayerControl.xaml"
SKIN_PATHS = {
    "Center": PLAYBACK / "CenterPlayerControlStyle.xaml",
    "Compact": PLAYBACK / "CompactPlayerControlStyle.xaml",
}
PIP_PATH = PLAYBACK / "PiPWindow.xaml"
P = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"
X = "http://schemas.microsoft.com/winfx/2006/xaml"
NS = {"p": P, "x": X}
SYSTEM_RESOURCE = "{StaticResource SymbolThemeFontFamily}"
SYSTEM_FAMILIES = {SYSTEM_RESOURCE, "{ThemeResource SymbolThemeFontFamily}"}
TRANSPORT_SIZE = "{StaticResource MpvTransportIconSize}"


def transport_size(button: str) -> str:
    # Both Chrome glyphs reach the em square. Adjust ink, never the hit target.
    return "{StaticResource MpvWindowIconSize}" if button == "FullWindowButton" else TRANSPORT_SIZE

# Name -> (code point, spelling in Microsoft's Segoe Fluent Icons glyph table).
# Selection notes for non-identical matches are in the P0c ACCEPTANCE.md.
SYMBOLS: dict[str, tuple[int, str]] = {
    "PlaySolid": (0xF5B0, "PlaySolid"),
    "PauseBold": (0xF8AE, "PauseBold"),
    "Previous": (0xE892, "Previous"),
    "Next": (0xE893, "Next"),
    "SkipBack10": (0xED3C, "SkipBack10"),
    "FastForward": (0xEB9D, "FastForward"),
    "Shuffle": (0xE8B1, "Shuffle"),
    "RepeatAll": (0xE8EE, "RepeatAll"),
    "RepeatOne": (0xE8ED, "RepeatOne"),
    "RepeatOff": (0xF5E7, "RepeatOff"),
    "Replay": (0xEF3B, "Replay"),
    "Settings": (0xE713, "Settings"),
    "SpeedHigh": (0xEC4A, "SpeedHigh"),
    "Equalizer": (0xE9E9, "Equalizer"),
    "Stopwatch": (0xE916, "Stopwatch"),
    "Subtitles": (0xED1E, "Subtitles"),
    "SubtitlesAudio": (0xED1F, "SubtitlesAudio"),
    "ClosedCaptionsInternational": (0xF15F, "ClosedCaptionsInternational"),
    "BulletedList": (0xE8FD, "BulletedList"),
    "AspectRatio": (0xE799, "AspectRatio"),
    "Volume0": (0xE992, "Volume0"),
    "Volume1": (0xE993, "Volume1"),
    "Volume2": (0xE994, "Volume2"),
    "Volume3": (0xE995, "Volume3"),
    "Mute": (0xE74F, "Mute"),
    "FullScreen": (0xE740, "FullScreen"),
    "BackToWindow": (0xE73F, "BackToWindow"),
    "ChromeMaximize": (0xE922, "ChromeMaximize"),
    "ChromeRestore": (0xE923, "ChromeRestore"),
    "MiniContract2Mirrored": (0xEE49, "MiniContract2Mirrored"),
    "MiniExpand2Mirrored": (0xEE47, "MiniExpand2Mirrored"),
    "Audio": (0xE8D6, "Audio"),
    "Movies": (0xE8B2, "Movies"),
    "More": (0xE712, "More"),
}

SYSTEM_FONT_PATHS = {
    "Segoe Fluent Icons": Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts" / "SegoeIcons.ttf",
    "Segoe MDL2 Assets": Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts" / "segmdl2.ttf",
}

failures: list[str] = []


def fail(message: str) -> None:
    failures.append(message)


def require(condition: bool, message: str) -> bool:
    if not condition:
        fail(message)
    return bool(condition)


def local(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def xname(element: ET.Element) -> str:
    return element.get("{%s}Name" % X, "")


def glyph(symbol: str) -> str:
    return chr(SYMBOLS[symbol][0])


def want_glyph(actual: str | None, symbol: str, where: str) -> None:
    if actual is None:
        fail("%s has no Glyph (expected %s U+%04X)" % (where, symbol, SYMBOLS[symbol][0]))
    elif actual != glyph(symbol):
        got = "U+%04X" % ord(actual) if len(actual) == 1 else repr(actual)
        fail("%s is %s, expected %s U+%04X" % (where, got, symbol, SYMBOLS[symbol][0]))


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig").replace("\r\n", "\n")


def parse(path: Path) -> tuple[ET.Element, dict[ET.Element, ET.Element]]:
    root = ET.parse(path).getroot()
    parents = {child: parent for parent in root.iter() for child in parent}
    return root, parents


def named_ancestor(element: ET.Element, parents: dict[ET.Element, ET.Element]) -> str:
    parent = parents.get(element)
    while parent is not None:
        name = xname(parent)
        if name:
            return name
        parent = parents.get(parent)
    return "<unnamed>"


def check_icon_family(icon: ET.Element, where: str) -> None:
    family = icon.get("FontFamily")
    if family not in SYSTEM_FAMILIES:
        fail("%s FontFamily is %r, expected %s" % (where, family, SYSTEM_RESOURCE))


# --------------------------------------------------------------------------
# Real Windows fonts.  This checks coverage, not just that a PUA looks pretty.
# --------------------------------------------------------------------------
try:
    from fontTools.ttLib import TTFont
except Exception as error:  # pragma: no cover - dependency is present here
    print("FATAL: fontTools is required to verify Windows system cmaps: %s" % error)
    raise SystemExit(2)

logging.getLogger("fontTools").setLevel(logging.ERROR)
font_evidence: list[str] = []
for family, path in SYSTEM_FONT_PATHS.items():
    if not path.is_file():
        fail("required Windows symbol font missing: %s (%s)" % (family, path))
        continue
    try:
        with TTFont(path, lazy=True) as font:
            names = {font["name"].getDebugName(i) for i in (1, 4, 6, 16)}
            cmap = font.getBestCmap() or {}
    except Exception as error:
        fail("cannot open Windows symbol font %s: %s" % (path, error))
        continue
    if family not in names:
        fail("%s name table does not identify %s (got %r)" % (path, family, sorted(n for n in names if n)))
    missing = ["%s U+%04X" % (name, cp) for cp, name in SYMBOLS.values() if cp not in cmap]
    if missing:
        fail("%s cmap misses mapped symbols: %s" % (family, ", ".join(missing)))
    digest = hashlib.sha256(path.read_bytes()).hexdigest().upper()
    font_evidence.append("%s | %s | %d cmap entries | SHA-256 %s" %
                         (family, path, len(cmap), digest))

# --------------------------------------------------------------------------
# The live inline tree.
# --------------------------------------------------------------------------
HOSTS = {
    "PlayPauseButton": ("AppBarButton", "MpvTransportPlayButtonStyle", None),
    "PreviousTrackButton": ("AppBarButton", "AppBarButtonStyle", "Previous"),
    "NextTrackButton": ("AppBarButton", "AppBarButtonStyle", "Next"),
    "SkipBackwardButton": ("AppBarButton", "AppBarButtonStyle", "SkipBack10"),
    "SkipForwardButton": ("AppBarButton", "AppBarButtonStyle", "FastForward"),
    "ShuffleButton": ("AppBarButton", "AppBarButtonStyle", "Shuffle"),
    "RepeatButton": ("AppBarButton", "AppBarButtonStyle", "RepeatAll"),
    "AbLoopButton": ("AppBarButton", "AppBarButtonStyle", "Replay"),
    "ControlPanelButton": ("AppBarButton", "AppBarButtonStyle", "Settings"),
    "VolumeMuteButton": ("AppBarButton", "AppBarButtonStyle", "Volume2"),
    "PlaybackRateButton": ("AppBarButton", "AppBarButtonStyle", "SpeedHigh"),
    "EqualizerButton": ("AppBarButton", "AppBarButtonStyle", "Equalizer"),
    "DelayButton": ("AppBarButton", "AppBarButtonStyle", "Stopwatch"),
    "TrackSelectionButton": ("AppBarButton", "AppBarButtonStyle", "Subtitles"),
    "ZoomButton": ("AppBarButton", "AppBarButtonStyle", "AspectRatio"),
    "PiPButton": ("AppBarToggleButton", "AppBarToggleButtonStyle", "MiniContract2Mirrored"),
    "AudioMiniButton": ("AppBarToggleButton", "AppBarToggleButtonStyle", "Audio"),
    "MusicQueueButton": ("AppBarButton", "AppBarButtonStyle", "BulletedList"),
    "MusicLyricsButton": ("AppBarToggleButton", "AppBarToggleButtonStyle", "SubtitlesAudio"),
    "FullWindowButton": ("AppBarButton", "AppBarButtonStyle", "ChromeMaximize"),
    "FullScreenButton": ("AppBarButton", "AppBarButtonStyle", "FullScreen"),
    "MoreButton": ("AppBarButton", "AppBarButtonStyle", "More"),
}

ACTIVE_STATE_GLYPHS = {
    ("VolumeMuteStates", "MuteState", "AudioMuteSymbol.Glyph"): "Mute",
    ("VolumeMuteStates", "VolumeState0", "AudioMuteSymbol.Glyph"): "Volume0",
    ("VolumeMuteStates", "VolumeState1", "AudioMuteSymbol.Glyph"): "Volume1",
    ("VolumeMuteStates", "VolumeState2", "AudioMuteSymbol.Glyph"): "Volume2",
    ("FullScreenStates", "FullScreenState", "FullScreenSymbol.Glyph"): "BackToWindow",
    ("FullWindowStates", "FullWindowState", "FullWindowSymbol.Glyph"): "ChromeRestore",
    ("PlaybackModeStates", "ModeNoRepeat", "ShuffleSymbol.Glyph"): "RepeatOff",
    ("PlaybackModeStates", "ModeSequence", "ShuffleSymbol.Glyph"): "RepeatAll",
    ("PlaybackModeStates", "ModeRepeatOne", "ShuffleSymbol.Glyph"): "RepeatOne",
    ("PlaybackModeStates", "ModeShuffle", "ShuffleSymbol.Glyph"): "Shuffle",
}

try:
    active, active_parents = parse(ACTIVE_PATH)
except Exception as error:
    print("FATAL: cannot parse %s: %s" % (ACTIVE_PATH, error))
    raise SystemExit(2)

buttons: dict[str, ET.Element] = {}
for kind in ("AppBarButton", "AppBarToggleButton"):
    for button in active.findall(".//p:" + kind, NS):
        name = xname(button)
        if name in buttons:
            fail("duplicate AppBar host x:Name in active tree: " + repr(name))
        buttons[name] = button
        if name not in HOSTS:
            fail("unexpected new AppBar host %r: inspect and map its icon explicitly" % name)
            continue
        want_kind, want_style, _ = HOSTS[name]
        require(kind == want_kind, "%s changed control type from %s to %s" % (name, want_kind, kind))
        require(button.get("Style") == "{StaticResource %s}" % want_style,
                "%s no longer uses the expected %s" % (name, want_style))
        if name == "VolumeMuteButton":
            require(button.get("PointerWheelChanged") == "VolumeMuteButton_PointerWheelChanged",
                    "VolumeMuteButton lost its wheel handler")
for name in HOSTS:
    if name not in buttons:
        fail("expected live control-bar button missing: " + name)

# Primary key: same 56x56 AppBarButton and its circular gradient ring; only the
# two ink glyphs are Windows system FontIcons.
play = buttons.get("PlayPauseButton")
if play is not None:
    require(play.find("p:AppBarButton.Icon", NS) is None,
            "PlayPauseButton must keep its two-glyph Content pair rather than one AppBar Icon")
    play_icons = [el for el in play.iter() if local(el.tag) == "FontIcon"]
    names = [xname(el) for el in play_icons]
    require(len(play_icons) == 2 and set(names) == {"PlayGlyph", "PauseGlyph"},
            "PlayPauseButton must contain exactly the PlayGlyph and PauseGlyph FontIcons; got %r" % names)
    for icon in play_icons:
        who = "PlayPauseButton/" + (xname(icon) or "<unnamed>")
        want_glyph(icon.get("Glyph"), "PlaySolid" if xname(icon) == "PlayGlyph" else "PauseBold", who)
        check_icon_family(icon, who)
        require(icon.get("FontSize") == "24", who + " must keep the enlarged 24 DIP primary glyph")
    rings = [el for el in play.iter() if local(el.tag) == "Ellipse"]
    require(len(rings) == 1, "PlayPauseButton's one circular gradient ring must be preserved")
    if len(rings) == 1:
        ring = rings[0]
        require(ring.get("Stroke") == "{ThemeResource MpvTransportPlayRingBrush}",
                "PlayPauseButton ring no longer uses MpvTransportPlayRingBrush")
        require(ring.get("StrokeThickness") == "4", "PlayPauseButton ring stroke thickness changed")
        grid = active_parents.get(ring)
        require(grid is not None and local(grid.tag) == "Grid" and grid.get("Width") == "50" and grid.get("Height") == "50",
                "PlayPauseButton ring is no longer inside the 50x50 primary grid")

metrics = ET.parse(APP / "Styles" / "Styles.xaml").getroot()
for key, size in (("MpvWindowIconSize", "17"), ("MpvTransportIconSize", "20")):
    token = metrics.find(".//*[@x:Key='%s']" % key, NS)
    require(token is not None and token.text == size, key + " changed optical size")

# Every other icon slot (hidden/visible and compact/audio variants included)
# must be one system FontIcon on the shared transport metrics.
slot_icons: list[ET.Element] = []
for name, button in buttons.items():
    if name == "PlayPauseButton" or name not in HOSTS:
        continue
    kind = HOSTS[name][0]
    symbol = HOSTS[name][2]
    slot = button.find("p:%s.Icon" % kind, NS)
    if slot is None:
        fail("%s has no %s.Icon slot" % (name, kind))
        continue
    children = list(slot)
    if len(children) != 1:
        fail("%s Icon slot must contain exactly one element; got %d" % (name, len(children)))
        continue
    icon = children[0]
    slot_icons.append(icon)
    if local(icon.tag) != "FontIcon":
        fail("%s uses %s, not a system FontIcon" % (name, local(icon.tag)))
        continue
    who = name + ".Icon"
    check_icon_family(icon, who)
    require(icon.get("FontSize") == TRANSPORT_SIZE, who + " changed transport glyph size")
    if name == "FullWindowButton":
        scale = icon.find("p:FontIcon.RenderTransform/p:ScaleTransform", NS)
        require(icon.get("RenderTransformOrigin") == "0.5,0.5" and scale is not None and
                scale.get("ScaleX") == scale.get("ScaleY") == "0.85", "Chrome optical scale or center changed")
    want_glyph(icon.get("Glyph"), symbol, who)
    if name == "MusicQueueButton":
        require(xname(icon) == "MusicQueueIcon", "MusicQueueButton lost x:Name MusicQueueIcon")
        require(button.get("Click") == "OnMusicQueueClick", "MusicQueueButton lost its real click handler")

# Artwork fallback inside the playing-peek button: not a transport action glyph,
# but it is the only other FontIcon in the live tree and must use the system face.
peek_icons = [el for el in active.iter() if xname(el) == "PlayingPeekFallbackIcon"]
require(len(peek_icons) == 1 and local(peek_icons[0].tag) == "FontIcon",
        "PlayingPeekFallbackIcon must remain one FontIcon")
if len(peek_icons) == 1:
    icon = peek_icons[0]
    check_icon_family(icon, "PlayingPeekFallbackIcon")
    require(icon.get("FontSize") == TRANSPORT_SIZE, "PlayingPeekFallbackIcon changed transport size")
    require(not icon.get("Glyph"), "PlayingPeekFallbackIcon is set at runtime; an extra static Glyph is unexpected")
    chain = []
    parent = active_parents.get(icon)
    while parent is not None:
        chain.append(xname(parent))
        parent = active_parents.get(parent)
    require("PlayingPeekButton" in chain, "PlayingPeekFallbackIcon is no longer inside PlayingPeekButton")

all_fonticons = [el for el in active.iter() if local(el.tag) == "FontIcon"]
all_pathicons = [el for el in active.iter() if local(el.tag) == "PathIcon"]
all_symbolicons = [el for el in active.iter() if local(el.tag) == "SymbolIcon"]
require(len(all_pathicons) == 0, "active PlayerControl.xaml still contains %d PathIcon(s)" % len(all_pathicons))
require(len(all_symbolicons) == 0, "active PlayerControl.xaml should use explicit system FontIcons; found SymbolIcon")
require(len(all_fonticons) == 24, "active tree must contain exactly 24 system FontIcons (2 primary + 21 slots + 1 peek); got %d" % len(all_fonticons))
for forbidden in ("BitmapIcon", "ImageIcon", "AnimatedIcon", "Path", "Polygon", "Polyline", "Line", "Rectangle"):
    found = [el for el in active.iter() if local(el.tag) == forbidden]
    require(len(found) == 0, "active PlayerControl.xaml contains hand-drawn/forbidden icon element <%s>" % forbidden)
ellipses = [el for el in active.iter() if local(el.tag) == "Ellipse"]
require(len(ellipses) == 1, "active tree should have only the preserved primary ring Ellipse; got %d" % len(ellipses))

# Styles of the primary button survived the glyph swap.
styles = {el.get("{%s}Key" % X, ""): el for el in active.findall(".//p:Style", NS)
          if el.get("{%s}Key" % X, "")}
for key, width, height, parent in (
    ("MpvTransportPlayButtonStyle", "56", "56", "AppBarButtonStyle"),
    ("AppBarButtonStyle", "44", "44", "DefaultAppBarButtonStyle"),
):
    style = styles.get(key)
    if style is None:
        fail("active style missing: " + key)
        continue
    require(style.get("BasedOn") == "{StaticResource %s}" % parent, key + " BasedOn changed")
    setters = {s.get("Property"): s.get("Value") for s in style.findall("p:Setter", NS)}
    require(setters.get("Width") == width and setters.get("Height") == height and setters.get("CornerRadius") == "{StaticResource ControlCornerRadius}",
            "%s dimensions/corner radius changed" % key)

# Glyph writes inside VisualStates: exhaustive and value-checked.
actual_state_glyphs: dict[tuple[str, str, str], str] = {}
for group in active.findall(".//p:VisualStateGroup", NS):
    group_name = xname(group)
    for state in group.findall("p:VisualState", NS):
        state_name = xname(state)
        for setter in state.findall("p:VisualState.Setters/p:Setter", NS):
            target = setter.get("Target") or ""
            if target.endswith(".Glyph"):
                actual_state_glyphs[(group_name, state_name, target)] = setter.get("Value") or ""
wanted_state_glyphs = {key: glyph(symbol) for key, symbol in ACTIVE_STATE_GLYPHS.items()}
if actual_state_glyphs != wanted_state_glyphs:
    for key in sorted(actual_state_glyphs.keys() - wanted_state_glyphs.keys()):
        fail("unexpected runtime glyph setter %r = %r" % (key, actual_state_glyphs[key]))
    for key in sorted(wanted_state_glyphs.keys() - actual_state_glyphs.keys()):
        fail("runtime glyph setter missing: %r" % (key,))
    for key in sorted(actual_state_glyphs.keys() & wanted_state_glyphs.keys()):
        if actual_state_glyphs[key] != wanted_state_glyphs[key]:
            fail("runtime glyph setter %r is U+%04X, expected U+%04X" % (key, ord(actual_state_glyphs[key]), ord(wanted_state_glyphs[key])))

for group in active.findall(".//p:VisualStateGroup", NS):
    if xname(group) != "PlayPauseStates":
        continue
    for state in group.findall("p:VisualState", NS):
        if xname(state) != "PauseState":
            continue
        played = {(s.get("Target") or ""): (s.get("Value") or "") for s in state.findall("p:VisualState.Setters/p:Setter", NS)}
        require(played == {"PlayGlyph.Visibility": "Collapsed", "PauseGlyph.Visibility": "Visible"},
                "PauseState no longer swaps PlayGlyph/PauseGlyph visibility as before")

# --------------------------------------------------------------------------
# Runtime code: no bundled fonts / geometry / custom icon construction in
# PlayerControl partials, and every system glyph literal is pinned.
# --------------------------------------------------------------------------
runtime_files = sorted(PLAYBACK.glob("PlayerControl*.cs"))
require(len(runtime_files) >= 8, "runtime partial scan unexpectedly short (%d)" % len(runtime_files))
runtime_text: dict[str, str] = {}
for path in runtime_files:
    text = read(path)
    runtime_text[path.name] = text
    for pattern, why in (
        (r"\bMpvIconFontFamily\b", "bundled MpvIconFontFamily"),
        (r"\bFluentSystemIconsUri\b|FluentSystemIcons-Regular", "bundled FluentSystemIconsUri"),
        (r"\bFluentIcons\s*\.", "FluentIcons geometry"),
        (r"\bnew\s+PathIcon\b|\bnew\s+SymbolIcon\b|\bnew\s+BitmapIcon\b|\bnew\s+AnimatedIcon\b", "non-system/constructed icon"),
        (r"\bStreamGeometry\b|\bGeometry\s*\(", "hand-built geometry"),
    ):
        if re.search(pattern, text):
            fail("%s still uses forbidden %s" % (path.name, why))

cs = runtime_text.get("PlayerControl.ControlBar.cs", "")
csx = runtime_text.get("PlayerControl.xaml.cs", "")
m = re.search(r'PiPSymbol\.Glyph\s*=\s*AppContext\.AppSetting\.WindowPiP\s*\?\s*"\\u([0-9A-Fa-f]{4})"\s*:\s*"\\u([0-9A-Fa-f]{4})"\s*;', cs)
if not m:
    fail("UpdatePiPButton's system-glyph toggle not found (expected WindowPiP ? EE47 : EE49)")
else:
    require(m.group(1).upper() == "EE47" and m.group(2).upper() == "EE49",
            "UpdatePiPButton maps active->U+%s / inactive->U+%s, expected active MiniExpand2Mirrored EE47 / inactive MiniContract2Mirrored EE49" % m.groups())
m = re.search(r'PlayingPeekFallbackIcon\.Glyph\s*=\s*isMusic\s*\?\s*"\\u([0-9A-Fa-f]{4})"\s*:\s*"\\u([0-9A-Fa-f]{4})"\s*;', csx)
if not m:
    fail("PlayingPeekFallbackIcon runtime system-glyph assignment not found")
else:
    require(m.group(1).upper() == "E8D6" and m.group(2).upper() == "E8B2",
            "PlayingPeekFallbackIcon maps music->U+%s / video->U+%s; expected Audio E8D6 / Movies E8B2" % m.groups())

constructors = re.findall(r'new\s+FontIcon\s*\{(?P<body>.*?)\}\s*;', cs + "\n" + csx, re.S)
require(len(constructors) == 1, "expected exactly one runtime-created FontIcon (PiP subtitle transport item); found %d" % len(constructors))
if len(constructors) == 1:
    body = constructors[0]
    require(re.search(r'FontFamily\s*=\s*new\s+FontFamily\(\s*IconFonts\.SegoeFluentIcons\s*\)', body) is not None,
            "runtime-created PiP subtitle FontIcon must use new FontFamily(IconFonts.SegoeFluentIcons)")
    codes = [x.upper() for x in re.findall(r'\\u([0-9A-Fa-f]{4})', body)]
    require(codes == ["F15F"], "runtime-created PiP subtitle FontIcon fallback literals are %r, expected only F15F" % codes)
    require("icon?.Glyph" in body, "runtime-created PiP subtitle FontIcon must still read the source's system Glyph")
    require(re.search(r'FontSize\s*=\s*19\b', body) is not None, "runtime-created PiP subtitle FontIcon changed its 19 DIP size")

# The source element is collapsed in PiPWindow, but it supplies the value and
# checked state of the button built into the compact transport bar.
try:
    pip_root, pip_parents = parse(PIP_PATH)
except Exception as error:
    fail("cannot parse PiPWindow.xaml: %s" % error)
    pip_root = None
if pip_root is not None:
    toggles = [el for el in pip_root.iter() if xname(el) == "PiPSubtitleToggle"]
    require(len(toggles) == 1, "PiPSubtitleToggle source not found exactly once")
    if len(toggles) == 1:
        toggle = toggles[0]
        require(toggle.get("Visibility") == "Collapsed", "PiPSubtitleToggle is meant to remain the collapsed source authority")
        icons = [el for el in toggle.iter() if local(el.tag) in ("FontIcon", "PathIcon", "SymbolIcon")]
        require(len(icons) == 1 and local(icons[0].tag) == "FontIcon", "PiPSubtitleToggle source must contain one FontIcon")
        if len(icons) == 1 and local(icons[0].tag) == "FontIcon":
            check_icon_family(icons[0], "PiPWindow/PiPSubtitleToggle")
            want_glyph(icons[0].get("Glyph"), "ClosedCaptionsInternational", "PiPWindow/PiPSubtitleToggle")
            require(icons[0].get("FontSize") == "16", "PiPSubtitleToggle source FontSize 16 changed")

# State names must still be reached from runtime.  These assertions guard
# against deleting the wiring while swapping a glyph.
for state in ("PlayState", "PauseState", "MuteState", "VolumeState0", "VolumeState1", "VolumeState2", "FullScreenState", "FullWindowState", "ModeShuffle", "ModeSequence", "ModeRepeatOne", "ModeNoRepeat"):
    require('"%s"' % state in csx, "runtime state dispatch string missing: " + state)

# --------------------------------------------------------------------------
# Both legacy PlayerStyle templates and their own overflow-menu glyphs.
# They are dormant in the live tree (UserControl keeps its inline content),
# but a bottom-bar template containing PathIcons or bundled PUA is still a
# contract hole, so every glyph is mapped explicitly too.
# --------------------------------------------------------------------------
SKIN_GLYPH_BY_HOST = {
    "Center": {
        "VolumeMuteButton": "Volume3", "ShuffleButton": "Shuffle", "PreviousTrackButton": "Previous", "SkipBackwardButton": "SkipBack10",
        "SkipForwardButton": "FastForward", "NextTrackButton": "Next", "RepeatButton": "RepeatAll",
        "PlaybackRateButton": "SpeedHigh", "TrackSelectionButton": "Subtitles", "ZoomButton": "AspectRatio",
        "FullWindowButton": "ChromeMaximize", "FullScreenButton": "FullScreen", "MoreButton": "More",
        "MoreSkipBackward": "SkipBack10", "MoreSkipForward": "FastForward", "MoreShuffle": "Shuffle",
        "MoreRepeat": "RepeatAll", "MorePlaybackRate": "SpeedHigh", "MorePreviousTrack": "Previous",
        "MoreNextTrack": "Next", "MoreZoom": "AspectRatio", "MoreFullWindow": "ChromeMaximize",
        "MoreFullScreen": "FullScreen",
    },
    "Compact": {
        "PreviousTrackButton": "Previous", "NextTrackButton": "Next", "VolumeMuteButton": "Volume3",
        "FullWindowButton": "ChromeMaximize", "FullScreenButton": "FullScreen", "MoreButton": "More",
        "MoreSkipBackward": "SkipBack10", "MoreSkipForward": "FastForward", "MoreShuffle": "Shuffle",
        "MoreRepeat": "RepeatAll", "MorePlaybackRate": "SpeedHigh", "MoreZoom": "AspectRatio",
        "MorePreviousTrack": "Previous", "MoreNextTrack": "Next", "MoreFullWindow": "ChromeMaximize",
        "MoreFullScreen": "FullScreen",
    },
}
SKIN_PLAY_GLYPHS = {"PlayGlyph": "PlaySolid", "PauseGlyph": "PauseBold"}
SKIN_STATE_GLYPHS = {
    "Center": {
        ("VolumeMuteStates", "MuteState", "AudioMuteSymbol"): "Mute",
        ("VolumeMuteStates", "VolumeState0", "AudioMuteSymbol"): "Volume0",
        ("VolumeMuteStates", "VolumeState1", "AudioMuteSymbol"): "Volume1",
        ("VolumeMuteStates", "VolumeState2", "AudioMuteSymbol"): "Volume2",
        ("VolumeMuteStates", "VolumeState3", "AudioMuteSymbol"): "Volume3",
        ("FullScreenStates", "FullScreenState", "FullScreenSymbol"): "BackToWindow",
        ("FullScreenStates", "FullScreenState", "MoreFullScreenIcon"): "BackToWindow",
        ("FullWindowStates", "FullWindowState", "FullWindowSymbol"): "ChromeRestore",
        ("FullWindowStates", "FullWindowState", "MoreFullWindowIcon"): "ChromeRestore",
        ("RepeatStates", "RepeatNoneState", "RepeatSymbol"): "RepeatOff",
        ("RepeatStates", "RepeatNoneState", "MoreRepeatIcon"): "RepeatOff",
        ("RepeatStates", "RepeatOneState", "RepeatSymbol"): "RepeatOne",
        ("RepeatStates", "RepeatOneState", "MoreRepeatIcon"): "RepeatOne",
    },
    "Compact": {
        ("VolumeMuteStates", "MuteState", "AudioMuteSymbol"): "Mute",
        ("VolumeMuteStates", "VolumeState0", "AudioMuteSymbol"): "Volume0",
        ("VolumeMuteStates", "VolumeState1", "AudioMuteSymbol"): "Volume1",
        ("VolumeMuteStates", "VolumeState2", "AudioMuteSymbol"): "Volume2",
        ("VolumeMuteStates", "VolumeState3", "AudioMuteSymbol"): "Volume3",
        ("FullScreenStates", "FullScreenState", "FullScreenSymbol"): "BackToWindow",
        ("FullScreenStates", "FullScreenState", "MoreFullScreenIcon"): "BackToWindow",
        ("FullWindowStates", "FullWindowState", "FullWindowSymbol"): "ChromeRestore",
        ("FullWindowStates", "FullWindowState", "MoreFullWindowIcon"): "ChromeRestore",
        ("RepeatStates", "RepeatNoneState", "MoreRepeatIcon"): "RepeatOff",
        ("RepeatStates", "RepeatOneState", "MoreRepeatIcon"): "RepeatOne",
    },
}
skin_counts = {"Center": 25, "Compact": 18}

for skin, expected_hosts in SKIN_GLYPH_BY_HOST.items():
    path = SKIN_PATHS[skin]
    try:
        root, parents = parse(path)
    except Exception as error:
        fail("cannot parse %s: %s" % (path.name, error))
        continue
    for tag in ("PathIcon", "SymbolIcon", "BitmapIcon", "ImageIcon", "AnimatedIcon", "Path", "Polygon", "Polyline", "Line", "Rectangle"):
        found = [el for el in root.iter() if local(el.tag) == tag]
        require(len(found) == 0, "%s still contains %d hand-drawn/forbidden <%s>" % (path.name, len(found), tag))
    rings = [el for el in root.iter() if local(el.tag) == "Ellipse"]
    require(len(rings) == 1, "%s should preserve exactly its one primary ring Ellipse" % path.name)
    icons = [el for el in root.iter() if local(el.tag) == "FontIcon"]
    require(len(icons) == skin_counts[skin], "%s expected %d mapped FontIcons; found %d" % (path.name, skin_counts[skin], len(icons)))
    seen: dict[str, int] = {}
    for icon in icons:
        own = xname(icon)
        host = own if own in ("PlayGlyph", "PauseGlyph") else named_ancestor(icon, parents)
        check_icon_family(icon, "%s/%s" % (path.name, host))
        if own in SKIN_PLAY_GLYPHS:
            want = SKIN_PLAY_GLYPHS[own]
            want_glyph(icon.get("Glyph"), want, "%s/%s" % (path.name, own))
            require(icon.get("FontSize") == "24", "%s/%s must use the 24 DIP primary glyph size" % (path.name, own))
        elif host in expected_hosts:
            want_glyph(icon.get("Glyph"), expected_hosts[host], "%s/%s" % (path.name, host))
            if host in ("AudioMuteSymbol",) or icon.get("FontFamily") is not None:
                # Main/button glyphs use the shared transport size; overflow
                # menu entries keep the framework menu-icon size.
                if host not in ("MoreButton",) and not host.startswith("More"):
                    require(icon.get("FontSize") == transport_size(host), "%s/%s changed transport glyph size" % (path.name, host))
            seen[host] = seen.get(host, 0) + 1
        else:
            fail("%s has an unmapped FontIcon under %r (own name %r)" % (path.name, host, own))
    wanted_hosts = dict(expected_hosts)
    # PlayPauseButton is a two-glyph pair; its parent (unlike the glyph names
    # above) is not a key in expected_hosts because own names classify it.
    for host in sorted(set(seen) | set(wanted_hosts)):
        if seen.get(host, 0) != (1 if host in wanted_hosts else seen.get(host, 0)):
            fail("%s icon count for host %s is %d, expected 1 mapped glyph %s" %
                 (path.name, host, seen.get(host, 0), wanted_hosts.get(host, "<none>")))
    actual_states: dict[tuple[str, str, str], str] = {}
    for group in root.findall(".//p:VisualStateGroup", NS):
        group_name = xname(group)
        for state in group.findall("p:VisualState", NS):
            state_name = xname(state)
            for setter in state.findall("p:VisualState.Setters/p:Setter", NS):
                target = setter.get("Target") or ""
                if target.endswith(".Glyph"):
                    actual_states[(group_name, state_name, target[:-6])] = setter.get("Value") or ""
    wanted_states = {key: glyph(symbol) for key, symbol in SKIN_STATE_GLYPHS[skin].items()}
    if actual_states != wanted_states:
        for key in sorted(actual_states.keys() - wanted_states.keys()):
            fail("%s unexpected state glyph setter %r -> U+%04X" % (path.name, key, ord(actual_states[key])))
        for key in sorted(wanted_states.keys() - actual_states.keys()):
            fail("%s state glyph setter missing: %r" % (path.name, key))
        for key in sorted(actual_states.keys() & wanted_states.keys()):
            if actual_states[key] != wanted_states[key]:
                fail("%s state %r -> U+%04X, expected U+%04X" % (path.name, key, ord(actual_states[key]), ord(wanted_states[key])))

# --------------------------------------------------------------------------
print("System fonts:")
for line in font_evidence:
    print("  " + line)
print("Mapped system symbols: %d semantics, all checked against both Windows font cmaps" % len(SYMBOLS))
print("Live PlayerControl.xaml: %d AppBar hosts, %d system FontIcons, 0 PathIcon/SymbolIcon; primary ring 1" % (len(buttons), len(all_fonticons)))
print("Runtime: UpdatePiPButton, PlayingPeekFallbackIcon and the runtime-created PiP subtitle FontIcon pinned to system faces/codes")
for skin, path in SKIN_PATHS.items():
    print("Legacy %s skin: %d mapped FontIcons, 0 PathIcon; overflow-menu glyphs included" % (path.name, skin_counts[skin]))
if failures:
    for item in failures:
        print("FAIL: " + item)
    print("RESULT: FAIL (%d finding%s)" % (len(failures), "" if len(failures) == 1 else "s"))
    raise SystemExit(1)
print("RESULT: PASS - P0c system icon contract (P0b bundled-font blessing removed)")
raise SystemExit(0)
