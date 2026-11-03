# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
# Plan 1446: rewrite or check the generated tables of docs/42-modding-surface.md. Usage: tools/modding-doc.ps1 [-Write]
param([switch]$Write)
$mode = if ($Write) { '--write' } else { '--check' }
dotnet run --project (Join-Path $PSScriptRoot 'ModdingDoc/Periapsis.ModdingDoc.csproj') -- $mode (Join-Path $PSScriptRoot '../docs/42-modding-surface.md')
exit $LASTEXITCODE
