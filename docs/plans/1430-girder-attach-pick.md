# 1430-girder-attach-pick.md — surface-mounting on the open lattice girders

**Status:** DONE (2026-11-03).
**Branch:** `1430-girder-attach-pick`
**Fixes:** owner report 2026-11-03: almost impossible to surface-mount anything on the modular girder segment, the octagonal strut and the cubic octagonal strut.

## Problem and cause
Same cause as plan 1280: the girders' drawn meshes are bars with gaps, so the surface pick ray goes through to the part behind (or misses), and the part in hand attaches elsewhere.

## Solution
`EditorSurfaceAttach.UsesBoxPick(partName, isDecouplerOrClamp)`: the box pick of plan 1280 now applies to a decoupler or clamp and to a part in the named set `EditorSurfaceAttach.OpenLatticeParts`: `trussPiece1x`, `trussPiece3x` (girder segments), `trussAdapter` (girder adapter), `strutOcto`, `strutCube`. A named list, not a rule: how much of its box a mesh covers is only known in the head (meshes are loaded there), and the install's lattice parts are five and fixed. [H] our choice (owner, 2026-11-03). Every other part keeps the mesh pick unchanged. `EditorPlacementController.SurfaceHitUnderCursor` calls it.

## Tests
`SurfacePickBox1430Tests` (selection rule, ray on a girder-sized box). Harness: `editor-attach` section 5 (a radial part aimed at a girder attaches to the girder; a tank still picks by its mesh).
