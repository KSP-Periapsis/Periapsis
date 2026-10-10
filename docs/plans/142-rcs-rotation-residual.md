# 142-rcs-rotation-residual.md — Rotation by RCS: measure the translation it leaves

**Status:** DONE (2026-10-10). The rotation residual is computed and applied, now also from a coasting craft (RCS force
in orbit took no effect on rails). Smoke puffs and the translation feel check stay open.
**Branch:** `142-rcs-rotation-residual`
**Narrows:** known-bugs "Plan acceptance boxes left unchecked" (plan 029: the residual-translation box, and the
"rotation doesn't drift the craft off course" flight check).

## Goal

Plan 029 left one testable box open: "rotation thrusters produce measurable residual translation". A rotation command
fires the thrusters that make torque. With an off-centre CoM or an asymmetric layout their forces do not cancel, and the
craft drifts. That drift must be computed (not dropped) and must be zero for a symmetric layout.

## Solution

1. Read how a rotation command's RCS force reaches the integrator (`FlightControls`: `RcsThruster`, the torque path,
   `TranslationForce`; `FlightSession` / the session step). Record whether the net force of rotation firing is applied.
   If it is dropped, that is a defect: apply it.
2. Tests:
   - a symmetric four-block layout around the CoM under pure pitch, yaw or roll: net force ≈ 0 (state the tolerance);
   - the same layout with the CoM moved along the stack axis: pitch gives a measurable net force, with sign and
     magnitude checked by hand;
   - the force reaches the vessel's velocity in a session step (or the flight-session step).
3. Harness `RcsRotationDrift(string axis, double seconds)`: in orbit (or wherever it is), RCS on, stability assist
   off, hold a full rotation command about pitch, yaw or roll for `seconds`. Report Δv (m/s, in the vessel frame),
   the angular rate reached, and the RCS propellant used.

## Verification

- The tests above.
- Live: a stock craft with RCS, placed in a circular orbit; `RcsRotationDrift` on each axis; record Δv against
  angular rate.

## Outcome

- **The law.** `FlightControls.ControlTorque` already builds `ResidualTranslationForce`, the net of every torque-firing
  nozzle (`FlightControls.cs:725-775`). `FlightSession.AdvancePowered` rotates it into the world frame and adds it to
  the RCS acceleration (`FlightSession.cs:799, :817`).
- **Defect, fixed.** A craft coasting on rails (throttle 0, vacuum) steps through `AdvanceAttitudeOnly`, which
  integrates torque only. Both the rotation residual and the RCS *translation* force were dropped there, so in orbit
  an RCS translate command turned nothing into motion (read in code, not measured live before the fix). Now
  `RcsFiringDemanded()` (RCS on, an RCS part aboard, a translate or rotation command active) routes the step to
  `StepPowered` and enters physics, and the craft hands back to rails on the first step without a command. The
  stability hold writes only the attitude, never the rate commands, so holding SAS does not keep a craft in physics.
- **Tests.** `RcsRotationResidual142Tests`, 7 cases:
  - a symmetric ring under pitch, yaw or roll gives a net force below 1e-9 N;
  - with the CoM offset along the stack, pitch gives −333.33 N on Y and yaw +333.33 N on X (hand-calculated,
    signs from τ = r × F), and roll stays zero;
  - a 0.5 s `AdvancePowered` against an RCS-off twin gives Δv Y −0.139 m/s, within 3 % of the hand figure.
  - `dotnet test`: Data 722, Sim 2010. No test moved.
- **Harness.** `RcsRotationDrift(axis, seconds)`.
- **Live, stock `Super-Heavy Lander`** (17 RCS nozzles) in a 100 km circular orbit, 5 s at full command:
  - pitch: the residual Δv is **0.0012 m/s**, the rate reaches 0.785 rad/s, 3.27 kg of RCS propellant used, and the
    orbit is unchanged (100.0 × 100.0 km);
  - roll: the residual Δv is 0.0012 m/s, with 3.32 kg used.
  - The layout is symmetric, so near zero is what the law predicts: the craft does not drift off course.
- **Left as is [H].** The duty is the commanded torque over the capacity summed across all three axes. A saturated
  single-axis command applies full torque while force and propellant run at a fraction of full duty (5/12 in the test
  layout). Changing it would move propellant use and existing tests.
