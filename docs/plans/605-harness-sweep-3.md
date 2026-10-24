# 605 - Harness sweep after plans 503 to 604

**Status:** DONE (2026-10-24). Godot head harness only; two stale harness expectations fixed. Follows plans 460 and 497.

## Problem
About 80 plans (503 to 604) merged since plan 497. A regression sweep of every scenario in the default-craft table of `godot/README.md`, each run once with its defaults (no `-craft`, no `-site`), `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, a fresh `-out`, `-saves`, `-content-settings` and `-game-settings` per run, on `origin/main` at `5a8cc8af`. Exit code 0 is a pass; the harness exits 1 when a check fails. Scenarios were run up to four at a time, which is why timing-sensitive checks were repeated alone.

## Outcome (39 scenarios)
| Scenario | Result |
|---|---|
| the 18 Kerbal X pad scenarios, 8 of the 10 Kerbal X orbit ones, `docking`, `targeting`, `surfaces`, `wheels`, `gearlights`, `mirror-parity`, `turns`, `rcs`, `messages`, `landing`, `iva` | pass (37) |
| `map` | fail, fixed (stale), below |
| `eva` | fail, fixed (stale), below |

39 of 39 pass after the two fixes (both re-run alone). No game regression was found; nothing is filed in `known-bugs.md`.

| Scenario | Failing check | Cause | Fix |
|---|---|---|---|
| `map` | "the clock never ran faster than 0,9 s a frame: no warp" (`warpHere`: 412 s covered, stopped 4.97 s before the point, largest step 0.944 s a frame) | stale: plan 602 gives each body the install's warp limits; at the scenario's 100 km orbit Kerbin allows 100x, not 1000x, so a fast (about 9 ms) harness frame steps 0.94 s | `MapCheck.Encounters.cs` threshold 0.5 s a frame (1x is 0.017 s) |
| `eva` | `packBurn` deltaV 7.737, expected 10.356 (clip `jp_suspended` is `FloatJetpack`, correct) | stale: plan 575 ramps the jetpack push from 0.2 to full over 0.75 s, which costs `RampSeconds * (1 - StartFraction) / 2` = 0.3 s of full thrust | `EvaCheck.Controls.cs` expected dv uses the ramped time |

## Reference launches
| Run | Plans' figures | Now |
|---|---|---|
| Kerbal X `launch` | 3896.5029 m, 265.0219 m/s, stage 6, 70 parts, UT 11730.7031 | identical to every printed digit; frame mean 7.1 ms, p95 12.4 ms, worst after warm-up 70.6 ms |
| CPU Test 600, `PERIAPSIS_LAUNCH_STAGE_EVERY=2` | 2587.3252 m, 114.7269 m/s, stage 1, 35 parts | 2587.3261 m, 114.7266 m/s, stage 1, 35 parts (0.9 mm and 0.3 mm/s off; reads 2587.33 as the bench README says; plans 572 to 582 changed thermal and part state since the last record); frame mean 13.1 ms, p95 22.5 ms, 7 frames over 50 ms after warm-up |

## Files
| File | Change |
|---|---|
| `godot/Scripts/Map/MapCheck.Encounters.cs`, `godot/Scripts/EvaCheck.Controls.cs` | Modify: stale expectations brought to the current behaviour |
