# 465-helicopter-liftoff.md - The stock helicopter lifts off: a KAL's play head follows its control axis

**Status:** DONE (2026-10-21). Shared `sim/` rule (Unity frozen, ADR-017) and a Godot harness check. **Branch:** `465-helicopter-liftoff`. Follow-up to plan 463, which found the stock `Val-Thopter` did not lift off in 30 s on the runway.

## Goal

The stock helicopter takes off with the controls the original uses: its description says "Custom 1 to activate engines, Main throttle to control lift/blade pitch".

## Problem

- Rotors: not the cause. The craft saves `servoMotorIsEngaged = True` and `rpmLimit = 460` on all four rotors (plan 463's "saved with the motor off" was wrong for this craft; only two rotor engines in other crafts are saved off), so they spin from the start, and `Custom 1` is only the motor toggle. Wheels and brakes: not the cause either (the craft lifts once the blades pitch).
- Cause: the blades' pitch. The helicopter's four blade groups are driven by a KAL (`ModuleRoboticController`) whose `deployAngle` tracks have key frames 0 degrees at 0 s and 20 degrees at 1 s, and whose `AXISGROUPS` node binds the play head, `sequencePosition { axisGroup = MainThrottle }` (`[C]`, saved in the install's craft). Only the `CONTROLLEDAXES` were read; `AXISGROUPS` was kept as text, so no axis ever moved the play head, the blades stayed at pitch 0 and the thrust was 244 N against 8280 N of weight.
- The same binding is saved on 5 crafts: `MainThrottle` (Val-Thopter, seahawk, quad taxi, rover), `Yaw` and `TranslateZ` (rotodyne).

## Solution

`sim/Robotics/KalAxisBinding.cs` reads the play head's axis group from the program's kept text and maps an axis value to a play head position. `DemoFreePlaySession.StepKals` sets the play head of a KAL that is not playing to that position and has the values written (once at the start too). Mapping `[H]`: the throttle (0 to 1) spans the program's length, a signed axis (-1 to 1) spans it with its middle at half. A playing KAL keeps playing as it was.

## File changes

| File | Change |
|---|---|
| `sim/Robotics/KalAxisBinding.cs` | New: read the axis group, read the axis value, map to a position |
| `sim/Presentation/DemoFreePlaySession.Kal.cs` | `StepKals` follows the bound axis |
| `tests/Periapsis.Sim.Tests/KalAxis465Tests.cs` | New: the saved form, the mapping, the stock helicopter in the air |
| `docs/39-robotic-parts.md`, `docs/plans/known-bugs.md` | What is still not read; the tumble after lift-off |

## Outcome

Install-backed test: at throttle 0 the four rotors give 244 N, at throttle 1 11960 N, 1.44 of the weight (8280 N), blade pitch 0.33 of the range. `-harness launch -site runway` with the Val-Thopter: before, 0.85 m and no lift in 30 s; now it climbs to 78 m in about 5 s, then pitches and falls (the new known-bugs entry: the rear rotors' thrust moment, `[H]`). Not done: the rotor `rpmLimit` and `servoMotorLimit` bindings on `MainThrottle` (stock propeller plane) and the blade `deployAngle` binding on `TranslateZ` (seahawk).
