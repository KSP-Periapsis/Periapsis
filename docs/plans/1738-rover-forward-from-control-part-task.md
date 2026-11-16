# 1738 task: rover drives and steers along the controlling part's facing

Plan: `1738-rover-forward-from-control-part.md`. Branch `1738-rover-forward-from-control-part`.

## Steps

- [x] Install data: `CONTROLPOINT` blocks of the command parts (default point has no orientation), `ModuleDockingNode` reference, the lander can's
  internal window cameras (`muprobe xforms`, scratchpad build, read only).
- [x] `sim/Craft/DriveFacing.cs`: facing per part, body map, horizontal projection with the near-vertical cut.
- [x] `DemoFreePlaySession.ControlDriveFacing` (cached by part list and chosen part) and `PrimaryContactElements` (read only).
- [x] `BuildContactElements` takes the facing; the left-behind craft passes null.
- [x] `WheelSteering.AheadAxis` and `WheelSteerAxis` (primary vessel).
- [x] `ControlFacing1738Tests` (7).
- [x] Negative control: the rotated-lander test fails with the old rule (the facing argument forced to null), passes with the change.
- [x] Quick tier, install-backed targeted tests, harness on three craft against a baseline build of `origin/main`.
- [x] Commit on the branch, squash-merge into `main` from a fresh worktree of `origin/main`, push; merge `origin/main` into
  `experimental-native-modssupport` and push (hashes in the hand-back).

## Checks

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): `Periapsis.Data.Tests` 1346 passed; `Periapsis.Sim.Tests` 6184 passed,
1 skipped, 0 failed (6181 before plus 3 pure tests). Two `Passed!` lines.

Install-backed, targeted (`--filter "Wheel|Steer|ControlFacing|Rover|Plane|ControlFrame|ContactElement|Ground"`): 601 passed, 2 skipped (no install
needed), 0 failed. This includes `WheelSteering228Tests`, `RearWheelSteerTests` (1732) and the plane tests.

`ControlFacing1738Tests` (install tier): 7 of 7 pass.

Build: `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors. `sim` and tests: no `warning CS` lines.

## Harness (`-harness wheels -site runway`, `--audio-driver Dummy --max-fps 30`, temp `-saves`/`-content-settings`/`-game-settings`, `-install` the reference install)

Each craft run on this build and on a baseline build of `origin/main` (a detached temp worktree).

| Craft | Build | noseClockwise | hingeClockwiseMax | spinAboutLeft (frames) | turnSense.within | exit |
|---|---|---|---|---|---|---|
| Crater Crawler | new | 185.189 | 15.708 | 591.679 (2400) | true | 0 |
| Crater Crawler | origin/main | 185.189 | 15.708 | 591.679 (2400) | true | 0 |
| Bug-E Buggy | new | 315.782 | 31.416 | 864.972 (1915) | true | 0 |
| Bug-E Buggy | origin/main | 315.782 | 31.416 | 864.972 (1915) | true | 0 |
| testrover (owner's copy) | new | 28.171 | 0 | 292.332 (685) | **false** | 1 |
| testrover (owner's copy) | origin/main | 28.171 | 0 | 292.332 (685) | **false** | 1 |

Crater Crawler `partState` (first 150 lines) identical between the two builds. The testrover's failure is not caused by this plan: the baseline
gives the same numbers and the same exit. Plan 1734 recorded the same craft exiting 1 on `steerWorldWithin`; the `turnSense` criterion also fails
on it (no steering hinge turns clockwise, max 0). Not fixed here.

The driveFacing values (the probe, before the harness): the Crater Crawler's and the owner's testrover's controlling lander can has facing body
(0, -1, 0) (`landerCabinSmall` at identity). On both craft the old rule also gave body -Y (their wheels' suspension runs along body Z), so the W
direction on these craft does not change. Per wheel, the new and old forward agree to 1e-12 on the Crater Crawler.

## Docking port

The Crater Crawler has `dockingPort2` and `dockingPort3`. The test controls the craft from `dockingPort2` (`World.SetControlPart`), steps the session,
and checks each wheel: along the port's horizontal face where the face is not vertical to the wheel, else along the old rule. Passes. Every stock
docking port in the install declares a unit facing (`PartFacingAxis`).

## Open decision for the owner

- **Which window of the lander can.** The lander can (`landerCabinSmall`) has two window cameras in its internal model (`transform_window_upper`
  and `transform_window_lower`, `Squad/Spaces/landerCabinSmallInternal`). Read with the room-to-part map of `docs/32` (section 4, [P]): the upper
  window looks along part -Z, the lower along part +Z with a downward tilt. The rule uses part +Z (the lower window's horizontal side, and the
  side the owner's "window faces down" note matches). Body -Y on the stock build. If the owner means the upper window, the facing is the opposite
  sign and the W direction flips on the lander; one line in `DriveFacing.PartFacingAxis`.
- The owner's testrover already drives body -Y today, and the rule keeps it. The plan changes the W direction only for craft whose facing is
  horizontal and differs from the old rule (checked by the rotated-lander test). The owner should confirm this against a live drive if the
  complaint was about a different craft.
- The control-point choice (`forward` 90,0,0, `reverse` 0,0,180) is not kept in the flight, so only the default point is read.

## Harness check not done

No drawn picture of the owner's window side was compared with the drive: the wheels scenario saves a close shot of the gear (`harness-wheels.png`),
which does not show the cabin's windows. The measured facing is from the model data, not from a picture.
