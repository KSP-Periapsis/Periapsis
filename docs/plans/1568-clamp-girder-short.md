# 1568: a modded launch clamp's girder reaches the ground

## Problem

Owner 2026-11-08 (reported as a regression): on the pad a ReStock launch clamp's concrete base sits in the ground, but the
girder does not reach down to it.

## Diagnosis

Not one of the day's merges (1562 to 1567 touch no clamp code; `LaunchClampNodes`, `LaunchClampRule` and `LaunchClampData` last
changed in plans 1487/1513/1522). Measured with `-harness pad-idle` on the Kerbal X against KSP-modtest (ReStock) and the reference install:

- Reference install: foot 5.5 mm above the surface (within tolerance).
- ReStock before the change: foot 0.41 m above the surface (and a girder 4.4 m above the ground on a tall clamp), exit 1.

Cause: ReStock's `ModuleRestockLaunchClamp` names two nodes, `trf_towerStretch_name = obj_stretch` and `trf_towerGirder_name = obj_girder`.
`obj_stretch` holds only `girder_dummy` (a 2.14 m measuring mesh); the drawn girder is `obj_girder` (3.1 m long). The head stretched the
stretch node (the dummy), by a rule that takes the mesh to be 2.54 m long (the stock girder), so the drawn girder never moved and the
dummy, scaled for 2.54 m, still fell short. The harness measured the dummy, so it did not see the visible girder either.

## Change

- `LaunchClampData`: reads `trf_towerGirder_name` (`LaunchClampEntry.TowerGirderName`, optional).
- `LaunchClampNodes.Capture`: the truss is the girder node when the module names one and the model has it; the stretch dummy is hidden.
- The truss's reach is measured from its meshes (`MeasureMeshLength`, along the model's -Y) and used for the stretch scale, the number of stacked
  sections and their spacing, instead of the 2.54 m constant (kept as the fallback). The stock clamp measures the same as before.

## Tests

`LaunchClampLimitsTests.Plan1568_a_mods_girder_name_is_read_beside_its_stretch_dummy`. The head fix is covered by `-harness pad-idle`
(foot within 0.1 m of the surface), run against the mods install: foot gap 0 m after, 0.41 m before; reference install 5.5 mm, unchanged.

## Outcome

See the hand-back: quick tier, targeted tests and both harness runs.
