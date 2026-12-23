# Applies the mpvw DLSS 5 host's "no third-party UI" configuration to an
# installed optional component. It edits ReShade.ini in place, preserves every
# unrelated key, and backs the file up once per run.
#
# Why a script and not a one-off edit: C:\Apps\mpvw\dlss5-host is an optional
# component installed beside the app, not output of build.ps1. A future payload
# refresh can put the stock ReShade.ini back, and the next person needs a
# reproducible way to reapply these keys without hand-editing 200 lines.
#
# Usage:
#   pwsh -File tools/apply-dlss5-host-config.ps1
#   pwsh -File tools/apply-dlss5-host-config.ps1 -HostDir D:\mpvw\dlss5-host -WhatIf
param(
    [string]$HostDir = "C:\Apps\mpvw\dlss5-host",
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'
$ini = Join-Path $HostDir 'ReShade.ini'
if (-not (Test-Path -LiteralPath $ini)) {
    throw "ReShade.ini not found: $ini"
}

$lines = [System.IO.File]::ReadAllLines($ini)
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$backup = "$ini.bak-ui04-$stamp"

function Section-Range {
    param([string[]]$All, [string]$Section)
    $start = -1
    for ($i = 0; $i -lt $All.Count; $i++) {
        if ($All[$i].Trim() -ieq "[$Section]") { $start = $i; break }
    }
    if ($start -lt 0) { return $null }
    $end = $All.Count
    for ($i = $start + 1; $i -lt $All.Count; $i++) {
        if ($All[$i].Trim() -match '^\[.+\]$') { $end = $i; break }
    }
    return @{ Start = $start; End = $end }
}

function Ensure-Section {
    param([System.Collections.Generic.List[string]]$All, [string]$Section)
    $range = Section-Range -All $All -Section $Section
    if ($null -ne $range) { return $range }
    if ($All.Count -gt 0 -and $All[$All.Count - 1].Trim() -ne '') { $All.Add('') }
    $All.Add("[$Section]")
    return @{ Start = $All.Count - 1; End = $All.Count }
}

function Set-IniKey {
    param(
        [System.Collections.Generic.List[string]]$All,
        [string]$Section,
        [string]$Key,
        [string]$Value
    )
    $range = Ensure-Section -All $All -Section $Section
    for ($i = $range.Start + 1; $i -lt $range.End; $i++) {
        if ($All[$i] -match "^\s*$([regex]::Escape($Key))\s*=") {
            $All[$i] = "$Key=$Value"
            return
        }
    }
    $All.Insert($range.End, "$Key=$Value")
}

$list = [System.Collections.Generic.List[string]]::new([string[]]$lines)

# ReShade 6.8: one effect runtime is enough for this host, and it stops the
# per-window "popup message" the upstream author points at for this symptom.
Set-IniKey $list 'INSTALL' 'MaxEffectRuntimes' '1'

# No ReShade-level hotkeys or overlay notifications. The overlay key was already
# disabled in the shipped file; the screenshot key and the FPS/preset/screenshot
# messages were not, and those are the visible third-party chrome.
Set-IniKey $list 'INPUT' 'KeyOverlay' '0,0,0,0'
Set-IniKey $list 'INPUT' 'KeyScreenshot' '0,0,0,0'
Set-IniKey $list 'OVERLAY' 'ShowFPS' '0'
Set-IniKey $list 'OVERLAY' 'ShowPresetTransitionMessage' '0'
Set-IniKey $list 'OVERLAY' 'ShowScreenshotMessage' '0'
Set-IniKey $list 'OVERLAY' 'ShowForceLoadEffectsButton' '0'
# A hidden host has no input to dismiss ReShade's first-run tutorial; leaving
# TutorialProgress at 0 would make the splash bar permanent.
Set-IniKey $list 'OVERLAY' 'TutorialProgress' '4'

# RenoDX DLSS 5: its own corner notice and its F6/F5/F7 hotkeys are the other
# OSD source named in the log. Effects, diagnostics and everything else stay.
$renodx = Section-Range -All $list -Section 'RenoDX.DLSS5'
if ($null -ne $renodx) {
    # UI-04: the ENGAGED toast is still drawn with UiIssueNotice=0. RenoDX's
    # "Do not disturb" is the supported switch for the status pill, toasts and
    # issue notes; it does not disable effects, plugins or logging.
    Set-IniKey $list 'RenoDX.DLSS5' 'UiDoNotDisturb' '1'
    Set-IniKey $list 'RenoDX.DLSS5' 'UiIssueNotice' '0'
    Set-IniKey $list 'RenoDX.DLSS5' 'NRToggleKey' '0'
    Set-IniKey $list 'RenoDX.DLSS5' 'NRScreenshotKey' '0'
    Set-IniKey $list 'RenoDX.DLSS5' 'NRShotKey' '0'
    # The add-on's own HUD surfaces. Diagnostics and guides were already 0 in
    # the shipped payload; the cost meter was not.
    Set-IniKey $list 'RenoDX.DLSS5' 'NRCostMeter' '0'
    Set-IniKey $list 'RenoDX.DLSS5' 'NRPresentGuides' '0'
    Set-IniKey $list 'RenoDX.DLSS5' 'NRDiagnostics' '0'
} else {
    Write-Warning "No [RenoDX.DLSS5] section in $ini; the add-on may not be installed. ReShade keys were still set."
}

if ($WhatIf) {
    Write-Host "Would write $($list.Count) lines to $ini (backup would be $backup)"
    $list | Where-Object { $_ -match '^(MaxEffectRuntimes|KeyOverlay|KeyScreenshot|ShowFPS|ShowPresetTransitionMessage|ShowScreenshotMessage|ShowForceLoadEffectsButton|UiDoNotDisturb|UiIssueNotice|NRToggleKey|NRScreenshotKey|NRShotKey)=' } | ForEach-Object { Write-Host "  $_" }
    exit 0
}

Copy-Item -LiteralPath $ini -Destination $backup -Force
[System.IO.File]::WriteAllLines($ini, $list, [System.Text.UTF8Encoding]::new($false))
Write-Host "Patched $ini (backup $backup)"
