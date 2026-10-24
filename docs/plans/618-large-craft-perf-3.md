# 618-large-craft-perf-3.md - a 600-part craft, part three: the stage press's hull, per-part writes, the wake shadow (shared `sim/` and the Godot head)

**Status:** DONE (2026-10-24). Shared `sim/` and the Godot head (the Unity head is frozen, ADR-017). Branch `618-large-craft-perf`.
**Fixes:** the "Large craft: what is left after plan 401" entry of `known-bugs.md`, rewritten to what is still open (the stage press of 69 to 134 ms, the contact classification of 36 to 82 ms on a press, and the per-part posing are out of it).

## Problem (owner)

The entry said a stage press of the 600-part benchmark craft (`tools/bench/CPU Test 600 v23_5.craft`) was 70 to 80 ms and the contact classification 0.3 to 1.2 ms of it. Plans 572 to 610 (thermal, plumes, debris spin, mach effects, left-craft physics, plan 541's mesh points) may have added per-part per-frame work: measure, find the biggest scopes, cut them, change no behaviour (the reference launch stays 2587.3261 m, 114.7266 m/s vertical, a stage every 2 s).

## Method

`PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_ASYNC_ANALYSIS=1`, `-harness pad-idle` and `-harness launch` with `PERIAPSIS_LAUNCH_STAGE_EVERY=2`, 1280x720, `--audio-driver Dummy`, a fresh `-saves`, `-content-settings` and `-game-settings` each run. Baseline: a worktree of `origin/main` with only the profiler additions below, run alternately with the branch. The laptop was shared with other agents (CPU 30 to 65 % busy before a run), so the pairs are what compares and the ratios are the finding.

New instruments (profiler only, no behaviour): `LapSet` (laps of a loop that runs 600 times a frame are kept per slot and given to the profiler once a frame; a `FrameProfiler.Lap` by name is six dictionary updates), `PERIAPSIS_PART_LAPS=1` (the per-part laps of `VesselNodes.Update` run only then; they added 1 to 2 ms to the frame and made the posing look three times dearer than it is), `db.*` (a debris piece's bubble step) and `ts.*` (the thermal snapshot) scopes.

## Diagnosis

The profile's press table (`profileHitches`, `profilePresses`) of `origin/main`: the press frames of 82 to 138 ms had **`pw.classify` 36 to 82 ms**, all of it `cl.hull-points` (`RefreshHullPoints`): a new part list of another lineage (a stage press takes parts away) built the hull's `SupportPointCache` from scratch, and since plan 541 each part contributes the hundreds of points of its drawn mesh, scanned for each of 50 directions (about 3 million dot products). The entry's 0.3 to 1.2 ms was the box corners before plan 541.

Steady frames (launch, script ms a frame): the debris physics is 25 pieces (565 parts) a frame at about four sub-steps each, `aero.sample` 105 calls and 3 to 4 ms (the drag cube and body lift of a part, about 1.2 microseconds a part and call: physics, not bookkeeping); `others-update` 1.0 to 1.8 (the debris vessels' per-part posing), `vessel-update` 0.9 to 1.5, the HUD 0.9 to 1.6, 1 MB of garbage a frame (garbage collections of 2 to 8 ms land on press frames).

## Changes

1. **`SupportPointCache` keeps the best corner per part and direction, and a cache can be built from the one before it** (`sim/Physics/SupportPointCache.cs`, `new SupportPointCache(..., previous)`; `RefreshHullPoints` passes the old cache). A part that is still in the list with the same name, variant and pose (bit for bit) and the same counting takes its per-direction bests; only the parts that are new or moved scan their corners, and the block bests are taken over the parts (50 directions x 600 parts), not the corners. The winner is the first best of the first bests: the same corner as one scan of every corner in order, so the points equal a build from scratch to the bit (tests: removed runs of parts, moved parts, with and without mesh points, other extents take nothing).
2. **`WakeShadow.Compute` reads each part's place, distance along the flow and radius once per part**, not once per pair (360,000 pair tests per press and per degree the flow turns): the same arithmetic in the same order, the same factors.
3. **A nozzle that draws nothing leaves its exit and direction to be worked out when read** (`PlumeNodes.Plume.ExitWorld/ExhaustWorld`, `RefreshExit`): an idle engine read four node transforms from the engine every frame for a jet's shimmer that only a running jet uses. The tube's visibility is written when it changes without reading it back.
4. **A packed parachute writes its visibility and rest transform once** (`ChuteNodes`: every write of a node notifies the nodes under it), the airflow every canopy trails along is worked out once per vessel and frame, and the root's position is read once for all the plumes of a vessel.

## Outcome (laptop, Low, 600-part craft, `origin/main` worktree against the branch)

| | before | after |
|---|---|---|
| launch distance, vertical speed | 2587.3261 m, 114.7266 m/s | 2587.3261 m, 114.7266 m/s (every run) |
| stage press frames, wall (first four presses; two pairs) | 134 / 91 / 125 / 82 and 98 / 84 / 99 / 69 ms | 37 / 32 / 34 / 40 and 45 / 47 / 41 / 38 ms |
| later presses (901 to 1141) | 55 to 60 ms | 25 to 37 ms |
| `pw.classify` on a press | 36 to 82 ms | 0.6 to 2 ms |
| `cl.hull-points`, whole 30 s launch | about 400 ms | 34 to 49 ms |
| frames over 50 ms after the warm-up (launch) | 8, 6, 5 | 2, 1, 1 |
| worst frame after the warm-up | 190, 125, 88 ms | 99, 84, 98 ms (the first debris impact: 70 to 140 ms) |
| launch, script ms a frame (pairs) | 12.2, 11.1 | 10.0, 10.8 |
| launch, wall ms a frame (pairs) | 23.4, 21.5 | 19.3, 21.1 |
| pad idle, `vessel-update` / `pose-nodes` (quiet pair) | 2.51 / 3.82 ms | 1.85 / 3.01 ms |
| `ts.wake`, whole 30 s launch (two runs) | 166 ms | 81 ms |

A second pad pair ran while the machine was loaded (13.9 against 12.3 ms) and says nothing; the steady-frame gain of the per-part changes is 0.3 to 0.7 ms of 10 to 12.

## Not done

- Caching the aero sampler's per-part lookups per occlusion record (about a fifth of `aero.sample`, 0.7 ms in the launch): `DragOcclusionState.Update` builds a record over dictionaries it mutates in place, so a cache keyed by the record could answer from before an update.
- The garbage (1 MB a frame): the frame snapshot (270 KiB: a record per part per frame), the landing aids' recomputation (1.6 MB and 3.7 ms every 0.4 s of real time, also while climbing through the air), the HUD.
- The first debris impact's frame, the collision spheres of a new list (4.5 ms on the first press), the owner's desktop (not measured).
