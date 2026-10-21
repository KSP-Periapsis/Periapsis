# Robotics step 8: performance, determinism and the verification matrix

**Status:** DONE (plan 469, 2026-10-21, [`../469-robotics-08-performance-verification.md`](../469-robotics-08-performance-verification.md)). Roadmap: [`README.md`](README.md). Context: plans 391 and 401 made a 600-part craft run at 60 fps on the pad by caching per part list; robotics must not undo that. Two budgets were not met when it was measured: a moving servo rebuilt every cache that reads poses (+4 to +5 ms a step on 600 parts; plan 474 made them follow a pose change locally, +1.3 to +1.4 ms now, the rest open in [`../known-bugs.md`](../known-bugs.md)), and 192 rotor blades cost 13 to 24 ms a step (open in the same file).

## Budgets (laptop, Low, 1280x720, as in plans 391 and 401) and what was measured

Measured by `tests/Periapsis.Sim.Tests/RoboticsPerf469Tests.cs` (every timing is an A/B against the same craft with its robotic states removed, in interleaved blocks, plus the plan 391 `FrameProfiler` scopes `rob.axes`, `rob.kals`, `rob.servos`, `rob.rotors` and, inside the servo step, `rob.joints`, `rob.repose`, `rob.commit`; the robotics scopes are the reliable numbers on a machine shared with other runs, the A/B totals move by a millisecond or two, and the larger cases by a factor of two, between runs; ranges below are over several runs). The 600-part craft is the benchmark `CPU Test 600 v23_5` with a chain of 20 `hinge_03` and a tank mated at its highest free node through the editor draft (621 parts), never committed (`PERIAPSIS_BENCH_CRAFT`).

| Case | Budget | Measured (plan 469) |
|---|---|---|
| A craft with no robotic part | identical frame cost and identical output to every digit (the invariant) | Met. The 600-part craft holds no servo state and builds no rotor set after 120 steps; harness `launch` of Kerbal X 3896.5029 m, 265.0219 m/s, stage 6, 70 parts; of CPU Test 600 (stage every 2 s) 2587.3252 m, 114.7269 m/s, 35 parts; `ascent` 84180.3885 m, stage 3, 28 parts, equal to its `origin/main` baseline run side by side (the 84134.7908 m of plans 391 and 401 predates later plans) |
| 20 servos, all idle or locked | 0.05 ms per step above the old cost | At the budget: 0.037 to 0.07 ms a step for the robotics code (20 `hinge_03` with states at rest; `rob.joints` 0.03 to 0.06 of it, 2 to 3 us a servo). A step at rest rewrites nothing (the states dictionary and the part list are the same objects over 30 steps) and allocates what the bare craft does (360 against 365 KiB). **Fixed here:** a joint creeping under its load (rates of 1e-8 a second dipping under the rest epsilon now and then) re-posed the whole craft on 189 of 1,200 steps and rebuilt every pose-reading cache with it (919 against 365 KiB a step, +1.5 ms); now 8 of 1,200, all in the first 8 steps |
| One servo moving on a 600-part craft | at most 0.5 ms per physics step for the pose, composite mass and cache | Met for the robotics code: 0.17 to 0.36 ms (joint step 0.05 to 0.10, re-pose 0.04 to 0.16, commit 0.07 to 0.09); all 20 hinges moving 0.21 to 0.48 ms. **Not met for the step as a whole when this step was measured:** the new part list made every cache keyed by it rebuild, +4 to +5 ms and 2.5 MiB a step on 600 parts after plan 468's per-definition reads (+8 to +12 ms and 4.8 MiB before it): cube overrides and enclosures 0.85 to 1.0 ms, drag occlusion 0.8 to 0.9, contact elements, hull points and classification 0.45 each, electrical snapshot 0.4 to 0.5. A 38-part craft paid +0.5 ms. **Plan 474 made the caches follow a pose change locally: +1.3 to +1.4 ms and 0.9 MiB a step**; what is left is in `known-bugs.md` |
| 8 rotors with 24 blades each (192 blades) in flight | blade aero at most 1 ms per step with K = 8 samples; no per-frame allocation | **Not met:** 13 to 24 ms a step over the craft at rest on the current `main` (6.6 to 8.5 ms before plans 463 and 465 put the link's velocity in the flow rule); the rotors' own torque sample is 2.7 to 3.7 ms of it spinning, 0.17 to 0.33 ms at rest. Allocation is 607 KiB a step on 201 parts against 551 at rest (the torque sample's 80 KiB is per spinning step). On the stock crafts the whole rotor step is 0.02 to 0.23 ms (2 to 4 rotors). Open in `known-bugs.md`; the rotor aero belongs to plans 463 and 465 |
| Joint dynamics, 20 servos chain-free | 0.1 ms per step | Met: `rob.joints` 0.03 to 0.06 ms at rest, 0.05 to 0.11 ms moving, inside the figures above |
| A KAL playing | (no budget in the step doc) | 0.002 to 0.024 ms a step for the KAL alone on the 5 stock crafts that hold one (1 to 3 KALs, repeat mode), 0.04 to 0.23 ms for all the robotics code of those crafts (their rotors' blade aero dominates) |
| Saving, resuming | proportional to robotic parts, not to the craft | Met: 20 servo records add 3 KiB to a 319 KiB flight save of 621 parts; write 4 to 8.5 ms with or without, read 14 to 30 ms with or without (the craft's, not the servos') |

## Caches

- Pose cache keyed by `(part list lineage, joint coordinates quantised at the pose tolerance)`; the plan 401 `PartListLineage` is the part-list key, the coordinates are the second. **As built:** the servo rig and the rotor rig are keyed by `PartListLineage.RootOf`, a link snapshot by the list reference, a re-pose by the joint's posed coordinate against its tolerance. The caches that read poses (drag occlusion, enclosures, contact elements, hull points, electrical snapshot) rebuild on every re-pose: the open item above.
- Composite mass properties per link, invalidated by coordinate changes, split, dock or decouple.
- Drag cubes per fraction cached per servo for the quantised fraction (a piston has 3 stored cubes, a hinge 3; the blend is a weighted sum; a quantisation step of 1 % bounds the cache).
- Aero sampling's fixed parallel chunks (plan 391: chunks of 48 parts by index) must see the posed parts and stay deterministic; chunking by part index, not by pose. Checked: two sessions of a moving hinge on 607 parts agree to the bit.
- Allocation: servo records are structs in a sparse dictionary updated in place; the pose cache reuses arrays; the 668 and 1,714 KiB per frame figures of plan 401 are the ceiling to hold. A moving servo on 600 parts allocates 2.5 MiB a step (the rebuilds above).

## Determinism

- Joint state is a function of the command history, the step count and the initial state: no wall clock, no iteration order over unordered sets (servos update in part order).
- Closed-form integrators only; no solver iteration counts that vary with load.
- Rails: documented jump rule (step 4); the test saves on rails and in physics and compares.
- Fixed-chunk parallel aero: results identical across thread counts (plan 391 rule). The check here compares two runs, not thread counts.

## Verification matrix (results)

| Check | Step | Kind | Result |
|---|---|---|---|
| 21 of 21 parts parse, zero unknown keys, limit ordering, node names resolve | 1 | install-backed data test | plan 432, `Robotics432Tests`: 21 of 21 parts and 1 controller, 0 unknown keys, limits ordered, node names resolve 21 of 21; joint geometry from the models 21 of 21 |
| Round trip 220 of 220 crafts unchanged; per-module round trip; kept unknowns | 2 | test | plan 432, `RoboticEditorSave432Tests`: every field, kept unknown fields and nodes, nothing written for an untouched servo; plan 459, `KalInstall459Tests`: the 8 KAL modules of 5 crafts read with 0 dropped and written back to the bit |
| Window rows per module; preview equals pose; mirror and node set | 3 | test and harness screenshot | plan 432, `PartWindowModel` rows and `ServoInstall432Tests`; this plan: harness `editor-robotics` passes (13 posable parts, hinge and piston sliders and buttons, tank moved 2.08 m, preview and sweep leave the draft alone, save, load, launch, KAL line), 0 failures. Mirror inversion and the rotor node-set switch stay open (roadmap section 7) |
| Traverse law, lock, EC stop and restart; CoM and inertia vs brute force; drag blend | 4 | sim test | plan 432, `ServoKinematics432Tests`, `ServoFlight432Tests`, `ServoInstall432Tests`: 90 degrees at 30 deg/s takes 3.0 s to 1e-9; EC at the config rate; the seven drag-cube parts keep their launch cube |
| Momentum, static load, step response, stall, limits, overload event | 5 | sim test | plan 449, `ServoDynamics449Tests`: momentum under 1e-9, `m g r` to 1e-9, overshoot to 1e-5, stall rate to 1e-6, overload once; re-run in this plan after the rest rule changed: 125 robotics tests pass |
| Spool, brake, reaction, thrust within 10 % of the reading, averaging convergence | 6 | sim test and owner reading | plan 458, `Rotor458Tests`, `RotorFlight458Tests`: spool 1.8 s to 90 % of 300 rpm, reaction and momentum to 1e-9, K = 4, 8, 16 within 1 %; the owner reading of the thrust is still wanted (roadmap section 7, item 5), the `[H]` rules named in plan 458 |
| Program round trip, evaluation, modes, lag, action groups | 7 | sim test | plan 459, `Kal459Tests`, `KalInstall459Tests`: round trip to the bit, once, repeat and ping-pong equal small and large steps, lag, `SequenceForwardAction` on Custom01 plays; the 5 stock crafts played through (76 of 76 tracks); harness `kal` 38 of 38 steps at 1280x720 and at 1920x1080 |
| Stock crafts bit-identical (Kerbal X launch 3896.5029 m, ascent, CPU Test 600 launch 2587.3252 m) | every step | regression | this plan: launch 3896.5029 m and 2587.3252 m identical; ascent 84180.3885 m identical to the `origin/main` baseline (see the budget table) |
| Save/resume mid-motion bit-equal | 4 to 7 | test | plans 449 and 458 (`A_save_and_resume_in_the_middle_of_a_swing...`, `A_rotor_saved_in_mid_spin_resumes_to_the_bit...`), 459 (a KAL saved mid-play matches the straight run to 1e-9); this plan adds two runs of a moving hinge on 607 parts equal to the bit |
| Frame budgets above | 4 to 6 | harness profiler | this plan, `RoboticsPerf469Tests` with the `FrameProfiler` scopes (the table above); two budgets open |
| Install-backed tests actually ran (the `no reference install` note absent) | every step | process rule (AGENTS.md) | this plan: `PERIAPSIS_KSP_INSTALL` set for every run; the run prints no `no reference install` note |

## Harness

The roadmap's single `robotics` scenario became two (plans 432 and 459): `editor-robotics` (a pod with a hinge and a piston in the editor, saved, loaded, launched, moved, locked, a KAL played) and `kal` (the stock Rotodyne's KALs in flight, the KAL window's lanes and key frames, playback, play through). Both write temp saves roots only and pass (see the matrix). The per-step numbers of this plan are in `RoboticsPerf469Tests`, run with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_BENCH_CRAFT`.

## Owner reading list (needed before the `[H]` marks can go)

The seven observations of the roadmap section 7. A step ships with its `[H]` rules named in its Outcome; a later reading changes a constant, not a design.
