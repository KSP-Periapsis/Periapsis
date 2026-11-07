# 1541 - Harness sweep after plans 1516 to 1540, and a harness launched without `--`

**Status:** DONE (2026-11-07). Follows plans 460 and 497.

## Problem
1. An agent put `-harness` before the `--` separator. Godot ignored it and the start menu opened on the owner's desktop.
2. Twenty-five plans (1516 to 1540, plus 1542) merged in one day: a regression sweep, and the reference launch distances had moved.

## Task 1: `-harness` before `--`
`BootRouting.HarnessBeforeSeparator(engineArgs, userArgs)` (pure, `data/Content/BootRouting.cs`, tested in `BootRouting272Tests`) is true when `OS.GetCmdlineArgs()` holds `-harness` and `OS.GetCmdlineUserArgs()` does not.
`BootFlow._Ready` then puts the window in background mode (hidden off-screen), pushes an error that names the fix and quits with exit code 2: nothing starts, no menu. (Treating it as a harness run was rejected: other options such as `-saves` would also have to be read from the engine's arguments in a dozen places.)
Run both forms: `... --path godot -harness selftest` exits 2 with the error; `... --path godot -- -harness selftest` runs (65 checks passed).

## Task 2: sweep
Stock install, one launch at a time, `--audio-driver Dummy --max-fps 30`, `PERIAPSIS_QUALITY=0`, temporary `-out`, `-saves`, `-content-settings`, `-game-settings`, no screenshots looked at. Each failure re-run on a worktree of `48618c36` (main as of plan 1515).
Results are in the Outcome below.

### Reference launch distances
Kerbal X `launch` and CPU Test 600 (stage every 2 s) read 3887.1957 m and 2525.2172 m, not 3896.50 m and 2551.73 m. `48618c36` already reads 3887.1957 m. The cause is plan 1485's fixed physics tick (a harness frame is one tick, 30 Hz by default instead of the old 60 Hz step):

| `-physics-hz` | Kerbal X `launch` altitude at 30 s | vertical speed |
|---|---|---|
| 30 (default) | 3887.1957 m | 264.7869 m/s |
| 60 | 3896.5934 m | 265.0275 m/s |
| 120 | 3894.6635 m | 264.9651 m/s |

CPU Test 600 with a stage every 2 s: 2525.2172 m at 30 Hz, 2553.2867 m at 60 Hz (the old 2551.73 m is 0.06 % away). The figures depend on the step by up to 0.25 % and do not converge monotonically, so this is step size, not a bug. `docs/plans/orchestrator-guide.md` now lists both sets.

## Outcome
Run on `origin/main` at `8b32bbed` (plan 1539) plus this branch (plan 1542's and 1538's merges came after; their `deploy` run, and `launch` above, were on the same tree). 61 launches, each once:

| Scenario group | Result |
|---|---|
| Kerbal X, pad: `staging`, `forces`, `gimbal`, `gimbal-sense`, `fuel-flow`, `chute`, `linked`, `variants`, `heat`, `glow`, `sound`, `resources`, `hud-layout`, `ascent`, `plumes`, `smoke`, `pad-idle`, `launch` | pass (18) |
| Kerbal X, pad: `partwindow` | FAIL (`eva` window positions); same on `48618c36`: old |
| Kerbal X, pad: `input` | FAIL: stale expectation after plan 1540 (the stage bar now follows the stage's dV fraction, the check read the fuel fraction); fixed in `CameraInputCheck.Keys.cs`, passes. `48618c36` passed: a regression of the harness, not the game |
| Kerbal X, orbit: `vessels`, `burnbands`, `navballarc`, `warp`, `map`, `manoeuvre`, `deploy`, `eva` | pass (8) |
| Kerbal X, orbit: `report` | FAIL (`revert`, 2 vessels); same on `48618c36`: old |
| Kerbal X, orbit: `navball` | FAIL (rim fit); same on `48618c36`: old |
| Space Station Core, orbit: `docking`, `targeting`, `grapple` | pass (3) |
| Aeris 4A: `surfaces`, `wheels`, `gearlights`, `mirror-parity`, `turns` | pass (5) |
| `rcs`, `messages`, `landing`, `iva` | pass (4) |
| Flow: `boot`, `editor`, `settings`, `pause`, `version` | pass (5) |
| Flow: `hub` | FAIL (building haze over the terrain rule, 3000 to 6000 m); passes on `48618c36`; not found on 1516's build, fails from 1521: see known-bugs |

Not run: the 70 other editor, career and mod scenarios and `tour`, `terrain-lod`, `physics-rate` (long or not in 497's list). Failures that are not small and clear are in `known-bugs.md` with their numbers.
