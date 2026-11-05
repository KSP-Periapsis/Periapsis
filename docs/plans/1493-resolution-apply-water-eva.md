# 1493-resolution-apply-water-eva.md - resolution through Apply, and a person may leave a craft floating in water

**Status:** DONE (2026-11-05). Branch `1493-resolution-apply-water-eva`. Owner pre-approved.

## Problem

1. Settings, Graphics: a new resolution was applied at once and a Keep/Revert countdown prompt followed. Owner: "we do not need a tick and a keep for resolution, this is not an OS - it should be connected to the Apply".
2. Plan 1488's "hatch obstructed" refusal wrongly refused in water: `EvaFloatingPlaneTests` and `EvaHatchDownWater494Tests` (2) failed on `origin/main`. Over deep water the ground probe finds only the sea-level plane, and the exit sphere under it counted as "in the ground".

## Behaviour

- `SettingsGraphicsPage`: a resolution pick is staged like the other display rows (`Stage(g => g.WithResolution(...))`); the pinned Apply button stores it and `DisplayApplier` resizes the window. `SyncRows` shows the staged size. The countdown, prompt, Keep/Revert buttons, `_Process` and their accessors are removed. `RevertCountdown`, `ResolutionRules.RevertCountdownSeconds` and `CountdownLabelSeconds` (data layer) are removed with their tests; five strings (`#PERI_gfx_keep`, `_revert`, `_resolution_applied_not_saved_until_k`, `_not_kept_in_time_the_previous_resolu`, `_resolution_change_reverted`) are removed from all 7 languages.
- `EvaExitBlocked`: a terrain hit that is only the sea plane (deep water below, hit within `EvaSeaPlaneToleranceMetres` of sea radius, the same test as the person's step) is not an obstruction. Solid terrain, pads and the craft's own part boxes still are.

## Tests

`EvaFloatingPlaneTests`, `EvaHatchDownWater494Tests` (3 tests) pass; `Airlock362Tests` (hatch against ground refused) still passes. Harness `settings`: the pick leaves the window and the stored file unchanged and enables Apply; Apply resizes the window and stores the size (`settings-resolution-pending.png`, `-applied.png`). `settings-menu` unchanged and passing.

## Outcome

See the project plan entry; counts are in the hand-back report.
