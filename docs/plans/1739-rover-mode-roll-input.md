# 1739-rover-mode-roll-input.md — Q and E roll a rover through its reaction wheels, and SAS holds the result

**Status:** implemented in branch `1739-rover-mode-roll-input` (2026-11-17); see the task doc for the checks.
**Branch:** `1739-rover-mode-roll-input`
**Fixes:** nothing in known-bugs (no entry for it existed). Follows plan 708 (vessel type decides the layout) and plan 039c (the grounded-and-wheeled split).

## Owner report (2026-11-17, main)

On a rover (rover/steering mode, plan 708: steering follows the vessel type), Q and E do not roll the craft, and SAS and the reaction
wheels cannot be steered. In the original game, with W/S driving and A/D steering the wheels, Q and E still roll through the reaction
wheels, and the rotation keys still command attitude with SAS on (SAS then holds the new attitude). Second report on the same
craft: its four reaction wheels draw no electric charge in rover mode. A reaction wheel draws charge in proportion to the torque it gives,
so zero draw means it never got a command, the same root cause.

## Diagnosis

Key routing is correct. Q and E are `flight.roll_negative` / `flight.roll_positive` (`data/Settings/InputActionCatalog.cs`). In rover
mode the layout stays rocket-style (`PrimaryIsPlane` is false for a vessel of type Rover), so Q and E reach `FlightControls.RollRate`,
and `FlightControls.ControlTorque` / `ControlTorqueInFrame` keep the roll axis for a grounded wheeled craft (`isGroundedAndWheeled`).
The fault is in the sim, in three places, found with a failing test first:

1. **A craft on rails with no throttle is not put into physics by a roll command.** `FlightSession.AdvancePowered` stays on the rails branch when
   `needPhysics = firing` is false, so the control torque (and with it the reaction wheels) is never computed. The rule that already brings a
   rails craft into physics for RCS firing and the atmosphere in `DemoFreePlaySession.StepPowered` did not include an attitude command.
   Code reading only: the test fixture never rests on rails (its craft stays in physics after landing), so no test reproduces this case.
2. **A coasting handoff can run at the end of a turning step.** A landed craft's extra acceleration is near zero, so `FlightSession.TryHandoffToRails`
   can hand a turning craft back to rails, which has no wheel torque to report. Not reproduced by the fixture either.
3. **The ground-contact write clears the step's torques (reproduced).** `DemoFreePlaySession.WriteContactResult` rebuilt the session with
   `FlightSession.FromPhysics`, which zeroes every `Last*` readout (the reaction-wheel torque among them) after the flight step had computed them.
   The force snapshot reads those readouts, so it showed no wheel torque while the wheels turned the craft.

Measured before the fix (`RoverRollInputTests`, a landed four-wheeled rover with one 5 kN·m reaction wheel, roll command 0.5 rad/s): the
controller computes about 900 N·m of roll torque on the first step, the craft turns 0.02 rad/s, and the force snapshot reports 0 N·m. The
electric draw is not zero before the fix in this fixture: it reads the wheel torque before the ground step, and the pool falls during the roll
(0.21 of full drive, about 0.0004 EC per step). The owner's zero draw is therefore not reproduced here; it is probably the rails case of item 1.

## Change

- `DemoFreePlaySession.AttitudeCommandDemanded()`: a rotation command the controller acts on (the roll rate; for a rover pitch and yaw drive the
  wheels and are not attitude commands), or a spin of 1e-6 rad/s or more that SAS still has to damp. With it:
  - the rails-entry rule in `StepPowered` enters physics for it (fix 1);
  - the coasting handoff is skipped while it holds (fix 2).
- `DemoFreePlaySession.WriteContactResult`: a session in physics keeps its last-step readouts (`WithPhysics`), and only a rails session is rebuilt
  with `FromPhysics` (fix 3).

Nothing in the head changes. The keys already reach `SetControls`. SAS hold is the existing `AssistActive` path, which now runs on a landed craft
whenever it has a spin to damp.

## Acceptance

- `RoverRollInputTests` (new, sim): the roll key reaches the reaction wheels; the roll turns the craft in the first step; the roll draws
  charge from the pool and standing still does not; after the roll key is released, SAS stops the craft and holds the attitude the roll left.
- Before the fix (sim changes stashed) the wheel-torque test fails (0 N·m in the snapshot); the turn, charge and SAS tests pass as guards.
  After the fix all four pass.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): both `Passed!` lines, and no new build warnings.

## Known limits

- The fixture stands the rover on its wheels with the nose (the roll axis) up, as `RoverDrivingTests` does, because a level rover does not touch
  down in the fixture within 40 s. A roll there is a spin about the vertical, which the tyres resist within about twenty steps. The test checks
  the response in the first steps, not a sustained turn. A level-roll fixture is left for a later plan.
- No Godot harness scenario was added for this plan. The existing `rover-terrain` and `wheels` scenarios do not report charge or roll
  torque, so the EC draw is checked through the sim pool (`LandedRover_RollDrawsElectricCharge_IdleDoesNot`).
