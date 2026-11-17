# 1743 task: a rolling tyre's sideways grip follows its slip angle and its load

Plan: `1743-tyre-grip-curve.md`. Branch `1743-tyre-grip-curve`. Worktree used: `C:/tmp/p1743-grip` (removed after the merge).

## Steps

- [x] Grip-curve constants and `GroundContactDynamics.TyreSidewaysGripFactor` (slip term, load term, install ratio `TyreLimitShare`).
- [x] Sideways cap of the rolling wheel (`Friction`): slip angle from the contact's speeds, zero below 0.5 m/s; ellipse on the new cap.
- [x] Braked and driven caps unchanged (upright braking and driving unchanged to the printed digits).
- [x] Tests: `TyreGrip1743Tests` (4 facts: slip curve, load term, no reference load, settled-craft sideways grip at nine slip angles).
- [x] Measurements (temporary `TyreBench1743Tmp.cs`, not committed): curve, upright drive, brake, hard turn, solve cost. Baseline worktree of `origin/main` (`C:/tmp/p1743-base`, removed).
- [x] Warnings: `dotnet build Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- [x] Targeted install-backed and wheel classes (filter `GroundContact|Rover|Wheel|GroundFriction|LegLanding|HullContact|EvaRagdoll|Tyre`): 283 passed, 1 skipped, 0 failed, of 284.
- [x] Quick tier (`Tier!=Install&Tier!=Slow`): Data 1346 of 1346 passed; Sim 6201 passed, 1 skipped, 0 failed, of 6202.
- [ ] Commit on `1743-tyre-grip-curve`, squash-merge into `main` from a fresh worktree, push; merge `origin/main` into `experimental-native-modssupport`, build, push.

## Outcome

### Sideways grip curve (settled four-wheel craft, sliding at 6 m/s, one outer step of 0.02 s; grip = sideways speed change / (step × g))

| slip angle (deg) | main | branch |
|---|---|---|
| 2 | 0.80 (cap is 0.8 · N at every angle) | 0.799 |
| 4 | 0.80 | 0.799 |
| 6 | 0.80 | 0.799 |
| 8 | 0.80 | 0.799 |
| 10 | 0.80 | 0.789 |
| 12 | 0.80 | 0.771 |
| 15 | 0.80 | 0.744 |
| 20 | 0.80 | 0.699 |
| 30 | 0.80 | 0.693 |

Main is 0.80 by construction (not separately measured with the curve probe). Max sideways grip is unchanged (0.80 at the peak, 8 degrees). The floor is 0.693 = 0.867 · 0.80, which is `TyreLimitShare`.

### Load term (unit facts, `TyreGrip1743Tests`)

- Factor at 2 times the equal share: 2^-0.15 = 0.901; at half: 1.11. Clamped at 1.2 (load to 0.1 %) and 0.8 (load to 1000 times).
- No reference load: factor 1.

### Upright driving and braking (one scenario each, rover 1 t, four motorised and braked wheels)

| measure | main | branch |
|---|---|---|
| drive, speed at 5 s (m/s) | 14.937 | 14.937 |
| drive, speed at 10 s (m/s) | 18.719 | 18.719 |
| drive, distance in 10 s (m) | 131.890 | 131.890 |
| brake from 10 m/s, stop distance (m) | 6.696 | 6.696 |

### Hard turn (10 m/s, throttle 0.3, full steer 0.5 rad on the front wheels, 3 s; one scenario)

| measure | main | branch |
|---|---|---|
| max tilt (deg) | 2.41 | 2.16 |
| max slip angle (deg, speed over 2 m/s) | 7.80 | 6.66 |
| yaw rate at the end (deg/s) | -46.6 | -40.7 |
| speed at the end (m/s) | 8.99 | 9.21 |

The craft neither slides past the 8-degree peak nor tips in this scenario. Not run: a faster turn, which may pass the peak; the owner's "testrover" and "test2" craft table from plan 1740 (that doc is not in this repository, so no craft table was re-run).

### Contact solve cost (per outer step, four free wheels, best of 5 repeats per run; three alternating runs)

| run | main (ms) | branch (ms) |
|---|---|---|
| 1 | 0.1024 | 0.1028 |
| 2 | 0.1007 | 0.1090 |
| 3 | 0.0988 | 0.0991 |
| mean | 0.1006 | 0.1036 |

Branch is about 3 percent above the mean of main; the spread within a tree is about 10 percent, so it is within noise. The new work per rolling wheel substep is one `atan2`, one `pow` and a few multiplies, with no allocation.

### Builds and tests

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Targeted classes (284 tests, 283 passed, 1 skipped, 0 failed).

### Not verified

- Full suite: not run (the orchestrator runs it on the merged result). Quick tier: both `Passed!` lines, numbers above.
- The plan 1740 craft table (`testrover`, `test2`): plan 1740 is not in this repository, so it was not re-run; the hard turn above is the only craft scenario.
- Godot harness scenarios (rover driving in the game) were not run; the numbers above come from the contact model in unit scenarios.
- The build-up from zero slip is not modelled (see the plan's "Not done").
