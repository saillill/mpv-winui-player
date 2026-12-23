# Builds tools\dlss5-bridge with the VS Build Tools toolset.
#
# No CMake, no project file: two translation units and a fixed library list, so
# the build is one command that can be reproduced by hand from the log. The
# output lands in build\dlss5-bridge.exe and is copied next to mpvw.exe by
# tools\deploy-test.ps1 like any other payload file.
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
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$sources = @(
    (Join-Path $root 'src\main.cpp'),
    (Join-Path $root 'src\fixture_pass.cpp'),
    (Join-Path $root 'src\ngx_backend.cpp'),
    (Join-Path $root 'src\runtime_scan.cpp')
)

$optimize = if ($Configuration -eq 'Debug') { '/Od /Zi' } else { '/O2 /DNDEBUG' }
$exe = Join-Path $outDir 'dlss5-bridge.exe'

$cl = @(
    'cl.exe', '/nologo', '/std:c++17', '/EHsc', '/W4', '/utf-8', '/permissive-',
    '/DUNICODE', '/D_UNICODE', '/D_WINDOWS', '/DWIN32_LEAN_AND_MEAN', '/DNOMINMAX'
) + ($optimize -split ' ') + $sources + @(
    '/Fe:' + $exe, '/Fo:' + (Join-Path $outDir 'obj\\'),
    '/link', '/SUBSYSTEM:CONSOLE',
    'd3d12.lib', 'dxgi.lib', 'd3dcompiler.lib', 'bcrypt.lib', 'wintrust.lib', 'crypt32.lib', 'ole32.lib'
)

Write-Host "==> cl $($cl -join ' ')"
$command = 'call "{0}" >nul && cd /d "{1}" && {2}' -f $vcvars, $root, ($cl -join ' ')
$output = & cmd.exe /c $command 2>&1
$output | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
    throw "dlss5-bridge build failed (exit $LASTEXITCODE)"
}

$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$bytes = (Get-Item -LiteralPath $exe).Length
Write-Host "==> $exe ($bytes bytes) sha256=$hash"

# The contract stub is a test fixture, not a payload: it is built here so the
# call-sequence test has something to run against, and it is never copied next
# to mpvw.exe. It stands in for both the NGX core and the NR model.
$contractDir = Join-Path $outDir 'contract'
$runtimeDir = Join-Path $contractDir 'runtime'
New-Item -ItemType Directory -Force -Path $contractDir, $runtimeDir, (Join-Path $contractDir 'obj') | Out-Null
$stub = Join-Path $contractDir 'dlss5-ngx-stub.dll'
$stubSources = @((Join-Path $root 'tests\ngx_contract_stub.cpp'))
$stubCommandLine = @(
    'cl.exe', '/nologo', '/std:c++17', '/EHsc', '/W4', '/utf-8', '/permissive-',
    '/DUNICODE', '/D_UNICODE', '/D_WINDOWS', '/DWIN32_LEAN_AND_MEAN', '/DNOMINMAX',
    '/LD'
) + ($optimize -split ' ') + $stubSources + @(
    '/Fe:' + $stub, '/Fo:' + (Join-Path $contractDir 'obj\\'),
    '/link', 'd3d12.lib', 'dxgi.lib'
)
Write-Host "==> cl (contract stub)"
$stubOutput = & cmd.exe /c ('call "{0}" >nul && cd /d "{1}" && {2}' -f $vcvars, $root, ($stubCommandLine -join ' ')) 2>&1
$stubOutput | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $stub)) {
    throw "the contract stub build failed (exit $LASTEXITCODE)"
}
Copy-Item -LiteralPath $stub -Destination (Join-Path $runtimeDir 'nvngx_dlssnr.dll') -Force
$stubHash = (Get-FileHash -LiteralPath $stub -Algorithm SHA256).Hash
Write-Host "==> $stub ($((Get-Item -LiteralPath $stub).Length) bytes) sha256=$stubHash"
