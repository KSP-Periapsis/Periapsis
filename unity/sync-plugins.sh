#!/usr/bin/env bash
# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
# Build Periapsis.Data + Periapsis.Sim for netstandard2.1 and copy DLLs
# into the Unity project as precompiled plugins.
# No Unity Editor required. Run from repo root or pass REPO_ROOT env var.
set -euo pipefail

REPO_ROOT="${REPO_ROOT:-$(cd "$(dirname "$0")/.." && pwd)}"
CONFIG="${CONFIG:-Release}"
PLUGIN_DIR="$(cd "$(dirname "$0")" && pwd)/Assets/Periapsis/Plugins"

echo "Repo root: $REPO_ROOT"
echo "Plugin dir: $PLUGIN_DIR"

dotnet build "$REPO_ROOT/data/Periapsis.Data.csproj" -c "$CONFIG" -f netstandard2.1 --nologo -v minimal
dotnet build "$REPO_ROOT/sim/Periapsis.Sim.csproj" -c "$CONFIG" -f netstandard2.1 --nologo -v minimal

DATA_DLL="$REPO_ROOT/data/bin/$CONFIG/netstandard2.1/Periapsis.Data.dll"
SIM_DLL="$REPO_ROOT/sim/bin/$CONFIG/netstandard2.1/Periapsis.Sim.dll"

[ -f "$DATA_DLL" ] || { echo "Data DLL not found: $DATA_DLL" >&2; exit 1; }
[ -f "$SIM_DLL" ]  || { echo "Sim DLL not found: $SIM_DLL" >&2; exit 1; }

mkdir -p "$PLUGIN_DIR"
cp -f "$DATA_DLL" "$PLUGIN_DIR/"
cp -f "$SIM_DLL"  "$PLUGIN_DIR/"

echo "Plugins synced to $PLUGIN_DIR"
echo "  - Periapsis.Data.dll"
echo "  - Periapsis.Sim.dll"
