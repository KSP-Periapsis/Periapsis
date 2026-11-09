#!/usr/bin/env bash
# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
#
# Regenerates godot/AppIcon/periapsis.png and periapsis.ico from periapsis.svg (plan 1598).
# GODOT_BIN is the double-precision editor from godot/build-engine.sh. Optional: $1 = a folder for preview PNGs of every size.
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
icons="$(dirname "$here")/../godot/AppIcon"
icons="$(cd "$icons" && pwd)"
godot_bin="${GODOT_BIN:?set GODOT_BIN to the double-precision editor from build-engine.sh}"
if [ -n "${1:-}" ]; then
  mkdir -p "$1"
  "$godot_bin" --headless --script "$here/make-icons.gd" -- "$icons/periapsis.svg" "$1" preview
  cp "$1/periapsis.png" "$1/periapsis.ico" "$icons/"
else
  "$godot_bin" --headless --script "$here/make-icons.gd" -- "$icons/periapsis.svg" "$icons"
fi
