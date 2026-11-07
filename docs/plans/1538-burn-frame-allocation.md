# Plan 1538: allocation of the launch as played (stage stack, collision boxes)

**Branch:** `1538-burn-frame-allocation`. **Status:** implemented. **Follows:** plan 1504 (burn allocation: 4.2 MB to 0.58 MB a frame for a clamp-held pad burn) and plan 1487's remaining-allocation note.

## Goal

Owner: performance that keeps fidelity is a go. Plan 1504 already removed the drains, thruster groups, render parts and mode reads, so the note "4.3 MB a frame" in AGENTS.md was stale for a pad burn. The pad burn
is not the flight, though: `-harness launch` with `PERIAPSIS_LAUNCH_STAGE_EVERY=2 PERIAPSIS_ASYNC_ANALYSIS=1` (the flight as played, stages dropping and burning beside the stack) still allocated about 2.1 MB a frame.

## 1. Where it went (KiB a frame, whole 900-frame run, baseline `origin/main`, `PERIAPSIS_FRAME_PROF=alloc`)

Total 2147 to 2230. `nb.collisions` 798 (part boxes of the primary built again for every piece in reach, in a list that grew by doubling), `capture-frame` 289, `nb.step-debris` 224, `hud.landing-aids` 190 to 223
(256-sample path walk, two dictionaries per sample, every 0.4 s), `pose-nodes` 162, `db.integrate` 141, `hud.stage-stack` 124 (the whole 600-part grouping rebuilt every frame of a burn, because the tank signature changes), `aero.sample` 108.

## 2. Fixes

1. `StageStack.BuildStageStack`: the per-stage grouping of a part list is kept per list (`GroupByStage`; valid for the same catalogue and decoupler and parachute name sets by value); lit and burning counts are read live
   per frame; `BuildIconGroups` has no dictionary, LINQ or closure (first-seen order, stable insertion sort by kind: the same rows). The session builds the parachute name set once per table.
2. `VesselCollisionShape.PartBoxes` sizes its list once; `DemoFreePlaySession.CollisionBoxesOf` keeps its last four answers by (part list, attitude bits), so the primary's boxes are built once for all pieces in reach.
3. Test: `StageStackGroupingTests` (lit/burning follow a reused list; an equal fresh name set serves the same rows and a changed one is not stale; icon group order).

## 3. Not done, with the number

`hud.landing-aids` 190 to 223 KiB (the prediction samples 256 points and `BodyPropagator.ComputeAll` makes two dictionaries each; a shared API), `capture-frame` 289 (debris pieces' render parts change as they burn),
`nb.step-debris`/`db.integrate`/`aero.sample` (about 470 together, the aero sampler's per-call lists for each burning piece), `pose-nodes` 162 (godot head).

## Outcome

Baseline is a worktree of `origin/main`, branch is this one, run in turn (`-harness launch`, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_LAUNCH_STAGE_EVERY=2`, `PERIAPSIS_ASYNC_ANALYSIS=1`, 900 frames of 1/30 s, fresh temp saves and settings).

| Measure (a frame, whole run) | Baseline | Branch |
|---|---|---|
| Allocated (KiB) | 2230, 2147 | **1763** (-18 to -21 %) |
| `nb.collisions` (KiB) | 798 | **478** |
| `hud.stage-stack` (KiB) | 124 | **42** |
| Collections gen0 / gen1 / gen2 in 900 frames | 670 / 136 / 10 | 614 / 129 / 10 |
| `hud.stage-stack` (ms), two runs each | 0.73, 0.51 | 0.38, 0.41 |
| `nb.collisions` (ms) | 4.21, 2.78 | 2.76, 2.83 |
| `session-step` (ms) | 15.0, 9.8 | 10.9, 11.8 |

The milliseconds of the whole step are inside the noise of this machine (two baseline runs differ by 50 %); only the stage stack's own time is clearly lower. Physics unchanged: CPU Test 600 launch (stage every 2 s) ends at 2525.2172 m,
111.4847 m/s on baseline and branch (the documented 2551.73 m is not reproduced by this baseline on this machine either); Kerbal X launch 3887.1957 m, 264.7869 m/s on both.

Tests: quick tier Data 1302 passed (4 skipped), Sim 5780 passed (3 skipped); the stage, large-craft, collision, debris, part-box, separation and staging classes (248, install set) passed. `godot/` and the solution build with 0 warnings.
