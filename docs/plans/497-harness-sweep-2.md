# 497 - Harness sweep after plans 477 to 493

**Status:** DONE (2026-10-22). Godot head harness only; no code change. Follows plan 460.

## Problem
Seventeen plans (477 to 493) merged in one day. A regression sweep of every scenario in the default-craft table of `godot/README.md`, each run once with its defaults (no `-craft`, no `-site`), `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, and a fresh `-out`, `-saves`, `-content-settings` and `-game-settings` per run, on `origin/main` at `ccad284c` (plan 493). Exit code 0 is a pass; the harness exits 1 when a check fails.

## Result (39 scenarios)
| Scenario | Default craft, site | Result |
|---|---|---|
| `staging`, `forces`, `gimbal`, `gimbal-sense`, `fuel-flow`, `chute`, `linked`, `variants`, `heat`, `glow`, `sound`, `resources`, `partwindow`, `hud-layout`, `ascent`, `plumes`, `smoke`, `input` | Kerbal X, pad | pass (18) |
| `report`, `vessels`, `burnbands`, `navballarc`, `navball`, `warp`, `map`, `manoeuvre`, `deploy`, `eva` | Kerbal X, orbit | pass (10) |
| `docking`, `targeting` | Space Station Core, orbit | pass (2) |
| `surfaces`, `wheels`, `gearlights`, `mirror-parity` | Aeris 4A, runway | pass (4) |
| `turns` | Aeris 4A, orbit | pass |
| `rcs` | Kerbal 2, orbit | pass (rerun once: the first launch was interrupted from outside, not a result) |
| `messages` | Ariane 5, pad | pass |
| `landing` | Two-Stage Lander, orbit | pass |
| `iva` | Kerbal 1, pad | pass |

39 of 39 pass. No game regression and no stale harness expectation was found, so nothing was fixed. The scenarios of the other two agents' areas (staging column, part window variants, science buttons, EVA spawn, pause menu, rotor and blade aero) were run on `origin/main` as it stood (`ccad284c`, before plans 494 to 496 landed), without their unmerged work.
