# 1809-fix-two-sim-tests — two Sim tests failing on origin/main

**Status:** done on this branch. Both tests pass; the classes listed under Outcome pass. Committed on `1809-fix-two-sim-tests`, not merged.
**Branch:** `1809-fix-two-sim-tests`
**Fixes:** nothing in known-bugs on these symptoms.

## Problem

Two install-backed Sim tests failed on origin/main (4b5e7724), and already at 3c2c2bb3:

- `FacilitySweepShape737Tests.The_stock_plane_taxis_under_the_level_two_walkway_bridge`: "the hull's top is under the bridge".
- `Brakes357Tests.Take_off_roll_with_assist_moves_the_surfaces_smoothly`: largest one-step change of summed surface deflection 37.6 degrees (limit 3).

## Cause

### Bridge test (737)

Bisect (good b9398641, the plan 737 commit; bad origin/main): first bad commit **8a30140d** (plan 1742, the solid tyre body).

The tyre body adds rim points to the craft's hull. Upright they carry no load (weight 0 in `GroundContactDynamics.TyreBodyWeights`). But the facility
probe (`FacilityContactProbe.QueryHullSurfaces`) still cast a surface for every hull point. The tyre points of the stock plane sit about 1 m under the
ground, so they found a surface, a roof, and `HullProbe` then preferred that roof plane for the whole craft. The stock plane settled nose-up 8.4 degrees
(vessel-up dot 0.9893, against 1.0000 level), with COM at site y 26.364 instead of 25.466 and hull top 29.52 instead of 27.94 (the bridge underside is 28.6).

Ruled out along the way:
- The tyre centre cast (1742 decision 4, `TyreCentreMetres` = 0): identical rest.
- Unmatched tyre points with weight 0: identical rest.
- Removing `AddTyreBodyPoints` entirely: level again (confirms the tyre points are the source).

### Take-off roll (Brakes357)

There are two causes, and the second is the one that matters.

**(a) Shoulder flips (plan 1737, 35a752bc).** The shoulder pick (deepest of centre and two shoulders, tie 1e-9) flips between candidates when they
differ by a few millimetres on the runway, and each flip moves the contact point across the tyre. That was the 37.6 degree part of the step.
Fixed by the 1 mm switch margin below. Measured alone it left 4.34 degrees.

**(b) The tyre body carries the load on lift-off (plan 1742, 8a30140d). This is the cause of the 4.3 degree step and of the 58 m/s loss in end speed.**
`TyreBodyWeights` gives a tyre point the weight `tilt × suspension`, where `tilt` is set by the wheel axis against `down`. `down` was taken from
`gravityGroundFrame`, which the ground step builds as the craft's whole non-contact acceleration (`DemoFreePlaySession`, `gravityBodyFixed`: the
velocity change of the ordinary integrator, so lift and thrust included). A plane taking off has lift close to its weight, so that vector tilts away
from gravity. A level wheel then read as leaning: in the trace `tilt` was 1.000 for all three gear wheels once the roll was under way, so each unloaded
wheel's tyre body carried weight 1. The tyre rim points sit at the runway, so they held the craft and dragged it (friction), and their release gave the
yaw step the assist answered with the surfaces.

**Bisect of the end speed (corrected).** Good 55e6299b (plan 1741): 298.3 m/s. Bad 8a30140d (plan 1742): 241.7 m/s. 9ba6f649: 240.7. Between them
intermediate commits read 298.5 to 298.6 (dafe3b34, 92f3f788, d00503ca, 2d550130, deae668f, 7ea1d7cf), and 1746 b5572ccb reads 240.9 (after 1742).
An earlier bisect had named 30af59e2 (plan 1743); that was a mistake in marking 8a30140d good. Forcing 1743's grip factor to 1 leaves the speed at
240.7, so 1743 is not the cause.

Measured by experiment on 9ba6f649 (the roll test's own print):
- Tyre body points disabled (`AddTyreBodyPoints` returns early): 298.5 m/s, 0.207 deg.
- Tyre body weight forced to 0 in `TyreBodyWeights`: 298.5 m/s, 0.207 deg.
- Rejected: releasing the damper's rebound pull (`c × max(0, closing)`): the roll passes but six tests fail (`Report_rover_contacts`, `Step043_At20ms`,
  `TipOver_SidewaysSlope`, `LeaningRover_TyreShoulders`, `Crater_Crawler` and `StabilityHold386`). The damper cap (`MaxDamping`) is not binding
  (`damperN`, about 528 kN s/m, sets it), and halving it changes nothing.

## Fix

1. **`GroundContactDynamics.TyreBodyWeights`** (plan 1809, the cause in (b)): the lean is measured against the local vertical, the direction towards
   the body's centre (`-state.Position`, body-fixed), not the craft's net non-contact acceleration. Falls back to the gravity vector only at the origin.
   An unloaded, upright wheel now has tilt 0 and carries no tyre-body weight; a rolled or broken wheel still has tilt or breakage, so the 1742 rover case
   is unchanged (its tests pass).
2. **`DemoFreePlaySession.TyreBodyHullPointMayTouch`** (new, plan 1809): a hull point that is a tyre body reports a surface only while its wheel is tilted
   (axis against down at or above `TyreBodyTiltCos`), broken, or without a contact element, the same rule as `TyreBodyWeights`. The surface report in
   `FacilityContactProbe.QueryHullSurfaces` leaves other tyre points null. Fixes the bridge test.
3. **`GroundContactDynamics`**: a shoulder takes the contact only when deeper than the contact found so far by `ShoulderSwitchMetres` = 1 mm (the
   centre keeps the 1e-9 tie). The 3 mm value also quieted the roll but broke `LeftCraftWheels607` (creep 0.256 m against 0.15 m), so 1 mm was kept.

## Outcome

Numbers on this branch (install: the reference Kerbal Space Program folder):

| Test | Before | After |
|---|---|---|
| `The_stock_plane_taxis_under_the_level_two_walkway_bridge` | fails, nose-up 8.4 deg | **passes**, level, hull top 27.94 m (under 28.6) |
| `Take_off_roll_with_assist_moves_the_surfaces_smoothly` | 37.596 deg largest step, 240.7 m/s end | **0.207 deg** (limit 3.0), **298.5 m/s** end; **passes** |
| `Aeris_stops_from_60_ms_on_the_runway` | 256.4 m, 8.37 s | 256.4 m, 8.37 s (unchanged) |

Classes run on the current diff (Install tier included), 166 of 166 pass: Brakes357 (3), TyreShoulderContact, RoverSuspension341,
LeftCraftWheels607, FacilitySweepShape737, GroundContactDynamics, TyreGrip1743, LegLanding440, LowestPartTouchdown, HullContact105, RoverTurnYaw,
SteerSpeedCap (plan 1744), PlaneHandling355 and the StabilityHold and Assist classes.

Quick tier (`--filter "Tier!=Install&Tier!=Slow"`, `Periapsis.sln`): `Periapsis.Data.Tests` 1365 passed, 0 failed (`Passed!`);
`Periapsis.Sim.Tests` 6205 passed, 0 failed, 1 skipped (`ModCompatibilityDocTests`), 6206 total (`Passed!`).

Builds `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

## Open

None for plan 1809. The residual 4.34 degree lift-off step and the 240.9 m/s end speed are both closed by cause (b) above. The earlier diagnosis of a
contact-velocity step at release, and the damper and assist suspicions, were wrong: the damper release is a real rebound pull that the tests need.

## Test

- `FacilitySweepShape737Tests.The_stock_plane_taxis_under_the_level_two_walkway_bridge`: passes (no test expectation changed).
- `Brakes357Tests.Take_off_roll_with_assist_moves_the_surfaces_smoothly`: passes at 0.207 deg (not loosened).
- The classes listed under Outcome, and the quick tier, as above.
