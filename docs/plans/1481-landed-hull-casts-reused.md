# Plan 1481: a landed craft's hull casts were made again every step

**Branch:** `1481-mk3b-frame-cost`. **Follows:** 1478 (RCS emitters), which left `command-25-1` at 8.6 ms against 6.9 ms for `mk1pod_v2`.

## 1. Problem

Owner: the Near Future Mk3B pod `command-25-1` still costs more per frame than a stock pod (300 to 200 fps on a fast rig) after plan 1478.

## 2. Cause

Not the pod's modules. Per-scope means over three alternating `pad-idle` runs (one part, `PERIAPSIS_FRAME_PROF=1`, quality 0, no fps cap) show the one scope that differs by more than a third of a millisecond is the ground-contact solve, `gc.solve` (`GroundContactDynamics.CastHullPlanes`): one terrain or site cast for each hull point that can reach the ground, every physics step, even for a craft standing still. A stock pod has 31 hull points and 22 casts (1.25 ms of a 6.5 ms frame); the Mk3B has 41 points and 29 casts (1.77 ms), because its rounder mesh has more extreme points. The cast costs 50 to 60 microseconds, so the cost follows the number of hull points of any part with a round mesh, and every landed craft pays it. Light (`pp.lights` +0.03 ms), the heat-ratio map (+0.05 ms) and the part pose (+0.03 ms) are the rest of the pod's own extra, each small and not changed here. The "8.6 vs 6.9" of plan 1478 was within the run-to-run spread (the same pod measured 5.8, 7.1 and 9.7 ms in three runs on a shared machine).

## 3. Fix

`GroundContactDynamics.HullPlaneCache` (held by the session, passed to `Step`) keeps the planes of the last cast and serves them while the same hull point list is in use, the craft is within 0.5 mm and 6e-5 rad of where they were cast, moves slower than 0.02 m/s, the per-point probes are the same ones, and fewer than 10 steps have passed since the cast. Anything else casts again. A craft that moves (lift-off, a slide) or is handled (a new part list) never reuses. `AGENTS.md` "Presentation performance" gains the owner's rule: per-frame CPU cost in ms against a stock baseline, per-part per-frame work is a bug unless it must run.

## 4. Measurements

`-harness pad-idle`, mod copy as install, `frameTimeMeanMs`, three runs each, alternating, same worktree build (instrumented laps only differ):

| Craft | Before (3 runs, mean) | After (3 runs, mean) | `gc.solve` before / after |
|---|---|---|---|
| `mk1pod_v2` | 6.50 (6.9, 6.1, 6.5) | 5.30 (4.6, 5.9, 5.4) | 1.25 / 0.17 ms |
| `command-25-1` | 7.53 (9.7, 7.1, 5.8) | 5.32 (5.1, 5.2, 5.7) | 1.77 / 0.18 ms |
| `command-ppd-1` | 7.53 (7.9, 7.9, 6.8) | 6.02 (4.7, 8.0, 5.4) | 1.34 / 0.15 ms |

The pad altitude at the end of each run is identical before and after (6.2797, 6.4112, 6.5473 m). The frame mean carries 1 to 3 ms of noise from other work on the machine; `gc.solve` is the stable number. Parts sharing the cause: every craft in ground contact with a hull (all of them standing on the pad or the ground).

## 5. Tests

`GroundContactDynamicsTests.Resting_hull_reuses_its_casts_and_ends_where_the_uncached_solve_does` (reuse over 200 of 400 steps, same rest position within 1 mm) and `Moving_hull_casts_every_step`.

## 6. Open

The rest of the Mk3B pod's own extra is about 0.15 ms (lights, heat map, pose); the heat-ratio map is built every frame (`Boot.cs` `HeatRatios`) and could be kept per readout list.
