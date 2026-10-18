# Plan 338: the flight camera and readouts use the craft's own body

**Status:** DONE (2026-10-18). Godot head and shared `sim/` (Unity frozen). Branch `338-camera-up-bodies`.

## Problem

Owner bug, after the debug window (plan 332) landed the craft on the moon: the camera was not level with the ground, its up was wrong, the craft was not in view and the horizon curved as if the camera were far above; the HUD surface speed read 0.0 while driving a rover there.

## Causes

1. **Godot `Boot.PoseNodes` measured everything against the launch body** (`_boot.BodyId`): the radial up that `OrbitCamera.SetUp` takes (plan 330) was the vector from the *launch body's* centre to the craft, the ground plane was calibrated against it, and in the `-abs` precision modes the scene origin followed it. With the craft on another body the "up" was the direction towards that body from home: 85 degrees off the vertical on the moon, so the orbit offset (pitch about that up) put the camera sideways or underground and the craft out of view. `CameraCollision` (plan 333) had the same assumption (the launch body's node, record and, with the launch site's collision world, the space centre's buildings placed in the moon's frame).
2. **HUD surface speed**: `BuildFlightHudSnapshot` computed it only for a body with a rotation period. `StockBodyConfigGenerator` writes `rotPeriod` for the home body only ("other bodies stay non-rotating"), so on every other body the surface speed was 0 while the view-mode speed (`TryGetPrimaryViewSpeed`) read the motion. The vertical speed, heading, height over terrain, view-mode speed and the other readouts already used the craft's dominant body (checked, below).

## Fix

- `Boot.CurrentBodyId` (the primary craft's dominant body, the launch body when there is no craft) replaces `_boot.BodyId` in `PoseNodes` (radial up, scene origin) and `CameraCollision` (`CollisionBodyId`: the launch body in the hub, the craft's body in flight; the space centre's collision world only on the launch body). A change of body (debug placement or a sphere-of-influence crossing) resets the ground plane calibration (`_groundBodyId`). `UpdateSky`, the evasion chute and the focus code already read the dominant body.
- `DemoFreePlaySession.BuildFlightHudSnapshot`: the surface speed is `velocity - SurfaceVelocity(position, period)` whatever the period (none = zero surface motion), as the vertical speed and the view speed already did.

## Verification

- Harness `deploy-debug` gained `cameraUp` checks (`DeployDebugCheck.Flight.cs`): after a debug landing on the moon at (60, -30) and (-85, 10), on another planet at (20, 200), on the home body at (45, 20), and in a moon orbit, the camera's up is within 0.1 degree of the vertical read from the craft's body-relative position, the camera has no roll against it, the craft is on screen at the orbit distance, the head's current body is the craft's, and the HUD surface speed equals the craft's own surface-relative speed (height over terrain 0 to 10 m when landed).
  - Before the fix (same run, Boot.cs reverted): 85.4, 85.4, 40.6 degrees off and 51.8 in the moon orbit; camera 43.8 m below the craft's horizon at (-85, 10); the head's body was the launch body.
  - After: 0.0, 0.0, 8.5e-7, 0 and 8.5e-7 degrees; camera 7.65 m above the craft on all; surface speed equal to the expected within 1e-9 (moon at rest 6e-8, moon orbit 520.97 m/s).
- Unit `BodyReadouts338Tests`: a rover on a debug-landed moon (no spin, and two spin periods) drives to about 12 m/s; the HUD surface speed is 11.7 (was 0.00 on the non-spinning moon), vertical speed 0, height over terrain 0.78 m.
- Sphere-of-influence change in flight: the head reads the dominant body every frame, so a crossing gives the same state as a debug orbit round the other body (checked by the moon-orbit case); a real crossing was not flown.
- Other readouts reviewed for a home-body assumption: heading, pitch, vertical speed, height over terrain, view speed, sky, effects all take the craft's body; the sim's `PadBodyId` uses are all guarded by pad conditions. The harness's own `deploy-debug` `landed` check at (5, -60) fails: that spot is open sea since plan 333 (the craft floats, `IsLanded` false); pre-existing, left.
