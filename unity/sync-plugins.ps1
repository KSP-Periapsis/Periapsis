# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
<#
.SYNOPSIS
    Build Periapsis.Data + Periapsis.Sim for netstandard2.1 and copy DLLs
    into the Unity project as precompiled plugins.

.DESCRIPTION
    No Unity Editor required. Run from repo root or pass -RepoRoot.
    Output: unity/Assets/Periapsis/Plugins/Periapsis.Data.dll
            unity/Assets/Periapsis/Plugins/Periapsis.Sim.dll
#>
param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$slnPath = Join-Path $RepoRoot "Periapsis.sln"
$pluginDir = [System.IO.Path]::Combine($PSScriptRoot, "Assets", "Periapsis", "Plugins")

Write-Host "Repo root: $RepoRoot"
Write-Host "Plugin dir: $pluginDir"

# Build netstandard2.1 targets (only data + sim multi-target netstandard2.1).
dotnet build (Join-Path $RepoRoot "data\Periapsis.Data.csproj") -c $Configuration -f netstandard2.1 --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet build Data failed ($LASTEXITCODE)" }
dotnet build (Join-Path $RepoRoot "sim\Periapsis.Sim.csproj") -c $Configuration -f netstandard2.1 --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet build Sim failed ($LASTEXITCODE)" }

# Locate output DLLs
$dataDll = [System.IO.Path]::Combine($RepoRoot, "data", "bin", $Configuration, "netstandard2.1", "Periapsis.Data.dll")
$simDll = [System.IO.Path]::Combine($RepoRoot, "sim", "bin", $Configuration, "netstandard2.1", "Periapsis.Sim.dll")

if (-not (Test-Path $dataDll)) { throw "Data DLL not found: $dataDll" }
if (-not (Test-Path $simDll))  { throw "Sim DLL not found: $simDll" }

# Ensure plugin directory exists
New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null

# Copy DLLs + PDBs
Copy-Item $dataDll $pluginDir -Force
Copy-Item $simDll  $pluginDir -Force

$dataPdb = [System.IO.Path]::ChangeExtension($dataDll, ".pdb")
$simPdb  = [System.IO.Path]::ChangeExtension($simDll, ".pdb")
if (Test-Path $dataPdb) { Copy-Item $dataPdb $pluginDir -Force }
if (Test-Path $simPdb)  { Copy-Item $simPdb  $pluginDir -Force }

Write-Host "Plugins synced to $pluginDir"
Write-Host "  - Periapsis.Data.dll"
Write-Host "  - Periapsis.Sim.dll"
