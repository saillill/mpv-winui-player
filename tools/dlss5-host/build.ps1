# Builds tools\dlss5-host with the VS Build Tools toolset.
#
# One translation unit and a fixed library list, so the build is a command that
# can be reproduced from this log. The output lands in build\dlss5-host.exe and
# is staged by tools\deploy-test.ps1 into its own folder under the install root:
# the exe needs ReShade's dxgi proxy as a sibling, and that proxy must never
# appear in the player's own directory (H12 R14-D measured the player dying with
# 0x88990003 when it did).
param(
    [ValidateSet('Release', 'Debug')] [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

$vcvars = 'C:\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
if (-not (Test-Path -LiteralPath $vcvars)) {
    throw "vcvars64.bat not found at $vcvars; install the VS Build Tools C++ workload."
}

$outDir = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path $outDir, (Join-Path $outDir 'obj') | Out-Null

$optimize = if ($Configuration -eq 'Debug') { '/Od /Zi' } else { '/O2 /DNDEBUG' }
$exe = Join-Path $outDir 'dlss5-host.exe'

$cl = @(
    'cl.exe', '/nologo', '/std:c++17', '/EHsc', '/W4', '/utf-8', '/permissive-',
    '/DUNICODE', '/D_UNICODE', '/D_WINDOWS', '/DWIN32_LEAN_AND_MEAN', '/DNOMINMAX'
) + ($optimize -split ' ') + @((Join-Path $root 'src\main.cpp')) + @(
    '/Fe:' + $exe, '/Fo:' + (Join-Path $outDir 'obj\\'),
    '/link', '/SUBSYSTEM:CONSOLE',
    'd3d11.lib', 'dxgi.lib', 'd3dcompiler.lib', 'dcomp.lib', 'user32.lib', 'ole32.lib'
)

Write-Host "==> cl $($cl -join ' ')"
$command = 'call "{0}" >nul && cd /d "{1}" && {2}' -f $vcvars, $root, ($cl -join ' ')
$output = & cmd.exe /c $command 2>&1
$output | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
    throw "dlss5-host build failed (exit $LASTEXITCODE)"
}

$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$bytes = (Get-Item -LiteralPath $exe).Length
Write-Host "==> $exe ($bytes bytes) sha256=$hash"
