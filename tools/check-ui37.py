#!/usr/bin/env python3
"""UI-37 A06: one screenshot executor, real mpv result, unified settings."""
from __future__ import annotations

from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent.parent
APP = ROOT / "src" / "mpvw-app"
NATIVE = ROOT / "src" / "mpvw-native"
problems: list[str] = []


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig") if path.exists() else ""


def need(text: str, token: str, where: str) -> None:
    if token not in text:
        problems.append(f"{where}: missing {token!r}")


playlist = read(APP / "Domains/Playback/MpvPlayerPage_PlaylistPanel.cs")
screens = read(APP / "Domains/Playback/MpvPlayerPage_Screenshots.cs")
menubar = read(APP / "Domains/Playback/MpvPlayerPage_MenuBar.cs")
contract = read(APP / "Domains/Playback/ScreenshotCaptureContract.cs")
defaults = read(APP / "Domains/SettingsModel/ScreenshotDefaults.cs")
mpv_settings = read(APP / "Domains/MpvConf/MpvSettings.cs")
overrides = read(APP / "Domains/MpvConf/MpvConfOverrides.cs")
managed = read(APP / "Domains/MpvConf/ManagedMpvConfig.cs")
shell = read(APP / "Domains/Settings/Shell/SettingsShellDesigns.cs")
generator = read(ROOT / "tools/gen-schema-options.py")
idl = read(NATIVE / "MpvPlayer.idl")
native_h = read(NATIVE / "MpvPlayer.h")
native_cpp = read(NATIVE / "MpvPlayer.cpp")
settings_design = read(APP / "Domains/SettingsModel/AppSettings.Screenshot.cs")
app_settings = read(APP / "Domains/SettingsModel/AppSettings.cs")

# One app-side executor owns all entries; the old forced-PNG temp-file path is gone.
for forbidden in (
    'screenshot-to-file', 'SaveScreenshotAsync', 'BitmapDecoder.PngDecoderId',
    'File.Move(temp, path)', 'DateTime.Now:yyyyMMdd-HHmmss',
):
    if forbidden in playlist:
        problems.append(f"PlaylistPanel still contains old screenshot path: {forbidden}")
for token in (
    'CreateScreenshotMenu', 'TakeScreenshotAsync', 'ScreenshotModes.Subtitles',
    'ScreenshotModes.Video', 'ScreenshotModes.Window', 'ScreenshotCaptureContract.ValidateNativeResult',
    'TakeScreenshot(mode', 'BitmapDecoder.CreateAsync', 'File.Exists(path)',
    'InfoBarSeverity.Error', 'InfoBarSeverity.Success',
):
    need(screens, token, "MpvPlayerPage_Screenshots.cs")
if 'private void ReportScreenshotFailure' not in screens:
    problems.append("screenshot failures are not routed through one UI report method")
if screens.count('InfoBarSeverity.Error') != 1:
    problems.append("screenshot failure UI must have exactly one call site")
if screens.count('ShowPlaybackInfoBar(') != 2:
    problems.append("screenshot executor must show exactly one success and one failure bar")
for forbidden in ('Task.Delay', 'Directory.GetFiles', 'Directory.EnumerateFiles', 'screenshot-to-file'):
    if forbidden in screens:
        problems.append(f"screenshot path guesses instead of trusting the result: {forbidden}")
need(screens, 'ScreenshotModes.IsSupported', "MpvPlayerPage_Screenshots.cs")

# Every menu surface calls the same executor; no screenshot entry bypasses it.
for token in (
    'RegisterMenuAction("screenshot", p => p.TakeScreenshotAsync(ScreenshotModes.Subtitles))',
    'RegisterMenuAction("screenshot-no-sub", p => p.TakeScreenshotAsync(ScreenshotModes.Video))',
):
    need(menubar, token, "MpvPlayerPage_MenuBar.cs")
if 'CommandArgsAsync(["screenshot"' in menubar:
    problems.append("File/scene screenshot menu still bypasses the shared executor")
for token in ('GetFiles', 'GetLastWriteTime'):
    if token in screens:
        problems.append(f"screenshot result is guessed with {token}")
for mode in ('subtitles', 'video', 'window'):
    need(contract, f'"{mode}"', "ScreenshotCaptureContract.cs")
need(contract, 'ValidateNativeResult', "ScreenshotCaptureContract.cs")
need(defaults, 'MPV-%P-N%n', "ScreenshotDefaults.cs")

# Native screenshot-only WinRT surface uses mpv_command_ret and reads filename.
need(idl, 'Int32 TakeScreenshot(String mode, out String fileName, out String error)', "MpvPlayer.idl")
need(native_h, 'int32_t TakeScreenshot(', "MpvPlayer.h")
for token in (
    'MpvPlayer::TakeScreenshot', 'mpv_command_ret', '"sync"', '"screenshot"',
    '"filename"', 'mpv_free_node_contents', 'MPV_ERROR_UNINITIALIZED',
    'MPV_ERROR_INVALID_PARAMETER',
):
    need(native_h + native_cpp, token, "native screenshot implementation")
if 'const char* args[] = {"screenshot-to-file"' in native_cpp:
    problems.append("native screenshot channel still uses screenshot-to-file")

# Screenshot settings: one directory setting, both mpv aliases canonicalized,
# default values restored at runtime, and mpv.conf hand edits still win.
if 'Mpv_screenshot_dir' in read(APP / "Domains/SettingsModel/AppSettings.Gen.cs"):
    problems.append("generated duplicate Mvp_screenshot_dir still exists")
for token in ('screenshot-directory', 'ScreenshotDefaults.Directory', 'ScreenshotDefaults.Template'):
    need(mpv_settings, token, "MpvSettings.cs")
need(overrides, 'screenshot-directory', "MpvConfOverrides.cs")
need(overrides, 'screenshot-dir', "MpvConfOverrides.cs")
need(managed, 'CanonicalOptionName', "ManagedMpvConfig.cs")
need(managed, 'ManagedScreenshotPolicy.RequiresManagedOverride', "ManagedMpvConfig.cs")
need(overrides, 'BodyDefaultValue', "MpvConfOverrides.cs")
need(read(APP / "Domains/MpvConf/ManagedScreenshotPolicy.cs"), 'screenshot-', "ManagedScreenshotPolicy.cs")
need(generator, 'screenshot-dir', "gen-schema-options.py")
need(mpv_settings, 'MpvConfOverrides.CanonicalOptionName(name)', "MpvSettings.cs")
need(read(APP / "Domains/SettingsModel/AppSettings.cs"), 'MigrateLegacyScreenshotDirectory', "AppSettings.cs")
for generated in (
    "Domains/SettingsModel/AppSettings.Gen.cs",
    "Domains/MpvConf/MpvSettings.Gen.cs",
    "Domains/Settings/Options.Gen.cs",
):
    if generated.endswith("Options.Gen.cs"):
        generated = "Domains/Settings/SettingsPage.Options.Gen.cs"
    text_gen = read(APP / generated)
    if 'Mpv_screenshot_dir' in text_gen:
        problems.append(f"generated duplicate Mvp_screenshot_dir remains in {generated}")
if '"Mpv_screenshot_dir"' in shell:
    problems.append("legacy duplicate directory row is still shown in Settings")
if 'string.IsNullOrWhiteSpace((string)value) ? null : $"set screenshot-template' in mpv_settings:
    problems.append("empty screenshot template still sends no runtime reset command")
if 'string.IsNullOrWhiteSpace((string)value) ? null : $"set screenshot-directory' in mpv_settings:
    problems.append("empty screenshot directory still sends no runtime reset command")
need(app_settings + settings_design, 'ScreenshotDefaults.Directory', "AppSettings screenshot directory default")

if problems:
    print("FAIL: UI-37 A06 screenshot unification contract")
    for problem in problems:
        print("  -", problem)
    sys.exit(1)
print("OK: UI-37 A06 one screenshot executor, mpv_command_ret result, decoded verification and unified directory/template")
