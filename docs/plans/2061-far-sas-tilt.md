# Plan 2061: the Mk1 + Vector launch under FAR with SAS on

**Status:** not fixed. The reproduction did not show the owner's tilt-over at 2 km, and the cause of the larger FAR aero torque
is not established. What is done: the craft and fixture, the per-0.5 km diagnostics, and the measurements below. Acceptance is
not met (see Open).

## Problem (owner report)

With FAR loaded and SAS on, a simple rocket tilts over at about 2 km during a straight-up launch. Without FAR it stays straight.
Owner's craft: one Mk1 command pod (`mk1pod.v2`), one small tank (FL-T100 class, `fuelTankSmall`), and a Vector (`SSME`),
stacked. Thrust limiter turned down to launch TWR 1.6, full throttle, SAS on.

## Setup

- Craft: `Mk1 Vector v4.craft` in the scratch folder (not committed; game content). Built from the install's `Orbiter One.craft`
  (pod and FL-T100 blocks) and `Dynawing.craft` (SSME block), with numeric part ids and the Vector's `ModuleEnginesFX`
  `thrustPercentage = 8.7`. At 100 % the Vector gives TWR 18.4 at lift-off (measured); 8.7 % gives TWR 1.50 at 500 m.
- Fixture: `modhost/Tests/FarChuteAndLaunchTests.cs`, tests `Mk1_no_mods_sas_launch` and `Mk1_far_aero_sas_launch`. They run only
  when `PERIAPSIS_2061_CRAFT` names a `.craft` file; they print and assert nothing.
- Install `KSP-modtest` read only; `PERIAPSIS_PART_DATABASE` is the reference install's file (read by path, as plan 2058).
- Diagnostics added to the sim (read-only): `DemoFreePlaySession.LastControlTorque` (the control law's result of the last step) and
  `DemoFreePlaySession.FlightForDiagnostics`.

## Measurements (before, no fix)

Logged every 0.5 km after SAS is on and the stage request at 1 s. Torques are the body-frame aero torque about the CoM
(drag + lift, as the sim sums them). Angles in degrees. The Vector's burn ends at about 3.5 km (propellant gone); the craft
falls and the sim stops at the crash (about 4.6 km), so neither run reaches 6 km.

| Alt (m) | No mods: tilt | aoa | aero torque (N m) | FAR: tilt | aoa | aero torque (N m) |
|---|---|---|---|---|---|---|
| 500 | 0.24 | 0.37 | (1.0, -2.3, -0.0) | 0.21 | 0.34 | (3.4, -29.3, 0.2) |
| 1000 | 0.34 | 0.51 | (2.1, -5.6, -0.1) | 0.26 | 0.43 | (7.5, -67.9, 0.4) |
| 1500 | 0.42 | 0.59 | (3.0, -9.2, -0.1) | 0.27 | 0.46 | (11.2, -107.3, 0.6) |
| 2000 | 0.47 | 0.65 | (3.8, -12.5, -0.2) | 0.28 | 0.46 | (16.3, -139.8, 0.4) |
| 2500 | 0.52 | 0.70 | (4.4, -15.8, -0.3) | 0.32 | 0.41 | (37.5, -135.7, -1.8) |
| 3000 | 0.56 | 0.73 | (4.8, -19.2, -0.3) | 0.41 | 0.30 | (72.8, -103.3, -5.4) |
| 3500 (burnout) | 0.61 | 0.98 | (3.8, -18.7, -0.3) | 0.45 | 0.43 | (3.0, -116.0, -0.0) |
| 4000 | 0.67 | 1.47 | (2.3, -13.4, -0.3) | 0.57 | 0.76 | (-3.9, -70.4, 0.2) |
| 4500 | 0.77 | 3.10 | (0.7, -3.9, -0.2) | 0.81 | 4.54 | (-2.0, -14.7, -0.0) |
| Largest tilt to crash | 1.54 | | | 3.68 | | |

Control law, both runs, every 0.5 km: torque demand (0, 0, 0), gimbal, wheel and RCS torque (0, 0, 0), surface authority
(0, 0, 0) (the craft has no aero control surfaces), assist trim (0, 0, 0). Gimbal angle stayed under 0.2 degrees. Centre of
mass at 17.5 m along the assembly axis in both runs.

## Findings

1. **The owner's tilt-over at 2 km did not reproduce.** With FAR the tilt at 2 km is 0.28 degrees (no mods: 0.47). The FAR
   run stays within 5 degrees to burnout. The difference to the owner's flight is still open: the owner's VAB craft, pad state,
   or the real launch flow may differ from this fixture.
2. **The SAS does not correct a tilt here.** With the Vector as the only torque source, the control law demanded zero torque at
   every logged step, with and without FAR. Stability assist holds the attitude it had when it was switched on, so a slow
   aerodynamic drift is not pulled back. This is the same in the no-mods run, so it is not the FAR problem by itself, but it
   means the tilt is set by the aerodynamic torque alone.
3. **FAR's aero torque is about 10 to 12 times ours at 1 to 3 km** (yaw/pitch component Y: -140 vs -12.5 N m at 2 km), and about 4
   times in X. This is the largest difference found. The torque is the mod's load after `ExternalAeroLoadAbout`, which turns a
   torque taken about the assembly origin into one about the centre of mass (`torqueOrigin - Cross(com, force)`).
   Not yet established whether FAR reports its torque about the origin or about its own centre of mass. The check (adding
   `Cross(com, force)` to the torque) needs the load's dynamic pressure, which was not logged in the same units; the attempt was
   inconclusive and is not counted as a result.
4. **After burnout the FAR craft turns further** (aoa 4.5 degrees at 4.5 km against 3.1 without mods, tilt to crash 3.7 against
   1.5). With no thrust there is no SAS authority, so this is the ballistic aerodynamic moment. Whether the difference comes from
   the FAR torque in item 3 or from the lift and drag under FAR is not separated yet.

## Outcome

| Measure | Before (this plan) | After |
|---|---|---|
| Largest tilt to burnout, FAR | 0.61 deg (3.5 km) vs 0.45 deg | unchanged: no fix |
| Largest tilt to crash, FAR vs no mods | 3.68 vs 1.54 deg | unchanged |
| Tilt at 2 km, FAR | 0.28 deg | unchanged |

No fix was made, so there is no after-table to compare. The acceptance bar (FAR within 5 degrees to 6 km and within 10 % of
no mods) is not met: the craft does not reach 6 km in either run.

## Tests and checks run

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings,
  0 errors.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: ModHost 526 passed (8 skipped), Data 1389 passed,
  Sim 6228 passed (1 skipped), all 0 failed.
- Mk1 measurement runs: `Mk1_no_mods_sas_launch` and `Mk1_far_aero_sas_launch` pass (print only).
- Existing `FarChuteAndLaunchTests` launch tests were not rerun after the diagnostic edits (no-mods and FAR Kerbal X, plan 2058);
  they use the same fixture code path.

## Open

- Acceptance is not met: no fix, and the craft does not reach 6 km (fuel ends at 3.5 km, crash at about 4.6 km).
- Check whether FAR's torque is about the origin or the centre of mass (log the load's dynamic pressure with the force, and compare
  the load's torque at two centre-of-mass positions).
- Reproduce the owner's 2 km tilt with the owner's exact craft file (VAB save) and the real launch flow, not the fixture.
- The harness scenarios (launch harness with `--max-fps 30`) were not run.
