# 1725: modhost, MechJeb's attitude controller throws on the pad (NaN launch heading from a zero landed orbit)

Branch from `origin/experimental-native-modssupport` (90f5b3e6). Task doc: `1725-modhost-mechjeb-nan-task.md`. Follows plan 1723 (its Outcome
recorded 168 `MechJebModuleAttitudeController` exceptions in `Drive` at `System.Math.Sign` and left them uninvestigated).

## Goal
MechJeb's ascent autopilot, run natively by the modhost, throws no exception during the ascent run
(`editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`), from the pad through the flight.

## Problem
- Observed: 203 exceptions (`MechJebModuleAttitudeController.Drive` at `System.Math.Sign`) in the baseline run, all before ignition
  (already 203 at the first sample, t = 11,694 s). The count is not stable across runs (194 and 196 in later runs with the same code path).
- Root cause (measured, run 5 and run 6): the controller's `_attitudeTarget` and `RequestedAttitude` are NaN at engage. MechJeb's
  `VerticalHeadingTo` (`MechJebModuleAscentBaseAutopilot.cs`) sets the target before liftoff with
  `attitudeTo(heading, 90, VerticalRoll, fixCOT: true)`, and `heading` comes from
  `OrbitalManeuverCalculator.HeadingForLaunchInclination(Vessel.orbit, 0, 80 km)`. That reads the vessel orbit's state vectors. Run 6 called it
  directly: `heading=NaN`, and the orbit's position and velocity were `[0, 0, 0]`.
- Why the orbit is zero: `NativeModuleProvider` sets the stand-in orbit from the sim's `BodyRelativePosition` and `BodyRelativeVelocity`
  (`modhost/Runtime/NativeModuleProvider.cs`, the vessel sync). `BodyRelativeVelocity` is null for a landed vessel
  (`DemoFreePlaySession.ExternalModules.cs`), so `UpdateFromStateVectors` never ran on the pad and the orbit stayed zero.
- Propagation: a NaN target gives NaN `RequestedAttitude`, so `DirectionTracker.Desired` returns NaN error, and
  `BetterController.UpdatePredictionPI` calls `Math.Sign(_error[i])`, which throws on NaN. It throws every tick until the gravity turn sets a
  finite target (after liftoff the probes show finite `RequestedAttitude` and `_attitudeTarget`).
- Ruled out (measured or read): the lead's unlit-engine theory. MechJeb2's `EngineInfo.AddNewEngine` skips engines that are not ignited or not
  enabled, so the stock game also gives `CoTScalar = 0` and `thrustForward = 0` before ignition. `thrustForward = 0` is not the NaN source:
  MechJeb's `FromToRotation` returns identity for a zero vector. The stand-ins checked (`Quaternion.FromToRotation`, `AngleAxis`, `LookRotation`,
  `Vector3.Angle`, `Vector3d.normalized`, `QuaternionD.identity`) are NaN-safe.
- Second value we expose wrongly: `Vessel.angularMomentum` was never assigned, so MechJeb read zero (its inertia term).

## Solution
- Landed orbit: when the sim gives no body-relative velocity, the stand-in orbit takes the ground's velocity from the body's spin, the sim's
  spin about +Z at 2π/period crossed with the position (the convention `NativeWorld.SpinInWorld` already uses). This is what a landed vessel's
  inertial velocity is (a co-rotating ground), and it makes the orbit's state defined on the pad. The change applies to every landed vessel's
  stand-in orbit, not only the controlled one (before, it stayed as it was).
- Angular momentum: `Vessel.angularMomentum` = MOI ∘ angular velocity, in the vessel frame (the same frame MechJeb uses for MOI and the
  angular velocity).

## File Changes Summary
| File | Change | Rationale |
|------|--------|-----------|
| `modhost/Runtime/NativeModuleProvider.cs` | Modify | `LandedBodyVelocity` (landed orbit velocity from the spin), `AngularMomentum`, both used in the vessel sync. |
| `modhost/Tests/NativeVesselMotionTests.cs` | New | Unit tests of the two helpers (5 tests). |
| `docs/plans/1725-modhost-mechjeb-nan.md`, `-task.md` | New | This plan and its task doc. |

## Implementation Order
1. Probe the controller at engage and the launch heading inputs (done: run 5 and 6; diagnostics removed before commit).
2. Fix the landed orbit velocity and the angular momentum in the vessel sync.
3. Unit tests for both helpers.
4. Rerun the ascent: exception count must be 0.

## Verification
- Ascent run (fresh `-saves` and `-out` folders each run; a reused saves folder stalls the harness at "new game" in runs 2 and 3):
  exceptions 203 before, 0 after (run 7). `launchHeadingAtEngage` NaN before, 48.97 deg after.
- Orbit (optional, not reached): apoapsis 614,934 m, periapsis -485,915 m at the end of run 7, after the stage sequence. Not an orbit. The
  craft lacks the circularisation budget (plan 1723).
- Unit tests (`Periapsis.ModHost.Native.Tests`, filter `NativeVesselMotionTests`): 5 of 5 passed.
- Quick tier, full `Periapsis.ModHost.Native.Tests` with `PERIAPSIS_KSP_INSTALL`, and 0 new build warnings: see the report.
- Not verified: the heading value (48.97 deg for inclination 0) against the stock game; the landed velocity against a stock landed orbit.
