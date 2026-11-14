# Plan 1656: thrust whose line misses the centre of mass turns the craft

**Fixes:** the owner's report of 2026-11-14 (not a known-bugs entry): an engine whose thrust line misses the centre of mass gave
the craft no turning force.

## Problem

The owner's craft: the high-efficiency atomic engine (no gimbal) under three small liquid-fuel fuselages, the two side ones on radial
decouplers with fuel lines into the centre one; after a fuel transfer one side tank held 82 % and the other none; a small probe with no
reaction wheel on top. At full throttle it flew straight: "i am not seeing any rotation at all". The camera's centre-of-mass point did
move with the transfer, so the live mass sum was right.

## Cause

`PoweredPhysics.StepWithThrusterAttitude` applied the engines' thrust as a force through the centre of mass only (`aThrust` into the
translation) and passed the control torque alone to `PhysicsIntegrator.StepWithAttitude`. No path computed the moment of the undeflected
thrust about the centre of mass: the only thrust torque in the sim was the gimbal's deflection torque in `FlightControls.ControlTorque`,
which a gimbal-less engine does not have. The centre of mass, the inertia and the body-frame part arms were all live and correct; the
moment was simply never formed. (Not a stale CoM, not rails/coast dropping it.)

## Solution

`PoweredPhysics.CentreOfThrustBody(groups, bodyFrameParts)`: the live engines' thrust point in the CoM-relative body frame, each live
thruster group weighted by its nameplate thrust and shared equally between its engines (the split the plan 1618 joint-stress pass
already uses to place thrust on the engine parts). For the burn segment the torque `centreOfThrust x (directionBody * thrustN)` is
added to the control torque; the coast remainder after a burnout gets none. Cost: one loop over the live engine indices per physics
sub-step (no per-part work).

A balanced stack (engines on the thrust axis, or a symmetric cluster) gives a cross product of zero, so ordinary craft are unchanged;
SAS now has to hold against a real offset, as in the original.

Unchanged and checked:
- **RCS**: rotation torque was already `r x direction` per thruster (`FlightControls.ControlTorque`, plan 029); its translation is still
  applied through the centre of mass (an idealisation recorded at plan 029, not changed here).
- **Joint stress (plan 1618)**: already placed each engine's thrust at its part with `r x f`; it now sees the angular acceleration
  that moment produces instead of zero, so the two read one moment.

## Outcome

- `OffsetThrustTorqueTests` (install tier, orbit at 150 km, stock parts, assist off, no input, stage + full throttle, 0.5 s at 30 Hz):
  arm across the thrust axis 0.2917 m, I 17,521 kg m², mass 7,590 kg, expected r x F / I = 0.99893 rad/s².
  Before: measured **0.00000** rad/s². After: **0.99893** rad/s² (within 0.1 %).
  Symmetric control (164/164 units): arm 0.0000 m, measured 0.00000 rad/s².
- Harness `PERIAPSIS_ASYM_PHASE=offset-thrust -harness asymmetric-physics -site orbit`: before 0 rad/s throughout; after 0.9976 rad/s²
  measured against 0.99893 expected (rate 1.0 rad/s one second after ignition). Details in the task doc.
