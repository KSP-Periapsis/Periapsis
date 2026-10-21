# 460 - Harness sweep after plans 435 to 453

**Status:** DONE (2026-10-21). Godot head harness only; no `sim/` change. Follows plan 431.

## Problem
Eighteen plans (435 to 453) merged in one evening. A regression sweep of every scenario in the default-craft table of `godot/README.md` (plan 452), each run once with its defaults (no `-craft`, no `-site`), `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, and a fresh `-out`, `-saves`, `-content-settings` and `-game-settings` per run. Exit code 0 is a pass; the harness exits 1 when a check fails.

## Result (39 scenarios)
| Scenario | Default craft, site | Result | Note |
|---|---|---|---|
| `staging`, `forces`, `gimbal`, `gimbal-sense`, `fuel-flow`, `chute`, `linked`, `variants`, `heat`, `glow`, `sound`, `resources`, `hud-layout`, `ascent`, `plumes`, `smoke` | Kerbal X, pad | pass | |
| `partwindow` | Kerbal X, pad | fail, fixed (stale) | below |
| `input` | Kerbal X, pad | fail, fixed (stale) | below |
| `report`, `vessels`, `burnbands`, `navballarc`, `navball`, `warp`, `map`, `deploy`, `eva` | Kerbal X, orbit | pass | `report` now exits 0 (it exited 139 in plan 431) |
| `manoeuvre` | Kerbal X, orbit | fail, fixed (stale) | below |
| `docking`, `targeting` | Space Station Core, orbit | pass | plan 453 |
| `surfaces`, `wheels`, `gearlights` | Aeris 4A, runway | pass | |
| `mirror-parity` | Aeris 4A, runway | fail, fixed (harness) | below |
| `turns` | Aeris 4A, orbit | pass | |
| `rcs` | Kerbal 2, orbit | pass | |
| `messages` | Ariane 5, pad | pass | |
| `landing` | Two-Stage Lander, orbit | pass | |
| `iva` | Kerbal 1, pad | pass | |

39 of 39 pass after the four fixes; no game regression was found (the failures were stale expectations and one harness defect).

## Failures
| Scenario | Failing check | Cause | Fix |
|---|---|---|---|
| `partwindow` | "drag by the title bar: the window moved by the drag", moved (40, -2.7), dragged (40, 30) | stale: a part window stays on screen (`DraggablePanel` clamps it) and the engine window is tall now (plans 410 on added rows), so a drag down from near the bottom edge is cut short | `PartWindowCheck` drags up when under 40 px of room remains below the window |
| `input` | "the warp-faster key (the Period position) must raise the warp, it is 1" | stale: plan 436 refuses an on-rails rate in the atmosphere and keeps the present rate, shown as refused (`FlightInput.RefusedRate`); the pad is in the atmosphere | `CameraInputCheck.Keys` accepts a raised rate or a refused one (the point of the check is the key at the Period position being read) |
| `manoeuvre` | "retimed node at 12191, expected 12680" (the node never moved: `retimeHits` 0) | stale: with the craft at the screen centre the far side of the ring of the 3.0e6 m camera reached x = 365, under the node panel (it covers the left of the screen to about x = 410), so the retime drag never reached the map | camera 5.0e6 m (ring far side at about x = 540) |
| `mirror-parity` | `NullReferenceException` in `MeasureCull` | harness defect: `Image.SavePng` does not create the `-out` folder, so on a fresh folder every screenshot of a run failed ("FileNotFound", silently, as a log line) and the one check that reads its own shot back hit a null image | `Boot` creates the `-out` folder at start |

Not a failure but worth knowing: a harness process killed from outside (exit 127 or 255, the log ends mid-run with no error, no JSON) appeared four times on `manoeuvre` while other agents were running; the same build then completed in 4 min 20 s. An abrupt end with no message is a kill, not a verdict: rerun it.

Left alone as asked: robotics rotors (step 06), large-craft staging performance, the inventory UI scenario.

## Files
| File | Change |
|---|---|
| `godot/Scripts/PartWindowCheck.cs`, `Hub/CameraInputCheck.Keys.cs`, `Map/ManoeuvreCheck.cs` | Modify: stale expectations brought to the current behaviour |
| `godot/Scripts/Boot.cs` | Modify: the `-out` folder is created at start |
