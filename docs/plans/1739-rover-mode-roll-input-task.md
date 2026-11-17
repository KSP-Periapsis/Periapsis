# 1739 task: rover mode Q and E roll through the reaction wheels, and SAS holds the result

Plan: `1739-rover-mode-roll-input.md`. Branch `1739-rover-mode-roll-input`.

## Steps

- [x] Key routing traced: `InputActionCatalog` (Q/E roll, A/D yaw), `FlightInput.ReadKeyboard` (SwapRollYaw false for a rover), `FlightControls.ControlTorque`
  (grounded and wheeled keeps the roll axis). Routing is correct; the fault is in the sim.
- [x] `RoverRollInputTests` (new): the roll reaches the reaction wheels, turns the craft in the first step, draws charge from the pool (idle does not),
  and SAS holds the attitude the roll left.
- [x] Failing before the fix: the wheel-torque test (0 N·m in the force snapshot). Negative control: `sim/` stashed
  (`git stash push -- sim/`), run, popped. The other three pass before and after (guards).
- [x] `DemoFreePlaySession.AttitudeCommandDemanded()`: the rails-entry rule in `StepPowered` and the coasting handoff use it.
- [x] `DemoFreePlaySession.WriteContactResult`: a physics session keeps its last-step readouts (`WithPhysics`).
- [x] Tests pass after the fix: `RoverRollInputTests` 4 of 4.
- [x] Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`), before the last comment-only and test-only edits: Data 1346
  passed, Sim 6187 passed, 1 skipped, both `Passed!` lines. Re-run at the end (see below).
- [ ] Targeted tests: `ControlFacing1738`, `RoverDriving`, `WheelSteering`, `Plane`, `Gimbal`, `Electrical`/`Ec`, `GroundContact`, `Landed`.
- [ ] Build `godot/Periapsis.Godot.csproj` and `sim` with no new warnings.
- [ ] Commit (this branch), squash-merge into `main` from a fresh worktree of `origin/main`, push; merge `origin/main` into
  `experimental-native-modssupport` and push; remove the worktrees.

## Checks

The negative control runs the new tests with the `sim/` change stashed. The turn test is not discriminating on its own (the first-step rate is
0.02 rad/s with or without the fix, because the craft starts in physics); the wheel-torque and charge tests are the ones that fail before.

Limits of the fixture, recorded in the plan: a level rover does not touch down within 40 s, so the test stands the rover on its wheels, and its roll
there is a spin about the vertical that the tyres resist within about twenty steps.

No Godot harness scenario was added: the existing `rover-terrain` and `wheels` scenarios do not report charge or roll torque.
