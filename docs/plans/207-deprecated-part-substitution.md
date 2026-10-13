# 207-deprecated-part-substitution.md — Load a retired part as its replacement

**Status:** DONE (2026-10-13). One measured replacement (`RCSBlock` → `RCSBlock.v2`). The full table is requested from
the researcher.
**Branch:** `207-deprecated-part-substitution`
**Fixes:** known-bugs "Supersonic body drag: `RCSBlock` ~1.4× the reference" and the subsonic-drag bullet of
"Whole-craft aero residuals". The body-lift bullet stays as its own entry. **Adds:** "RCS block pairs split
differently from the reference".
**Evidence:** `OBS-2026-10-12-round3-reconstruction` §5 (`[P]`).

## Problem

The `Aeris 4A` craft names `RCSBlock`, a retired part that is still shipped (hidden, under a deprecated folder). The
reference loads it as `RCSBlock.v2` (variant `Angled`, cube `0` at weight 1); we flew the retired part's cube, ~1.4×
the drag. No data links the two parts. Folder stems and names do not predict the mapping: a census of the 64
deprecated part cfgs found several sharing a live part's exact name and others with no successor. 18 stock craft name
deprecated parts.

## Change

`CraftDocument.DeprecatedPartReplacements` (data): `RCSBlock` → `RCSBlock_v2`, applied in `CraftDocument.GetPartName`,
so mass, model, cube and modules all follow the replacement. `RCSBlock_v2` already resolves to cube `0` (its first
label). Test: `CraftDocumentTests.GetPartName_maps_a_retired_part_to_its_replacement`.

## Verification (live, gear up, 500 m)

| | Ours | Reference |
|---|---|---|
| Cube drag, Mach 1.1 / 1.5 / 2.0 / 2.5 | 44.9 / 65.6 / 83.7 / 124.5 kN | 42.3 / 65.3 / 79.3 / 117.5 |
| Whole-craft drag, AoA 0, 100 / 160 / 256 m/s | 8.64 / 18.4 / 45.2 kN | 8.14 / 17.9 / 42.7 |
| Whole-craft drag, AoA 7, 100 / 160 / 256 m/s | 48.6 / 93.5 / 168.0 kN | 46.7 / 91.5 / 163.7 |

All within +0.4 to +8 %. `dotnet test Periapsis.sln` green (Data 755, Sim 2197).
