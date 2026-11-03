#!/usr/bin/env bash
# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
# Plan 1446: rewrite or check the generated tables of docs/42-modding-surface.md. Usage: tools/modding-doc.sh [--write]
here="$(cd "$(dirname "$0")" && pwd)"
exec dotnet run --project "$here/ModdingDoc/Periapsis.ModdingDoc.csproj" -- "${1:---check}" "$here/../docs/42-modding-surface.md"
