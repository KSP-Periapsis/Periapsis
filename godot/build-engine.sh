#!/usr/bin/env bash
# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
#
# Build the double-precision Godot .NET editor the Godot head uses, and its NuGet packages (plan 258).
# Official Godot binaries are single-precision only. Linux and macOS counterpart of build-engine.ps1.
#
# Usage: godot/build-engine.sh <work-dir> [godot-tag]
# Needs: git, Python with SCons (python3 -m pip install --user scons), the .NET 8 SDK and the platform's
# Godot build dependencies (https://docs.godotengine.org -> Compiling).
# Afterwards set GODOT_BIN to the printed editor path.
set -euo pipefail

work_dir="${1:?work dir required}"
tag="${2:-4.7.2-stable}"
repo_godot="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
src="$work_dir/godot"

case "$(uname -s)" in
    Linux*)  platform=linuxbsd ;;
    Darwin*) platform=macos ;;
    *) echo "unsupported host: $(uname -s); use build-engine.ps1 on Windows" >&2; exit 1 ;;
esac

mkdir -p "$work_dir"
[ -d "$src" ] || git clone --depth 1 --branch "$tag" https://github.com/godotengine/godot.git "$src"

jobs="$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 4)"
(
    cd "$src"
    python3 -m SCons platform="$platform" target=editor precision=double module_mono_enabled=yes -j"$jobs"
    editor="$(ls bin/godot.${platform}.editor.double.*.mono* | grep -v '\.app$' | head -n 1)"
    "$editor" --headless --generate-mono-glue modules/mono/glue
    mkdir -p "$work_dir/nuget-feed"
    # Plan 650: the packages are shipped inside a distributable build; keep this machine's folder names out of their debug directory.
    export PathMap="$src=/godot-src"
    python3 modules/mono/build_scripts/build_assemblies.py --godot-output-dir=./bin \
        --godot-platform="$platform" --precision=double --push-nupkgs-local "$work_dir/nuget-feed"
)

mkdir -p "$repo_godot/.nuget-local"
cp "$work_dir"/nuget-feed/*.nupkg "$repo_godot/.nuget-local/"
# Stale restores may hold the previous build's packages under the same version number.
rm -rf "$repo_godot/.nuget-packages"

echo "Packages copied to $repo_godot/.nuget-local"
echo "Set GODOT_BIN=$(cd "$src/bin" && pwd)/$(ls "$src/bin" | grep "editor.double" | grep mono | head -n 1)"
