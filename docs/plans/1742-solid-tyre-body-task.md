# 1742 task: a rolled rover rests on its tyre body

Plan: `1742-solid-tyre-body.md`. Branch `1742-solid-tyre-body`. Uncommitted; the orchestrator reviews before any commit.

## Steps

- [x] Tyre body in the hull: `Data/Parts/TyreFaces.RimPoints`, `DemoFreePlaySession.AddTyreBodyPoints` / `TyreBodyPoints` (craft and left craft), part-id owners (`WheelOwners`, `HullOwners`).
- [x] Tyre body weight: `GroundContactDynamics.TyreBodyWeights` (tilt 30 to 40 degrees, handover over 1 cm of compression), gate in `HullContacts`.
- [x] Weight-0 tyre points not cast; `HullPlaneCache` keyed on the active points (`SameActive`).
- [x] Centre cast at the tyre's centre (`TyreCentreMetres`).
- [x] Continuous shoulder blend tried and refuted (point, normal, depth, and tilt-gated variants): numbers in the plan's "Refuted" section. Its code is removed; the pick of plan 1737 stays, with the centre cast and the tyre body.
- [x] Temporary bisect switches (`P1742Toggles`) removed.
- [x] Targeted tests: `LeftCraftWheels607Tests`, `RoverSuspension341Tests`, `TyreShoulderContactTests` 27 of 27; with the hull tests 60 of 60.
- [x] Upright driving vs `origin/main` (scratch probe, removed): all six measures within 2 % (largest: +1.9 % stop distance, +0.4 % scaled by speed squared).
- [x] Cost, branch vs `origin/main`, alternating 3 times: rest +19 % (0.871 to 1.038 ms), driving +6 % (0.710 to 0.751 ms). Before the weight-0 skip it was 10.5 ms at rest (one run).
- [ ] Harness screenshot of a rolled rover: not taken (no rolled-rover scenario in the Godot harness; `GODOT_BIN` not known in this worktree).
- [x] Quick tier: `Periapsis.Data.Tests` 1346 of 1346 passed; `Periapsis.Sim.Tests` 6197 passed, 1 skipped (`ModCompatibilityDocTests`), 0 failed.
- [x] Install-backed wheel, rover, tyre, leg, ground and hull classes: 501 passed, 0 failed, 1 skipped.
- [x] `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- [x] Plan and task docs written.

## Open points

- Thin the rim points (404 for four wheels, about 101 a wheel) to cut the rest cost; a 40-point rim keeps the sag under 2 mm on a 0.5 m wheel. Needs its own check of the rolled tests.
- The owner's "lift off while rotating about the centre of mass" case (a high centre of mass after a hard turn) is not in this branch.
- The Godot screenshot (see above).

## Checks

Commands ran with `PERIAPSIS_KSP_INSTALL` set explicitly to the reference install (read only). The `origin/main` comparison used a detached worktree at `55e6299b`, removed after the runs.
