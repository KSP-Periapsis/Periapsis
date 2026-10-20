# Robotics step 8: performance, determinism and the verification matrix

**Status:** PLAN (cross-cutting; each step carries its own share). Roadmap: [`README.md`](README.md). Context: plans 391 and 401 made a 600-part craft run at 60 fps on the pad by caching per part list; robotics must not undo that.

## Budgets (laptop, Low, 1280x720, as in plans 391 and 401)

| Case | Budget |
|---|---|
| A craft with no robotic part | identical frame cost and identical output to every digit (the invariant) |
| 20 servos, all idle or locked | 0.05 ms per step above the old cost (one coordinate check per servo) |
| One servo moving on a 600-part craft | at most 0.5 ms per physics step for the pose, composite mass and cache; the pose cache re-poses the moving subtree only |
| 8 rotors with 24 blades each (192 blades) in flight | blade aero at most 1 ms per step with K = 8 samples; no per-frame allocation |
| Joint dynamics, 20 servos chain-free | 0.1 ms per step |
| Saving, resuming | proportional to robotic parts, not to the craft |

Measurements use the plan 391 `FrameProfiler` and the plan 401 hitch log; the numbers are recorded in each step's Outcome with the machine.

## Caches

- Pose cache keyed by `(part list lineage, joint coordinates quantised at the pose tolerance)`; the plan 401 `PartListLineage` is the part-list key, the coordinates are the second.
- Composite mass properties per link, invalidated by coordinate changes, split, dock or decouple.
- Drag cubes per fraction cached per servo for the quantised fraction (a piston has 3 stored cubes, a hinge 3; the blend is a weighted sum; a quantisation step of 1 % bounds the cache).
- Aero sampling's fixed parallel chunks (plan 391: 128 plus parts) must see the posed parts and stay deterministic; chunking by part index, not by pose.
- Allocation: servo records are structs in a sparse dictionary updated in place; the pose cache reuses arrays; the 668 and 1,714 KiB per frame figures of plan 401 are the ceiling to hold.

## Determinism

- Joint state is a function of the command history, the step count and the initial state: no wall clock, no iteration order over unordered sets (servos update in part order).
- Closed-form integrators only; no solver iteration counts that vary with load.
- Rails: documented jump rule (step 4); the test saves on rails and in physics and compares.
- Fixed-chunk parallel aero: results identical across thread counts (plan 391 rule).

## Verification matrix

| Check | Step | Kind |
|---|---|---|
| 21 of 21 parts parse, zero unknown keys, limit ordering, node names resolve | 1 | install-backed data test |
| Round trip 220 of 220 crafts unchanged; per-module round trip; kept unknowns | 2 | test |
| Window rows per module; preview equals pose; mirror and node set | 3 | test and harness screenshot |
| Traverse law, lock, EC stop and restart; CoM and inertia vs brute force; drag blend | 4 | sim test |
| Momentum, static load, step response, stall, limits, overload event | 5 | sim test |
| Spool, brake, reaction, thrust within 10 % of the reading, averaging convergence | 6 | sim test and owner reading |
| Program round trip, evaluation, modes, lag, action groups | 7 | sim test |
| Stock crafts bit-identical (Kerbal X launch 3896.5029 m, ascent 84134.7908 m, CPU Test 600 launch 2587.3252 m) | every step | regression |
| Save/resume mid-motion bit-equal | 4 to 7 | test |
| Frame budgets above | 4 to 6 | harness profiler |
| Install-backed tests actually ran (the `no reference install` note absent) | every step | process rule (AGENTS.md) |

## Harness

A `robotics` scenario in the Godot harness (temp saves root, never the owner's saves): pad scene with a hinge arm, a piston crane, a rotor craft; script steps (move target, lock, play KAL, spin rotor); outputs coordinates, poses, CoM, loads, thrust and frame time as text lines the test compares against stored expectations.

## Owner reading list (needed before the `[H]` marks can go)

The seven observations of the roadmap section 7. A step ships with its `[H]` rules named in its Outcome; a later reading changes a constant, not a design.
