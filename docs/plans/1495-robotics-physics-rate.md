# Plan 1495: moving robotics raise the physics rate

**Branch:** `1495-robotics-physics-rate`. **Status:** implemented (owner approved 2026-11-06).

## Goal

Owner: moving any robotics must temporarily raise the physics rate. At the 10 Hz low rate a servo re-poses the parts it carries in 0.1 s steps, which looks choppy (plan 1494, "Not done").

## Design

- `PhysicsRateReason.Robotics` (256) and `PhysicsRateInputs.RoboticsMoving`; `PhysicsRateSelector.Reasons` maps one to the other. Same governor: up at once, down 3 s of real time after the last moving step.
- The flag is read, not scanned. `StepServos` (kinematic path) sets `_servoMovedInStep` when a joint ran (`step.Moving`); `StepServosDynamic` sets it when any joint has a rate or was driven at a speed (`anyRate || result.Speed > 0`); `StepRotors` sets `_rotorSpinningInStep` from its existing `anySpin`. Each is cleared at the head of its step, so a session without servos or rotors reads two false booleans. `ReadPhysicsRateInputs` ORs them. `ResetRateTracking` clears them.
- Every pose-driving path in the session goes through `StepServos`/`StepServosDynamic` (the only callers of `CommitFreshPrimaryParts(..., posesChanged: true)`), so a servo moving a subtree is covered; a deploying part's animation is presentation only and has no sim path to read.
- A rotor spinning at a steady rate keeps the high rate (owner listed rotors; the cost is the same per-tick re-pose of blades and the gyroscopic exchange).
- Latency: the flag is set by a tick, so after a command the first tick may still run at the low rate (up to 0.1 s), then the rate is high.

## Tests

`DynamicPhysicsRateTests.Each_trigger_alone_gives_its_reason` (Robotics case); `DynamicPhysicsRateFlightTests.A_hinge_swinging_in_vacuum_keeps_the_high_rate_and_the_rate_drops_three_seconds_after_it_stops` (200 km circular orbit, low after 4 s, high with reason Robotics while the hinge swings, still high 2.2 s after it stops, low 1.5 s later).

## Files

`sim/Presentation/PhysicsRate.cs`, `DemoFreePlaySession.PhysicsRate.cs`, `.Servos.cs`, `.ServoDynamics.cs`, `.Rotors.cs`; tests above and `ServoFlight432Tests` (fixture members made `internal`); `AGENTS.md`, `docs/00-project-plan.md`.

## Outcome (2026-11-06)

Built as above: quick tier and targeted tests green, 0 new build warnings (see the hand-back for counts). The hinge test shows the rate high with reason Robotics while the joint moves and low 3 s after it stops.
