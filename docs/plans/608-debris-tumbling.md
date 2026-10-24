# 608 - Debris turns: it keeps its spin and tumbles in the air

**Status:** done (owner pre-approved, unattended). **Fixes:** the known-bugs entry "Debris keeps its attitude and never tumbles" (found by plan 522; removed from the list). Follows plans 067 (debris in the bubble), 522 (debris drag in the flying range) and 020 (vessel attitude dynamics).

## Problem

A staged-off part or a craft a decoupler let go kept the attitude it left with: debris had no attitude state, the bubble step integrated the aerodynamic torque and threw the result away. A dropped stage flew nose-first with a low drag, and a spinning craft's stage stopped spinning at separation.

## Rules (the original's behaviour by default; guesses labelled)

- A piece takes the **whole craft's turning rate** at separation (every piece shares the parent's body axes), and a piece away from the centre of mass also moves with the turn (v = omega x r).
- A decoupler's ejection push acts at the decoupler: it turns the piece by `lever x impulse / inertia`. `[H]` the scalar moment of inertia (the project's single-number inertia, `MomentOfInertia.Compute`) stands in for the tensor; the original applies the force at the decoupler's own point. A decoupler on the piece's axis gives no turn. The primary does not take the opposite torque (`[H]`, small: its inertia is large).
- Inside the physics bubble (unpacked), debris is integrated like the primary with no control: `StepWithAttitude` with the piece's real inertia (floored at 0.1 kg m2) and the config's `angularDragMultiplier` (scaled by density, as for the primary). The aerodynamic torque turns it; a stage dropped sideways ends with its heavy engine end forward.
- On rails nothing acts on the rate: a piece with a rate keeps turning at it (`AdvanceDebrisAttitudeOnRails`, one exact free turn per rails step), so unpacking later finds it where a physics step would have left it. `[H]` air drag on the rate is not applied on rails (a piece above the 25 km pack range of the flying row is out of the air in practice).
- A piece that lands stops turning (`LandDebris` clears the rate).
- Saved: `PERIAPSIS_ANG_VEL` (body frame, rad/s), written only for a turning piece, read by `FlightSave`. An older save has none and loads as not turning.

## Change

- `WorldVessel.AngularVelocity`, `World.SetAttitudeState`, `World.DecouplerSplit(..., angularVelocityBody)` (the session passes the primary's rate), `FlightVesselSnapshot.AngularVelocity`.
- `DemoFreePlaySession.Debris.cs`: `StepDebrisInBubble` integrates the attitude and writes it back; `DebrisInertia` (cached per part list); `AdvanceDebrisAttitudeOnRails`.
- `godot/Scripts/StagingCheck.cs`: the `staging` scenario's JSON gains a `debris` list (parts, largest and last turning rate, largest and last turn since separation).

## Tests

`DebrisTumbling608Tests`: a spinning craft's dropped stage keeps the spin and the tangential speed; an off-axis decoupler kick turns the piece and an on-axis one does not; the rate round-trips through a save; a sideways stage at 2 km turns under aerodynamic torque and ends heavy end forward, a stage in vacuum without spin does not turn at all, and a spun-up stage in vacuum keeps its rate over 10 s (install-backed ones return early without an install).

## Harness

`-harness staging` (pad launch, two stages): see the `debris` list in the JSON.
