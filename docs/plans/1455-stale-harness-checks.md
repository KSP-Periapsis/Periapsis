# Plan 1455: stale harness checks (`science`, `editor-gizmo`)

**Status:** done. Owner said go ahead; no approval stop.

## Problem

Two harness scenarios were reported to fail: `science` (2 checks) and `editor-gizmo` (the room-size and camera checks). For each, run on `origin/main` (a0be53f8), decide whether the check is stale or the game is wrong.

## Findings

### `science`: not reproducible, no change

Run on `origin/main` (worktree with only the harness edit below, which does not touch `science`), `--resolution 1280x720` and `1600x900`, `-install`, temp `-saves`/`-content-settings`/`-game-settings`:

| script | 1280x720 | 1600x900 |
|---|---|---|
| pad | 21/21 steps ok | 21/21 ok |
| eva, kits, archive, transmit, transmitall | all ok | eva, kits, archive, transmit, transmitall at default size all ok |
| lab | needs `-craft` with a lab (the install has none; see `sweep-2026-10-31.md`); without it 9 steps fail "the craft carries a lab" and follow-ups: a setup error, not a check or game fault | not run with a fixture |

No check fails, so there is nothing stale and no game bug to fix. The two failures reported were most likely the lab script run without a lab craft, or a run without `-install`/`--` before the harness arguments (without `--` Godot does not pass `-harness` to the game and it sits in the start menu). Not changed.

### `editor-gizmo`: stale checks (game changed on purpose), fixed in the check

Failures on `origin/main` at 1600x900: Vab floor height, room size, camera frame, drawn floor, orbit target (Vab); orbit target (Sph).

1. **Room size, floor height, camera frame, drawn floor (Vab; Sph at tier 3).** The expected numbers are the Unity editor's, measured on the first tier's rooms. Since plans 546/550 a game with no career builds the top tier (`VesselEditor.InteriorTier`: log line `editor interior ready: VAB tier 3`), a much bigger room (186.7 x 96.2 x 198.3, floor 1.763 from the surface under the build volume, plan 555/556) than tier 1 (60.68 x 68.36 x 69.81). The game is right; the check compared the wrong tier. Fix: the interior checks now build tier 1 explicitly (`PERIAPSIS_EDITOR_TIER`, the same switch `editor-camera` and `editor-ambient` use): the assembly building first with an empty draft, then reopened at the game's own tier for the gizmo flow; the hangar around its own checks. With tier 1 every Unity number matches again (Sph passed unchanged on tier 1; Vab likewise).
2. **Orbit target held to the frame's range.** The check required the lowest target to be exactly the frame's minimum height. Plans 556/559 keep the target `EditorCamera.TargetMargin` (1 m) inside the building's shell, so the lowest is 1 m (Sph measured 1.0, expected 0). The highest still equals the frame's maximum. The check now requires highest == MaxOrbitY and lowest in `[MinOrbitY, MinOrbitY + TargetMargin]`; it still fails if the clamp stops working (a target of -1e6 would show a huge negative).

The "parity drags need a 1600 x 900 view" failure is a run-argument matter (`--resolution 1600x900` before `--path`); not a code problem.

## Result

`editor-gizmo` at 1600x900: exit 0, no failed checks. Godot head 0 warnings. Quick tier run.
