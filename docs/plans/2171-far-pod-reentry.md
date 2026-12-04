# Plan 2171: a crew pod tumbles on re-entry with the aerodynamics mod (FAR) loaded

**Status:** fixed and measured on branch `2171-far-pod-reentry` (not pushed).

## Problem (owner report, 2026-12-04)

Full mod set, native mod host on, stability assist off: the Mk1 pod (with parachute, heat shield first) "tumbled extremely fast" on re-entry. Without the mod it is steady.

## Cause

`NativeModuleProvider.Step` gave every part's stand-in `Rigidbody` the vessel's angular velocity as it is held in the vessel's own axes (the
assembly-frame, vessel-relative rate that an autopilot reads from `Vessel.angularVelocity`). A `Rigidbody.angularVelocity` is a world vector, and the
aerodynamics mod uses it with the parts' world positions to give each part the air speed of its own spot (v + w x r). The vessel's transform turns the
craft's axes into the world (plan 1700), so the rate and the lever arms were in two different frames. Result: the damping the mod computes from the spin
had the wrong direction, a spin grew its own torque (anti-damping): the torque the mod handed over rose with the spin rate and the rate grew
exponentially until the craft was spinning at millions of degrees a second.

## Fix

The part bodies get the rate turned into the world by the vessel's transform (`vessel.transform.TransformDirection(vessel.angularVelocity)`).
`Vessel.angularVelocity` itself is unchanged (vessel-relative, as plan 1700 measured for the autopilot).

## Measurements (`modhost/Tests/FarReentryTests.cs`)

Mk1 pod (modded install, ReStock-patched catalogue), parachute on top and heat shield below, from 60 km at 2300 m/s on a path 6 degrees down,
shield-first start turned 20 degrees off the airflow, assist off, 60 Hz steps to 12 km. Alpha = angle between the shield direction and the airflow
(0 = shield first), below 50 km.

| Craft / mode | alpha min / mean / max (deg) | Outcome |
|---|---|---|
| pod + chute + shield, no mods | 0.0 / 4.5 / 13.3 | steady, lands |
| pod + chute + shield, FAR, **before fix** | 0.3 / 81.5 / 179.1 | tumbles, rate 2e8 deg/s, crashes at 206 s |
| pod + chute + shield, FAR, **after fix** (FAR + dependencies) | 0.9 / 6.2 / 22.6 | steady |
| same, full mod set (`PERIAPSIS_2171_FULL_SET=1`) | 1.0 / 6.2 / 22.7 | steady |
| pod + shield, no chute, FAR after fix | 1.9 / 3.5 / 9.8 | steady |
| pod alone, FAR after fix / no mods | 0.1 / 3.0 / 14.0 / 0.0 / 4.9 / 14.1 | steady |

Restoring moment: after the fix the alpha series settles to 4 to 6 degrees with FAR (torque small and of alternating sign about it), so the sign is
restoring; before the fix the mod's own force and torque readings were ordinary at small spin (force hundreds of N) and the divergence came from the
spin-proportional term. Note: even without the mod the pod rocks (rates 15 to 27 deg/s, alpha up to 13 degrees): our own aerodynamics are not
critically damped there; unchanged and out of scope.

Not isolated: a FAR run with the stock (not ReStock) model; every run took the part catalogue of the modded install. The cause found does not depend on the model.
No Godot harness scenario was run (none flies a re-entry with the mod host); the test above is the check.

## Tests

- `FarReentryTests.Far_aero_pod_chute_shield`: alpha at most 30 degrees below 50 km. Fails before the fix (179 degrees), passes after.
- Other variants print numbers only. Need `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_PART_DATABASE`; one test per process.
- Quick tier (3 `Passed!` lines), modhost Autopilot/MechJeb/Attitude/FerramAerospace tests 32 of 32, both solution and Godot builds 0 warnings.
