# 112-control-surfaces.md — Control surfaces lift and deflect

**Status:** DONE (2026-10-10). The 15 control-surface parts lift (M1) and deflect on stick and stability-assist
commands (M2); a plane rotates for take-off and holds its climb.
**Branch:** `112-control-surfaces`
**Narrows:** known-bugs "Planes lift off only at ~200 m/s and pitch up into a stall near 10 km".

## Goal

Elevons, canards, tail fins and rudders work: they lift like the wings they are, and they deflect on pitch, yaw and
roll commands (the player's stick, and stability assist), so a plane rotates for take-off at a sensible speed and holds
its attitude in flight.

## Problem

- **Control surfaces make no lift at all.** `LiftingSurfaceData` reads only `ModuleLiftingSurface`. The 15 stock parts
  with `ModuleControlSurface` (census, plan 112: `AdvancedCanard`, `airlinerCtrlSrf`, `airlinerTailFin`,
  `CanardController`, `elevon2`/`3`/`5`, `R8winglet`, `smallCtrlSrf`, `StandardCtrlSrf`, `tailfin`, `winglet3`,
  `wingShuttleElevon1`/`2`, `wingShuttleRudder`) carry no `ModuleLiftingSurface`, so they produce no lift: a plane's tail
  gives no pitch stability, and a rocket's control fins none either.
- **Nothing deflects.** No module reads `ctrlSurfaceRange` / `ctrlSurfaceArea` / `actuatorSpeed`; pitch, yaw and roll
  authority comes only from reaction wheels, gimbals and RCS.
- **Measured (stock `Aeris 4A`, runway, full throttle, `TakeoffReport(45, 1, 60, 1)`: full pitch-up from 60 m/s):**
  navball pitch 0.4–0.6° from 0 to 300 m/s (no rotation at all), wheels leave the runway at ~343 m/s, then the craft
  departs controlled flight and loses parts.

Every `ModuleControlSurface` in the corpus carries `deflectionLiftCoeff` (0.18–3.49), `ctrlSurfaceRange` (10–25°),
`ctrlSurfaceArea` (0.2–1, the deflecting fraction), `actuatorSpeed` (25–40, °/s [H]), and 13 of 15 a `transformName`.

## Solution

### M1 — passive lift

`LiftingSurfaceData` also turns each `ModuleControlSurface` into a lifting-surface entry (area from
`deflectionLiftCoeff` exactly as wings, the `Default` curve set, normal axis/sign as wings unless the module says
otherwise), and keeps `ctrlSurfaceRange`, `ctrlSurfaceArea`, `actuatorSpeed`, `transformName` on the entry (null for
wings). The normal-axis rule is checked against each part's drag cube (the broad face) in the census test.

### M2 — deflection

- **Aero model [H].** A surface deflected by δ splits its area: the fraction `ctrlSurfaceArea` flies at its angle of
  attack plus δ, the rest at the plain angle. "Plus δ" is a rotation of the surface normal about `n × v̂` (the axis that
  changes the angle of attack directly), so no hinge geometry is needed. The sampler takes a per-part deflection map
  (partInstanceId → radians) on `VesselDragOcclusion`, next to `CubeOverrides`.
- **Which way each surface moves.** Each step, for each surface, the torque change from a full positive deflection at
  the current flight condition (two lift samples, vessel body frame, about the CoM) gives its per-axis response. A
  surface takes part in an axis when that axis's share of its response is at least 10 %, with the sign of the response.
- **Commands.** Per axis `u` in [−1, 1]: the player's stick input when the axis is commanded; otherwise, with stability
  assist on, the torque the control law demands that reaction wheels and gimbal do not supply, divided by the surfaces'
  full-deflection authority on that axis. Surfaces come after gimbal and before RCS in the blend. Each surface's target
  is `range × clamp(Σ u_axis × sign_axis)`, and its deflection moves toward the target at `actuatorSpeed`.
- **Physics stays physical.** The deflection only changes the aero sampling; the torque comes out of the lift forces,
  never added separately (no double counting with the control law, plan 024's rule for the gimbal).
- Out of scope: drawing the deflection (the deflecting transform's hinge axis is not established); drag-cube deflection
  states (`neutral` / `fullDeflectionPos` / `fullDeflectionNeg`, backlog `deployed-drag-cubes`).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Parts/LiftingSurfaceData.cs` | Modify | Control-surface entries and their keys (M1) |
| `sim/Aero/VesselAeroSampler.cs`, `sim/Aero/DragOcclusion.cs` | Modify | Deflection map; split-area lift (M2) |
| `sim/Physics/FlightControls.cs` (control law) | Modify | Surface authority in the blend (M2) |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Per-step deflection state, authority, commands (M2) |
| `tests/...` | New | Census, sampler, control tests |

## Verification

- M1: census test (15 entries; normal axis matches the broad drag-cube face); sampler: an elevon at 5° AoA gives lift.
  Live: `Aeris 4A` `TakeoffReport` and `ClimbReport` before/after; `Kerbal X` ascent sanity (its `R8winglet` fins now lift).
- M2: sampler: deflection +δ raises the lift of the deflected fraction as AoA + δ would; control: a surface behind the CoM
  pitches the craft nose-up for a nose-up command; no torque without airspeed. Live: `Aeris 4A` rotates and lifts off
  well below 200 m/s with pitch input from 60 m/s; `ClimbReport` holds pitch through 10 km.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Sign errors (deflection direction per axis) | High | Signs come from measured torque response, not geometry; a test asserts the nose-up case |
| Rockets with fins change their ascent | Medium | Measure `Kerbal X` ascent before/after and record it |
| The [H] aero model of deflection | Medium | Labelled; recorded as the place to correct when a reference exists |

## Outcome

- M1: `ControlSurfaces112Tests` — 15 of 15 parts parsed, normal axis = broad drag-cube face for 15 of 15; an elevon lifts
  exactly like a wing of the same area. M2: `ControlSurfaces112M2Tests` (15) — the deflected fraction flies at α + δ;
  an aft surface's +δ gives nose-up torque (sign asserted against lever × force); elevons take pitch with the same
  sign and roll with opposite signs, the rudder yaw only; no airflow gives no authority and no deflection; a toy plane's
  nose-up stick raises the nose (ω 1.006 rad/s within 0.3 s, 12° deflection) and the turned SPH control frame gives the
  same answer. `dotnet test`: Data 703/703, Sim 1834/1834.
- Live, stock `Aeris 4A` (note: in this project **negative** pitch input is nose-up; `PitchNoseUp` subtracts from
  `PitchRate`):
  - `TakeoffReport(30, 1, 50, −0.6)`: the nose rises at ~60 m/s (navball pitch 2.2° at 62 m/s, 16.6° at 88 m/s, nose
    gear off), the main gear leaves at **~143 m/s** (before: no rotation at all, wheels left the runway at ~343 m/s and
    the craft departed controlled flight). The test then keeps holding nose-up and loops, which is the test's input.
  - `ClimbReport(15°)`: pitch held at 16.9–17.7° from lift-off to 8.4 km, where the fuel ran out (thrust 0 at ~340 s);
    no uncontrolled pitch-up while powered (before: pitched past the hold to 75° near 10 km). 10 km itself was not
    reached in this run.
  - Surfaces read live (`DescribeAero`): pitch command −0.76 deflects the elevon pairs ±15.3° (opposite signs on the
    mirrored parts, same physical motion); authority 32 kN·m pitch at 72 m/s, 54 kN·m at 146 m/s.
- Stock `Kerbal X` ascent with stability assist: straight up (89–90° pitch) through 14.7 km and 428 m/s; its six
  `R8winglet` fins idle at zero command with 58 kN·m of pitch authority in reserve.
- Still open (known-bugs plane entry, narrowed): lift-off at ~143 m/s still looks fast for a light plane; that is the
  lift-scale question (049), not control.
- Not drawn: the deflection is not shown on the model (hinge axis not established).
