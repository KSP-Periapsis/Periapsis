# Plan 1594: a strut started on the mirror plane still gets its twin

**Branch:** `1594-strut-twin-on-mirror-line`. Owner pre-approved the fix: no approval stop.

## Problem

Owner (2026-11-09): in the original, a strut (or fuel line) placed with Radial 2x from the centre of the core part, exactly on the mirror plane, makes TWO struts. Periapsis made one: plan 560 made Radial 2x a plane reflection and `EditorSymmetryCopies.Collect` drops a two-image twin that lands on the primary (`MinTwinSeparationSquared`). For an ordinary part that is right. For a compound link only the start is on the plane; the end (a side booster) is not, so the twin is a distinct link.

## Change

- `EditorSymmetryCopies.Collect(..., keepCoincidentTwin)`: a compound link keeps a twin that lands on the primary's start (`EditorPlacement.Commit` and the controller's hover pass `EditorCompoundLink.IsCompound`). Ordinary parts are unchanged.
- `EditorSymmetry.MirrorPlaneNormal` (the plane normal `MirrorTwin` used inline, now shared).
- `EditorCompoundLink.SweepEnd(..., hangarUp)`: with the two starts coinciding there is no plane between them to read, so the end is reflected across the mirror plane. `LinkLanded(..., hangarUp)` passes it. `IsSameLink`: a twin whose start AND end both coincide with the primary's is dropped (no copy, no ghost); the controller's ghost lines hide it too.

## Tests

`FuelLinesStruts336Tests`: `SweepEnd_reflects_across_the_mirror_plane_when_the_start_is_on_it`, `IsSameLink_is_true_only_when_both_ends_coincide`, `Collect_keeps_a_coincident_twin_only_for_a_compound_link`. Harness `-harness editor-fixes` (links script): a new "plane strut" case starts dead centre on the core's plane, asserts two struts with both starts at one point and the ends on the two boosters.
