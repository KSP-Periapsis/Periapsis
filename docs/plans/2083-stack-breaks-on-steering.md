# Plan 2083: a tall stack breaks at a steering touch (the owner's moho lander craft)

**Status:** the sim's steering transients and the gimbal's response are fixed. The owner's craft peaks at 79 % of its joint limit on the gentle steer
measured here (under 100 %), so the break is not reproduced at this steer. Quick tier green, 0 warnings for `Periapsis.sln` and
`godot/Periapsis.Godot.csproj` with `--no-incremental`.

## Problem (owner report)

The owner's craft (about 60 parts, five vessels stacked in one), a slight steering touch seconds after liftoff below 50 m/s: the top section breaks
off at the joint between two fuel tanks (FL-T800 and FL-T400, a plain stack joint, no decoupler). The craft survives a gentle steer in the original game.
Adding struts stops the break but makes the whole craft jolt on steering input.

## What was measured

All numbers come from an in-process probe on the install's sim, not the Godot head. The owner's craft was copied to a run folder and spawned 1000 m up at
rest, throttle 1 from t=0, a pitch command of 0.5 rad/s for 0.5 s at t=2.0 s, a 6 s run, 30 Hz ticks. The stress pass reports the joint with the highest
load (`StressPeakRatio`, load over limit). The probe names the peak joint by its child part, which is `MK1Fuselage`; the FL-T tank joint's own ratio was not
separated out in this run.

| Case | Peak joint ratio | Steer start | Notes |
|---|---|---|---|
| Wheel and gimbal, before | 96.1 % (MK1Fuselage) | 13 % to 60 % in one tick | the post-steer swing (omega +0.08 to -0.09 rad/s) carries the peak |
| Gimbal only, before | 96.1 % | identical | wheel switched off, same numbers: the gimbal drives the peak |
| Wheel only (throttle 0), before and after | 20.6 % | none | the wheel alone is small |
| Wheel and gimbal, after (this plan) | 79.2 % (MK1Fuselage) | 35 % to 52.6 % | the same steer |

Kerbal X (stock, same steer, earlier probe): the release step was about 0.7 rad/s^2 in one tick (alpha +0.20 to -0.51), joint peak 15 % to 37.7 %. The
edges are now continuous (see Change). The Kerbal X peak after the final change was not re-measured.

## Cause

1. **The gimbal moved at once.** The sim applied a nozzle's commanded deflection in one tick. The install's config gives the moho craft's engine
   (`LiquidEngineLV-TX87`) `gimbalResponseSpeed = 15` with `useGimbalResponseSpeed = true`. The parser read it (`EnginePartData`), but nothing used it.
   The result is a lateral thrust step at the nozzle, a force step through the stack. Repo doc 09 section 5.1 records this as not implemented.
2. **A release stopped a spinning craft in a fraction of a second.** The rate loop's response time (0.25 s) and the hold's rate gain (11.2 /s) asked for a
   stop that saturated every actuator in one tick: alpha flipped from +0.2 to -0.5 rad/s^2, a load step on the joints.
3. **The key input was a step** (0 to full in one tick). The original ramps keyboard axis input.

The stress model itself is sound. `JointStressSolver` charges each part with its external force and moment minus its own inertia at the rigid body's
acceleration (`m (a + alpha x r + omega x (omega x r))`), and sums the far side toward each joint. Wheel torque is internal to the craft, so it is not an
external moment on the whole vessel; the whole-vessel alpha already carries it. Thrust and the nozzle's deflection enter as external force and moment at the
engine's part. The finite-difference alpha at 30 Hz is smooth on this craft (omega 0.0025, 0.0077, 0.0430 rad/s over successive ticks), so it is not noise.
Joint break limits come from the child part's `breakingForce` (or a size default with a floor per tonne held) in `PartJointStrength`. The FL-T tank configs
were not identified in this craft file, so that comparison is not done here.

## Change

- `FlightControls.GimbalMount` gets `ResponseSpeedRadPerSec` (0 = answers at once). `DemoFreePlaySession.BuildGimbalMountsForVessel` fills it from the
  part's `gimbalResponseSpeed` when `useGimbalResponseSpeed` is true. **Units are an assumption: degrees per second**, which the config values suggest (15 deg/s
  swings a 5 degree cone in a third of a second). To be checked against the original's gimbal behaviour before a release.
- `FlightControls.GimbalSlewRate` picks the slowest positive response speed of the mounts.
- `ControlHandover` (new, `sim/Physics/ControlHandover.cs`), owned by the flight session and passed through `AdvancePowered` and `ControlTorque`:
  - **press ramp:** a commanded rate moves to its key value over 0.2 s;
  - **release:** the rate starts from the craft's measured rate and falls at 0.3 rad/s^2 (not from the key's old command, which the craft had not reached,
    and which kept the spin going);
  - **actuator lag:** the torque demand reaches the wheels and nozzles through a first-order lag of 0.15 s;
  - **gimbal slew:** the nozzle fraction moves toward its command at the response speed.

## Owner design choice (improves on the original)

- The **actuator lag** (0.15 s, first order) is physical: an actuator and the mass it moves take time. The owner approved it on 2026-11-27 ("in real life
  anything will have delay because of mass"). It is our curve, not a copy of the original's. The press ramp (0.2 s) and the release decel (0.3 rad/s^2) are our
  numbers, for the same reason.

## Outcome

- Moho probe: peak 96.1 % to 79.2 %, under 100 % with a gentle 0.5 s steer. The steer-start step is halved (60 % to 52.6 % at the same tick count, with the
  first tick at 35 %).
- The post-steer swing (omega to about -0.09 rad/s) remains. Settling is about as before (the swing decays over a few seconds); it was not timed to a number.
- The owner's break at a larger steer or a longer post-steer swing is not reproduced at 0.5 rad/s for 0.5 s. A stronger steer is the next probe.

## Test changes (expectations moved to the new physics, not loosened)

- `GimbalEndToEndTests.ThrottledPitchCommandDeflectsTheNozzleAndTurnsTheCraft`: the window goes from 2 steps to 6 steps (0.1 s to 0.3 s), since the press ramp
  and actuator lag delay the torque by design. The threshold is unchanged.
- `RoverRollInputTests.LandedRover_RollKey_TurnsTheCraftAboutTheRollAxis`: checked over 15 steps (0.3 s) instead of one. The peak roll rate is 0.0062 rad/s with
  the ramp and lag (it was above 0.01 before), so the threshold is 0.004. The tyres damp a spin on the ground harder than the stiff response did; a slower
  rover response is expected from the ramp.

## New fast tests

`tests/Periapsis.Sim.Tests/ControlHandover2083Tests.cs`, five tests with no install: the press ramp bound, the release from the measured rate and its decel
bound, the actuator lag response, the gimbal slew bound, and the gimbal slew rate taken as the slowest nozzle with a speed.

## Verification

- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data `Passed!` 1378, Sim `Passed!` 6207 (1 skipped), 0 failed.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Open

- The FL-T800/FL-T400 tank joint's own ratio and break limit were not separated out (the probe reports the highest joint). A per-joint log is the next step.
- Gimbal response speed units (degrees per second assumed).
- The steering edges (ramp, release decel, lag) change the feel of every craft. The owner should check them in the head before a release.
- A harness run of the moho craft was not done; these numbers are from the in-process sim probe, which runs the same session path the head uses.
