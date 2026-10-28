# 714 - Harness sweep after plans 703 to 711

**Status:** DONE (2026-10-28). Harness only; no game or harness code changed. Follows plan 702.

## Method
`origin/main` at `911e0b44` (plans 703 to 711). `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0` (default quality for the plume fit), 1280x720 unless noted, a fresh `-out`, `-saves`, `-content-settings`, `-game-settings` per run, one launch at a time. The machine was shared with other agents, so frame times are not comparable with earlier sweeps. A scenario not in `HarnessDefaults` (`pad-idle`, `launch`) needs an explicit `-craft`: run without one it runs on no parts and exits 1.

## Table
| Scenario | Result | Exit | Notes |
|---|---|---|---|
| `launch` Kerbal X | pass | 0 | 3896.5934 m, 265.0275 m/s, stage 6, 70 parts: identical to 702 |
| `launch` CPU Test 600 (stage every 2 s) | pass | 0 | 2551.726 m, 112.5203 m/s, stage 1, 35 parts: identical to 702 |
| `pad-idle` Kerbal X | pass | 0 | mean 5.2 ms, p95 10.9, 0 frames over 50 ms after warm-up |
| `map` at 1600x900 (the documented size) | pass | 0 | |
| `map` at 1280x720 | fail | 1 | "a double click on the vessel did not focus it"; see below |
| `map` `PERIAPSIS_MAP_PHASE=targeting` `-site orbit` (plans 416, 705) | pass | 0 | |
| `map` `PERIAPSIS_MAP_PHASE=nodemenu` `-site orbit` (plan 710) | pass | 0 | |
| `tracking` | pass | 0 | no teardown crash any more (plan 700) |
| `editor-staging` | pass | 0 | |
| `asteroid-grab` `-site orbit` (plans 697, 711) | pass | 0 | |
| `boot` (`-pick-install`) | pass | 0 | |
| `editor-variants`, `partwindow`, `hud-layout`, `iva-windows`, `glow`, `sound`, `version`, `asteroids` | pass | 0 | |
| `career-ui` at 1600x900 | pass | 0 | (702: fails at 1152x648, passes at 1280x720 and up) |
| `plumes` `PERIAPSIS_PLUME_FIT=1`, default quality | known 4 | 1 | `fitMismatches` 4, the four limits already in known-bugs |
| `editor-fixes` | FAIL | 1 | the same failures as 702: wing face sweep (`worstNormalDot` 0.481) and the mirror height checks; both already in known-bugs |

## Failures
- **editor-fixes**: identical to 702 (plans 655/665 and 633b); not touched here (mirroring is off limits).
- **map at 1280x720**: fails the vessel double click on every run, including `cf1c7e1f` (before plan 705 and the rest of today's plans) and `b6ca022d` (705), so it is not a regression of 703 to 711. It passes at 1600x900, the size the README gives for `map`. The 702 pass was at that size. Not filed as a bug: run `map` at 1600x900.
- No regression from plans 703 to 711 was found.
