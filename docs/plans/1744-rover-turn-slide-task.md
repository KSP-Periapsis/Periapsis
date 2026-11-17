# 1744 task: a rover turning at 10 m/s slides

Plan: `1744-rover-turn-slide.md`. Branch `1744-rover-turn-slide`. Worktree used: `C:/tmp/p1744-grip` (removed after the merge).

## Steps

- [x] `steeringMaxAngleCurve` parsed from `ModuleWheelSteering` into `WheelSpec.SteeringMaxAngleCurve` (`WheelPartData.cs`).
- [x] `ContactElement.SteerLimitRadians` takes `min(steeringCurve, steeringRange × maxAngleCurve(speed))`; parts without the curve unchanged (`GroundContactDynamics.cs`).
- [x] Tests: `SteerSpeedCapTests` (4 facts, no install); `RoverTurnYawTests` (Crater Crawler on the runway, install-backed, replaces the synthetic rig).
- [x] Docs: `docs/21-part-animation.md` §3.3b, `steeringMaxAngleCurve` **[P]**.
- [x] Quick tier: `Periapsis.Data.Tests` 1352 passed; `Periapsis.Sim.Tests` 6205 passed, 1 skipped (6206).
- [x] Install-backed wheel, rover, tyre, steer and ground classes (24 classes, 250 tests): all pass; no existing test needed changing.
- [x] Warnings: `dotnet build Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- [x] Contact cost: three alternating runs of the steer window (before and after), per physics step, see the plan Outcome.
- [x] Before and after on `RoverTurnYawTests` (origin/main source with the test file, then the branch).

## Measurements

Crater Crawler (`Ships/SPH`, ten TR-2L wheels), runway, throttle to 10 m/s, throttle off, full steer 2 s. Mean over 0.5 to 2.0 s.

| | origin/main | this branch |
|---|---|---|
| steer angle (window range) | 20.00 deg (flat) | 7.07 deg (6.44 to 7.77) |
| speed (mean; end) | 6.80 m/s end | 8.89 m/s mean; 8.29 end |
| yaw about world up | -28.65 deg/s | -22.10 deg/s |
| outer-axle Ackermann (wheelbase 5.351 m) | 53.0 deg/s (at 20 deg) | 23.6 deg/s (at 7.07 deg) |
| sustained lateral (0.5 s blocks) | 0.228 g | 0.326 g |
| yaw sign flips, min tilt dot | 0, 1.000 | 0, 1.000 |

Notes:
- The main run fails the steer range assertion (20 deg), which is the bug.
- The lateral figure is taken against the velocity at the start of each 0.5 s block. The main run slides and loses speed faster, so
  its lateral figure is not a slip measure and is lower. Read the steer and yaw rows as the evidence.
- The Ackermann wheelbase is the front-most and rear-most steered axles. The middle three axles steer with the same angle and
  scrub, so the two-group centroid model (3.55 m) gave 35.6 deg/s and was dropped.

Contact cost (`RoverTurnYawTests` steer window, ms per physics step, mean over the 2 s window, three alternating runs each):
origin/main 2.01, 2.10, 2.15; this branch 2.36, 2.46, 2.11. The scenarios differ (the capped rover is at other speeds and
contact states), so this is a wall-clock check of the whole step, not a clean solve-cost comparison; the spread within one tree
is about 2.0 to 2.5 ms.
