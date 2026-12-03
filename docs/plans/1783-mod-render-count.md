# Plan 1783: mod render count (the KAS cable's render objects, and docs/43 regenerated)

**Status:** done on branch `mod-render-count` (agent's brief, 2026-11-18, follows `1773` and `1782`). Squashed onto `experimental-native-modssupport`; see the hand-back for the hash.

## Goal

Two things were reported together. (1) The `kas-cable` harness counted one render object in plan 1773's run and 189 in the run recorded for plan 1782; the 189 records were to be listed, and any that were part model renderers wrongly listed were to be dropped from the listing (only mod-made or mod-replaced meshes are listed). The cable's colour and texture were to be confirmed. (2) `docs/43-mod-compatibility.md`'s generated table was to be regenerated from the owner's mod test copy, and the corpus-gated test `The_committed_table_matches_the_census_of_the_mod_copy` made to pass.

## Diagnosis

- The listing rule (`NativeModuleProvider.RenderObjects`) takes a line always, and a mesh only when a mod's code made it under the part (`ModMadeBelow`, plan 1770) or when a model renderer's mesh was replaced after the model was built (`ModelObjectVisibility.MeshReplaced`, plan 1774). A part's own model renderers are not listed.
- The 189 was not reproduced. The same harness on the same branch (`53a14cd8`) with the KAS 1.12 install copy lists one object, twice, with two different craft files (the one plan 1782 wrote and a new one). The 189 run used plan 1780's and 1782's install, which also loaded Procedural Parts (`PERIAPSIS_MODHOST_NATIVE_MODS=ProceduralParts,...`). That install copy no longer exists and the owner's copy has no Procedural Parts folder, so the 189 cannot be re-run here. The most likely source is a model renderer whose mesh a mod replaced (the 1774 path, which applies to a Procedural Parts tank's sides and ends) [H]; not verified.

## What was built

- **Harness** (`godot/Scripts/Harness/Flight/KasCableCheck.cs`): the log lists every render object (it listed the first eight), so a count can be explained record by record.
- **Docs** (`docs/43-mod-compatibility.md`): the generated block regenerated with `tools/modding-doc.ps1 -Mods <copy> -Write` from a copy of the owner's mod folder (`C:\tmp\kas11-modtest`, all 11,585 files compared by size).
- **Notes** (`sim/Docs/ModCompatibilityNotes.cs`): notes for the folders the copy has and the table had none for: `000_KSPBurst`, `999_KSP-Recall` (status not measured, its note says so), `TweakScaleCompanion`. The duplicate `CommunityCategoryKit` entry (plans 1751 and 1752) is one entry now. The `KAS` note records the kas-cable result of this plan.

## Outcome

- **Render objects: 1.** `-harness kas-cable -mods KAS -site pad -sun-elevation 80 -craft <winch craft>` with `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=KAS PERIAPSIS_SITE_CLOSE=cable PERIAPSIS_HUD=off PERIAPSIS_QUALITY=0`, the reference install plus KAS 1.12 (`github.com/ihsoft/KAS` tag `1.12`, `KAS_v1.12.zip`, its `GameData` overlaid on the copy). The one record: `mesh part KAS_W1_101`, active, 70 vertices, 64 triangles, uvs 70, texture `GameData\KAS\Textures\ProceduralSteelCable.dds`, colour (1, 1, 1). The idle second: recomputes 31 to 61 and head builds 31 to 61 (the rope moves every tick, as in 1773); drawn 1.
- **The cable's colour and texture:** the material colour is unset (white, plan 1780's rule) and the texture file is carried and drawn. The picture (1280 x 720, sun 80 degrees, `harness-kas-cable.png`) and its four-times enlargement of the cable region show a thin light grey-blue line, with a segmented, banded pattern along it, sagging between the winch on the left and the port on the right. It reads as a steel cable rather than a plain line [P]; the pattern is too small to confirm texel by texel.
- **Link:** `LinkToTarget returned True`. The log line directly after the link reads `session links 0; rest NaN m`, and the picture holds one session link. Not followed up.
- **Test:** `ModCompatibilityDocTests` with `PERIAPSIS_MOD_CORPUS=C:/tmp/kas11-modtest`: 6 passed, 0 skipped (the corpus fact ran). Quick tier: `ModHost.Native.Tests` 97 passed, `Data.Tests` 1318 passed, `Sim.Tests` 6187 passed and 1 skipped; 0 failed. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- **The table.** It was stale against the notes code (plan 1728 removed the hand-written support, so the notes say "Not loaded" for the default build, while the old table still said "Works" or "Works with gaps"). Regenerated, every status now follows the notes; for example `NearFutureLaunchVehicles` is "Not loaded" (its note: "Last ported state: works with gaps"). The table now has 51 mod folders (the old one 49, with a KAS row and a CommunityCategoryKit row that are gone because those folders are not in the owner's copy any more). `TweakScale`, `000_KSPBurst`, `999_KSP-Recall` and `TweakScaleCompanion` are new rows because the copy has them. Totals: Works 4, Works with gaps 10, Broken 0, Not loaded 37; 919 parts (the old table: 932 parts, 49 folders, one Broken). The notes for KAS and CommunityCategoryKit stay in the code, so the rows come back when the folders do.
- **Not done:** the 189 was not reproduced or explained (see Diagnosis). `999_KSP-Recall` and `000_KSPBurst` have status "Not loaded" as a placeholder: their effect was not measured.
- **Status vs plan 1781:** plan 1781 (already on this branch) makes the native DLL layer the default for the enabled mods. The statuses regenerated here follow the notes as they stood, most of them "Not loaded" from plan 1728 ("the native host runs its DLL", but not in the default build). Those rows now describe mods whose DLL does run when enabled, so their status needs a decision and a per-mod measurement that this plan does not make. Flagged, not changed.

## Not done / gaps

- A run of the Procedural Parts install with `kas-cable` to see whether the 189 comes back, and what the records are. Needs the pp7 install (`C:\tmp\pp7-install`, removed).
- The "mod-made" flag is not in the record (`ExternalRenderObject`); the log shows the owner part, the shape and the texture, not whether a mod or a replacement made the mesh.
