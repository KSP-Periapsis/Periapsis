# Plan 677 - A loaded stage left burning keeps thrusting

**Branch:** `677-loaded-vessels-keep-burning`. **Fixes:** the first sentence of the known-bugs entry "Sound that is still missing" ("Other vessels never burn in the sim ..."), removed there.

## Problem

Only the controlled vessel thrusted. A stage dropped with its engine lit was stepped as a point mass with drag and no thrust (`StepDebrisInBubble`), so it went silent and flew on ballistically, and the head drew no plume for it (`SimPresentationAdapter` gave non-primary vessels no burning set). In the original, a loaded vessel near the active one keeps its running engines burning: thrust, propellant, plume, sound, with nobody steering it and the throttle as it was left.

## Fix

- `DemoFreePlaySession.DebrisBurn.cs` (new): `TryPrepareDebrisBurn` finds a piece's lit engines (`ActiveEngines.BuildThrusterGroups` over its own activated set, thrust limiters and modes, its own inventory), cached per part list (`DebrisEngineScan`: rebuilt only when the activation, limiters, modes, throttle or tank layout change; a dry feed is remembered). A group of throttle-locked engines (solid motors) burns at full thrust whatever the throttle (as the controlled vessel's does, plan 411); the others burn at the piece's throttle, and a piece at zero throttle with only liquid engines coasts.
- `StepDebrisInBubble` (`DemoFreePlaySession.Debris.cs`): for a burning piece the bubble sub-steps go through `PoweredPhysics.StepWithAttitude` (or `Step` with no atmosphere) with the piece's groups, thrust along its own attitude (`ActiveEngines.ThrustAxisBody`), so air drag and its stored turning rate move it (it tumbles, nobody steers), its propellant is drawn and written back (`World.ReplaceInventory`; not with `UnlimitedPropellant`), its mass follows. The engines that burned go to `_debrisBurning` (cleared each step) and out through `RenderFrameSnapshot` (`SimPresentationAdapter.Capture` `burningPartsOfVessel`), so the head draws the plume and plays the engine sound (plan 399's remote engines) of a piece that is burning, not of one that is dry.
- Throttle "as left": `WorldVessel.Throttle` (already saved) is set on the controlled vessel just before a split (`SyncThrottleToWorld`: staging/decoupling, parts torn off by an impact or heat) and `World.DecouplerSplit`/`RemoveParts` copy it to the pieces that hold lit engines. The head reads it with `DemoFreePlaySession.OtherVesselThrottle` (`OtherVesselNodes.ThrottleOf`, `FlightSound.AddOtherVessels`), so a piece's plume and sound follow it (a solid motor stays full).
- Range: only unpacked pieces burn, the ones inside the physics bubble (`VesselActivationRanges`: 2 km unpack and 25 km pack in the air, the orbit row in space; plan 522). A piece that leaves the bubble goes on rails and stops thrusting, as an unloaded vessel does in the original; a stage that goes on burning in vacuum is out of the bubble in seconds, one in the air stays loaded far longer.
- `[H]` (the install holds no data for them): engines spool instantly on a loose piece (the controlled vessel's spool keys are not applied), a piece's electric engines (ions) coast because it runs no charge pool, no gimbal or control torque (nothing steers it).

## Outcome

`DebrisBurn677Tests` (install-backed, vacuum at 300 km, Kerbal craft with a liquid stage or a solid booster below a decoupler): a dropped liquid stage left at full throttle gains 178.4 m/s over the pod in 3 s, uses 205.5 kg, and its engine is in the burning set; the same left at zero throttle gains 0.000 m/s, uses 0.000 kg; a solid booster left at zero throttle gains 205.8 m/s, uses 356.1 kg, burning set true.

Harness (`-harness launch`, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_LAUNCH_STAGE_EVERY=2`, CPU Test 600, a stage press every 2 s), `origin/main` against this branch:

| | origin/main | 677 |
|---|---|---|
| altitude at the end | 2585.1896 m | 2551.726 m (the stages dropped lit now keep burning and thrust beside the craft; not traced further, the run is deterministic) |
| vertical speed | 114.6358 m/s | 112.5203 m/s |
| parts at the end | 35 | 35 |
| `pw.nearby` at presses 3, 4, 5, 6 | 13.22, 2.56, 1.69, 5.12 ms | 12.89, 3.95, 4.02, 6.11 ms |
| wall time of presses 2 to 6 | 47.6, 45.2, 42.0, 34.9, 27.8 ms | 41.0, 46.0, 38.0, 34.5, 40.0 ms (frame times vary 10 to 20 % from run to run) |

The first press is unchanged (no piece burns yet); the extra 1 to 2 ms at later presses is the stage still burning beside it (groups cached per part list; nothing is rebuilt per step). Kerbal X `launch` (30 s): 3896.5934 m, 265.0275 m/s, stage 6, 70 parts on both builds (its boosters are burnt out when they drop, so it does not change). One picture of the Kerbal X's two boosters, dropped lit and still burning with their plumes, was taken with `PERIAPSIS_FX_SHOTS` (`PERIAPSIS_LAUNCH_STAGE_EVERY=2`, a shot at 9 s of the launch scenario; not committed, it shows install content).
