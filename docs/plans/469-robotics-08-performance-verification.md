# 469-robotics-08-performance-verification.md - Robotics step 8: performance and verification

**Status:** DONE (2026-10-21). Shared `sim/` and the Godot head's harness (Unity frozen, ADR-017). **Branch:** `469-robotics-08`. Roadmap: [`robotics/README.md`](robotics/README.md), step doc [`robotics/08-performance-and-verification.md`](robotics/08-performance-and-verification.md). Builds on plans 432, 449, 458, 459 (steps 1 to 7), 463, 465 and 467 (rotor follow-ups, the helicopter, axis bindings) and 468 (per-definition reads in the stage press). Numbered 469 because 466 to 468 were taken while it ran.

## Goal

Know what servos, rotors and the KAL cost per physics step on the install's own robotics crafts and on the 600-part benchmark craft, fix what is over budget, and fill in the step doc's verification matrix with results, so the roadmap can be closed.

## Problem

The step doc listed budgets and a matrix and nothing had been measured against them: steps 4 to 7 each said "budgets are step 8". The questions: does a craft with no robotic part still cost and read exactly what it did; what do 20 servos at rest, one moving servo on 600 parts, 192 blades and a playing KAL cost; do saving and resuming scale with the robotic parts.

## Solution

- **Measure** (`tests/Periapsis.Sim.Tests/RoboticsPerf469Tests.cs`, install-backed, prints numbers, asserts loose ceilings because a wall clock is not a unit test): the 6 install crafts that use robotics (idle, servos moving, rotors spinning, KAL playing), the benchmark craft with a chain of 20 hinges mated at its highest free node through the editor draft (idle with 20 states, one hinge moving, all moving; save and read of the flight save), a craft of 8 rotors with 24 blades, and the zero-work invariant on the unmodified benchmark craft. Every A/B is against the same craft with its robotic states removed, in interleaved blocks; the budgets are judged on the `FrameProfiler` scopes of the robotics code.
- **Scopes** (`DemoFreePlaySession.cs`, `DemoFreePlaySession.ServoDynamics.cs`): `rob.axes`, `rob.kals`, `rob.servos`, `rob.rotors` around the four steps and `rob.rig`, `rob.joints`, `rob.repose`, `rob.commit`, `rob.reaction` inside the servo step, so `PERIAPSIS_FRAME_PROF=1` shows them in the harness JSON. A scope is one static flag test when off.
- **Fix** (`DemoFreePlaySession.ServoDynamics.cs`, `RestCatchUpRate`): the step that poses a joint exactly where it comes to rest fired whenever a joint's rate dipped under 1e-12, which a joint creeping under a steady load (rates near 1e-8 a second) does now and then. With 20 hinges standing on the 600-part craft that re-posed the whole craft on 189 of 1,200 steps and rebuilt every pose-reading cache each time. The rest pose now needs the joint to have been moving at 1e-6 (degrees or metres a second) or more the step before; a creeping joint is posed again when it has moved by the pose tolerance, as before.
- **Verify**: harness runs on the plan's list, the whole test suite once, the matrix filled in with results.

## File changes summary

| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/DemoFreePlaySession.ServoDynamics.cs` | Modify | rest catch-up needs a real swing before it; scopes |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | `rob.*` scopes around the axis, KAL, servo and rotor steps |
| `tests/Periapsis.Sim.Tests/RoboticsPerf469Tests.cs` | New | the measurements, the zero-work checks, the two-run determinism check |
| `docs/plans/robotics/08-performance-and-verification.md`, `robotics/README.md` | Modify | status, measured budgets, the matrix with results |
| `docs/plans/known-bugs.md` | Modify | two open items with their numbers |
| `docs/00-project-plan.md` | Modify | roadmap entry |

## Verification

| Check | Result |
|---|---|
| Zero work without robotics | the 600-part craft holds no servo state and builds no rotor set after 120 steps; harness `launch` of Kerbal X 3896.5029 m, 265.0219 m/s, stage 6, 70 parts and of CPU Test 600 (stage every 2 s) 2587.3252 m, 114.7269 m/s, 35 parts; `ascent` 84180.3885 m equal to the same run on `origin/main` |
| 20 servos at rest | 0.037 to 0.07 ms a step in the robotics code (budget 0.05), no rewrite of the states or the part list over 30 steps, 360 against 365 KiB a step |
| The creep fix | re-posed steps with 20 hinges at rest: 189 of 1,200 before, 8 of 1,200 after (all in the first 8 steps); the robotics tests (`Servo`, `Kal`, `Rotor`, `Robotic`, `Joint`: 125) pass with the new rule |
| One hinge moving on 600 parts | robotics code 0.17 to 0.36 ms (budget 0.5); the step as a whole +4 to +5 ms and 2.5 MiB after plan 468 (open) |
| 192 blades | 13 to 24 ms a step on the current `main` (budget 1.0; open) |
| Saving | 20 servo records add 3 KiB to a 319 KiB flight save |
| Determinism | two sessions of a moving hinge on 607 parts, stepped in turns, agree on position, velocity, the hinge's state and every part's pose to the bit |
| Harness | `editor-robotics` passes (0 failures); `kal` 38 of 38 steps at 1280x720 and at 1920x1080 |
| Suite | on the squashed tree: Data 1,396 of 1,396 and Sim 4,576 of 4,576 passed, the two `Passed!` lines, `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_BENCH_CRAFT` set (no `no reference install` note); `sim` builds for net8.0 and netstandard2.1, `godot` builds |

## Risk / trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The rest rule leaves a joint that decays smoothly posed up to the tolerance (0.0057 degrees, 10 micrometres) from where it stopped | Low | invisible; a swing that ends by command still ends exactly (rate 0 the step it arrives, the step before above 1e-6) |
| Wall-clock numbers move with the machine (other runs share it) | Medium | the budgets are judged on the profiler scopes of the robotics code; ranges over several runs are reported, the asserts are loose |

## Not done

The two budgets that are not met are open in `known-bugs.md` with numbers and directions: a moving servo's rebuild of every pose-reading cache (+4 to +5 ms on 600 parts), and the rotor blade aero. Both sit in code other work owns now (the stage press's per-part caches, plans 456 and 468; the rotor aero of plans 463 and 465), so this plan measured and did not touch them.

## Outcome

See the merge report. The roadmap (steps 1 to 8) is complete; its open items are the owner observations of `robotics/README.md` section 7 and the two entries in `known-bugs.md`.
