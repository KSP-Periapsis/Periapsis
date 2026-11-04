# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
# Plan 1446: rewrite or check the generated tables of docs/42-modding-surface.md. Usage: tools/modding-doc.ps1 [-Write]
# Plan 1477: tools/modding-doc.ps1 -Mods <copy-root> [-Write]   rewrites or checks docs/43-mod-compatibility.md from a mod test copy
param([switch]$Write, [string]$Mods = '')
$mode = if ($Write) { '--write' } else { '--check' }
$project = Join-Path $PSScriptRoot 'ModdingDoc/Periapsis.ModdingDoc.csproj'
if ($Mods -ne '') {
    dotnet run --project $project -- --mods $Mods $mode (Join-Path $PSScriptRoot '../docs/43-mod-compatibility.md')
} else {
    dotnet run --project $project -- $mode (Join-Path $PSScriptRoot '../docs/42-modding-surface.md')
}
exit $LASTEXITCODE
