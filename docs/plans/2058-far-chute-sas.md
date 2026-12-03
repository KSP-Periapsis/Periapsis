# Plan 2058: parachute under the hosted aerodynamics mod, and the SAS launch under it

**Status:** the chute half is fixed and measured. The launch tilt is measured, not fixed (see Open).

## Problem (owner report, native mods on, FAR installed)

1. A parachute deploys visually but does not slow the craft.
2. With SAS on, a rocket at launch TWR 1.6 tilts over at about 2 km.

## Cause (chute, measured)

With native mods on, `ExternalModules.ReplaceAerodynamics` is on (plan 1818). Then `VesselAeroSampler.Sample` returned the
mod's load for the whole vessel and dropped our per-part sample. The chute drag comes only from our per-part sample, through the
drag cube overrides of the deployed canopy (`StepParachutes` -> `CubeOverrides`). Those overrides therefore never reached the
physics. The mod does not see the sim's deploy state either: the stand-in parts' `DragCubeList` is never filled from our cube
states and the stand-in `ModuleParachute.deploymentState` is never set. So a canopy opened in the sim added no drag.

## Fix

`VesselAeroSampler.ReplacedWithOwnedParts`: under the mod's load, the parts whose drag cube the sim overrides
(`CubeOverrides`: deployed and packed canopies, deployables) are sampled by us, and that sample is added to the mod's load.
The other parts stay the mod's alone. The sampler's result shape is unchanged.

Not done: syncing the stand-in's deploy state and drag cube weights so the mod sees the canopy itself. Whether the mod
reads those weights is not established here, and the fix above does not depend on it.

Known limit: a packed canopy is also an owned part, so its packed drag is added on top of the mod's own (mesh) drag for
the packed part. Measured effect on the chute and tilt runs below is small; a finer rule (owned parts only while the canopy is
open) is a follow-up.

## Measurements

Fixture (`modhost/Tests/FarChuteAndLaunchTests.cs`): Kerbal X from the install, drag cubes from `PartDatabase.cfg`
(named by `PERIAPSIS_PART_DATABASE`), install `KSP-modtest` read only.

### Chute descent

Canopy deployed at 900 m (below the stock deployAltitude of 1,000 m), 20 m/s down, nose up. Metric: descent rate 0.5 to 3.5 s
after the canopy reaches Deployed.

| Configuration | Canopy Deployed at | Descent 0.5 to 3.5 s after Deployed | Outcome |
|---|---|---|---|
| No native host | 10.3 s | 34.66 m/s | landed at 20.1 s |
| FAR aero, before fix | 10.3 s | 118.63 m/s | crashed at 11.2 s |
| FAR aero, after fix | 10.3 s | 34.76 m/s | landed at 20.0 s |

Limit for the test: 38.1 m/s (no-FAR 34.66 m/s + 10 %).

### SAS-held launch

Kerbal X on the pad, stability assist on, full throttle, one stage request at 1 s, flown to 10 km.

| Configuration | Tilt at 1 / 2 / 5 / 9 km (deg) | Largest tilt to 10 km |
|---|---|---|
| No native host | 0.30 / 0.54 / 1.13 / 1.75 | 1.89 |
| FAR aero (after the chute fix; the fix touches only owned parts) | 0.32 / 0.60 / 1.31 / 2.07 | 2.22 |

Limit for the test: 2.08 deg (no-FAR 1.89 deg + 10 %). The FAR run is above it (see Open).

The owner's tilt-over at about 2 km was not reproduced: both runs stay under 1 degree at 2 km and grow steadily with height.

## Tests

- `FarChuteAndLaunchTests.Far_aero_chute_descent`: asserts the canopy-open descent is at most 38.1 m/s under FAR aero. Before the
  fix it fails (118.6 m/s).
- `FarChuteAndLaunchTests.Far_aero_sas_launch`: asserts the largest tilt to 10 km is at most 2.08 deg. It fails at 2.22 deg.
- `No_mods_*` and `Far_loaded_our_aero_*` variants print numbers only.
- All six need `PERIAPSIS_MOD_CORPUS` (the mod install), `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_PART_DATABASE`; each runs
  alone in its process. Without `PERIAPSIS_PART_DATABASE` they print a note and do nothing.
- `BootstrapData.Fresh(installRoot, parallel, partDatabasePath)`: an explicit drag-cube file; the head keeps the install root's file.

## Open

- Tilt: the FAR run is 0.33 deg above the no-FAR run (2.22 vs 1.89), above the 10 % limit. The mod's aerodynamics give a
  larger steady tilt under SAS. Not yet traced to a sign, a centre-of-pressure or a controller cause. The test stays red until
  it is.
- The owner's KSP-modtest install has no `PartDatabase.cfg` (the bootstrap warns that most parts have no drag data). The
  measurements here used the reference install's file, read by path only. Owner runs without it show no chute drag at all.
- Harness scenarios were not run; the numbers are from the modhost test fixture.
