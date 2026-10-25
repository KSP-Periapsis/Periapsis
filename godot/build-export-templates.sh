#!/usr/bin/env bash
# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
#
# Build the double-precision Godot .NET export template for this host (Linux or macOS) from the engine source tree
# build-engine.sh made (plan 650). Official templates are single-precision and must not be used with this head.
#
# Usage: godot/build-export-templates.sh <work-dir>
# Linux: writes <work-dir>/export-templates/linux_release.x86_64 (host architecture only).
# macOS: builds arm64 and x86_64, joins them with lipo and writes <work-dir>/export-templates/macos.zip
#        (the .app bundle skeleton the export fills in).
# NOT EXERCISED on the machine this was written on (Windows): treat the first run on each platform as a check.
set -euo pipefail

work_dir="${1:?work dir required}"
src="$work_dir/godot"
[ -d "$src" ] || { echo "no engine source at $src; run build-engine.sh first with the same work dir" >&2; exit 1; }
out="$work_dir/export-templates"
mkdir -p "$out"
jobs="$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 4)"

case "$(uname -s)" in
    Linux*)
        (cd "$src" && python3 -m SCons platform=linuxbsd target=template_release precision=double module_mono_enabled=yes -j"$jobs")
        template="$(ls "$src"/bin/godot.linuxbsd.template_release.double.*.mono | head -n 1)"
        cp "$template" "$out/linux_release.x86_64"
        echo "Template: $out/linux_release.x86_64"
        ;;
    Darwin*)
        for arch in arm64 x86_64; do
            (cd "$src" && python3 -m SCons platform=macos target=template_release precision=double module_mono_enabled=yes arch=$arch -j"$jobs")
        done
        app="$work_dir/macos_template.app"
        rm -rf "$app"
        mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
        cp -r "$src/misc/dist/macos_template.app/." "$app/"
        lipo -create "$src"/bin/godot.macos.template_release.double.arm64.mono "$src"/bin/godot.macos.template_release.double.x86_64.mono \
            -output "$app/Contents/MacOS/godot_macos_release.universal"
        (cd "$work_dir" && rm -f "$out/macos.zip" && zip -qry "$out/macos.zip" macos_template.app)
        echo "Template: $out/macos.zip"
        ;;
    *) echo "unsupported host: $(uname -s); use build-export-templates.ps1 on Windows" >&2; exit 1 ;;
esac
