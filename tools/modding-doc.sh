#!/usr/bin/env bash
# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
# Plan 1446: rewrite or check the generated tables of docs/42-modding-surface.md. Usage: tools/modding-doc.sh [--write]
# Plan 1477: tools/modding-doc.sh --mods <copy-root> [--write]   rewrites or checks docs/43-mod-compatibility.md from a mod test copy
here="$(cd "$(dirname "$0")" && pwd)"
if [ "$1" = "--mods" ]; then
  exec dotnet run --project "$here/ModdingDoc/Periapsis.ModdingDoc.csproj" -- --mods "$2" "${3:---check}" "$here/../docs/43-mod-compatibility.md"
fi
exec dotnet run --project "$here/ModdingDoc/Periapsis.ModdingDoc.csproj" -- "${1:---check}" "$here/../docs/42-modding-surface.md"
