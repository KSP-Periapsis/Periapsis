# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
<#
.SYNOPSIS
    Build the double-precision Godot .NET editor the Godot head uses, and its NuGet packages.

.DESCRIPTION
    Official Godot binaries are single-precision only (plan 258). This clones the pinned Godot tag into
    -WorkDir, builds the editor with precision=double and the .NET module, generates the C# glue, builds
    Godot.NET.Sdk / GodotSharp packages, and copies them into godot/.nuget-local/ where nuget.config finds them.

    Toolchain: MSVC when present; otherwise pass -MingwPrefix pointing at an llvm-mingw folder
    (https://github.com/mstorsjo/llvm-mingw, no admin rights needed). Needs Python with SCons
    (python -m pip install --user scons), git and the .NET 8 SDK.

    Afterwards set GODOT_BIN to the printed editor path.
#>
param(
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [string]$MingwPrefix = "",
    [string]$GodotTag = "4.7.2-stable",
    [int]$Jobs = [Environment]::ProcessorCount
)

$ErrorActionPreference = "Stop"
$repoGodot = $PSScriptRoot
$src = Join-Path $WorkDir "godot"

New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null
if (-not (Test-Path $src)) {
    git clone --depth 1 --branch $GodotTag https://github.com/godotengine/godot.git $src
    if ($LASTEXITCODE -ne 0) { throw "git clone failed" }
}

$sconsArgs = @("platform=windows", "target=editor", "precision=double", "module_mono_enabled=yes", "d3d12=no", "-j$Jobs")
if ($MingwPrefix -ne "") {
    $env:PATH = (Join-Path $MingwPrefix "bin") + [IO.Path]::PathSeparator + $env:PATH
    $sconsArgs += @("use_mingw=yes", "use_llvm=yes", "mingw_prefix=$MingwPrefix")
}

Push-Location $src
try {
    python -m SCons @sconsArgs
    if ($LASTEXITCODE -ne 0) { throw "scons failed ($LASTEXITCODE)" }

    $editor = Get-ChildItem (Join-Path $src "bin") -Filter "godot.windows.editor.double.x86_64*.mono.console.exe" | Select-Object -First 1
    if ($null -eq $editor) { throw "editor binary not found under $src/bin" }

    & $editor.FullName --headless --generate-mono-glue modules/mono/glue
    if ($LASTEXITCODE -ne 0) { throw "glue generation failed ($LASTEXITCODE)" }

    $feed = Join-Path $WorkDir "nuget-feed"
    New-Item -ItemType Directory -Force -Path $feed | Out-Null
    # Plan 650: the packages are shipped inside a distributable build; keep this machine's folder names out of their debug directory.
    $env:PathMap = "$src=/godot-src"
    python modules/mono/build_scripts/build_assemblies.py --godot-output-dir=./bin --godot-platform=windows --precision=double --push-nupkgs-local $feed
    if ($LASTEXITCODE -ne 0) { throw "build_assemblies failed ($LASTEXITCODE)" }
}
finally {
    Pop-Location
}

$local = Join-Path $repoGodot ".nuget-local"
New-Item -ItemType Directory -Force -Path $local | Out-Null
Copy-Item (Join-Path $feed "*.nupkg") $local -Force
# Stale restores may hold the previous build's packages under the same version number.
$cache = Join-Path $repoGodot ".nuget-packages"
if (Test-Path $cache) { Remove-Item -Recurse -Force $cache }

Write-Host "Packages copied to $local"
Write-Host "Set GODOT_BIN=$($editor.FullName)"
