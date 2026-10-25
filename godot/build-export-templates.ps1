# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
<#
.SYNOPSIS
    Build the double-precision Godot .NET export template (Windows release) from the engine source tree
    build-engine.ps1 made (plan 650).

.DESCRIPTION
    Official export templates are single-precision (and the head is built for double: the two do not mix), so a
    distributable build needs a template from the same source tree and flags as the editor. This builds
    template_release with precision=double and the .NET module in <WorkDir>/godot and copies the binary to
    <WorkDir>/export-templates/windows_release_x86_64.exe, the path build-export.ps1 passes to the export.

    Toolchain: the same as build-engine.ps1 (MSVC, or -MingwPrefix pointing at an llvm-mingw folder).
    A template is a few minutes to 20 minutes on 16 cores once the editor's object files exist.
#>
param(
    [Parameter(Mandatory = $true)][string]$WorkDir,
    [string]$MingwPrefix = "",
    [int]$Jobs = [Environment]::ProcessorCount
)

$ErrorActionPreference = "Stop"
$src = Join-Path $WorkDir "godot"
if (-not (Test-Path $src)) { throw "no engine source at $src; run build-engine.ps1 first with the same -WorkDir" }

$sconsArgs = @("platform=windows", "target=template_release", "precision=double", "module_mono_enabled=yes", "d3d12=no", "-j$Jobs")
if ($MingwPrefix -ne "") {
    $env:PATH = (Join-Path $MingwPrefix "bin") + [IO.Path]::PathSeparator + $env:PATH
    $sconsArgs += @("use_mingw=yes", "use_llvm=yes", "mingw_prefix=$MingwPrefix")
}

Push-Location $src
try {
    python -m SCons @sconsArgs
    if ($LASTEXITCODE -ne 0) { throw "scons failed ($LASTEXITCODE)" }
    $template = Get-ChildItem (Join-Path $src "bin") -Filter "godot.windows.template_release.double.x86_64*.mono.exe" |
        Where-Object { $_.Name -notlike "*.console.exe" } | Select-Object -First 1
    if ($null -eq $template) { throw "template binary not found under $src/bin" }
}
finally {
    Pop-Location
}

$out = Join-Path $WorkDir "export-templates"
New-Item -ItemType Directory -Force -Path $out | Out-Null
Copy-Item $template.FullName (Join-Path $out "windows_release_x86_64.exe") -Force
Write-Host "Template: $(Join-Path $out 'windows_release_x86_64.exe')"
