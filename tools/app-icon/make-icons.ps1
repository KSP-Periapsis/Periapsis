# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
#
# Regenerates godot/AppIcon/periapsis.png and periapsis.ico from periapsis.svg (plan 1598).
# GODOT_BIN is the double-precision editor from godot/build-engine.ps1. Optional -PreviewDir: a folder for preview PNGs of every size.
param([string]$PreviewDir = "")
$ErrorActionPreference = "Stop"
if (-not $env:GODOT_BIN) { throw "set GODOT_BIN to the double-precision editor from build-engine.ps1" }
$icons = (Resolve-Path (Join-Path $PSScriptRoot "../../godot/AppIcon")).Path
$script = Join-Path $PSScriptRoot "make-icons.gd"
if ($PreviewDir) {
    New-Item -ItemType Directory -Force $PreviewDir | Out-Null
    $PreviewDir = (Resolve-Path $PreviewDir).Path
    & $env:GODOT_BIN --headless --script $script -- (Join-Path $icons "periapsis.svg") $PreviewDir preview
    Copy-Item (Join-Path $PreviewDir "periapsis.png"), (Join-Path $PreviewDir "periapsis.ico") $icons -Force
} else {
    & $env:GODOT_BIN --headless --script $script -- (Join-Path $icons "periapsis.svg") $icons
}
