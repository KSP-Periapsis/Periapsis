# 702 - Harness sweep after plans 672 to 701

**Status:** DONE (2026-10-27). Harness only; no game or harness code changed. Follows plans 460, 497 and 605.

## Method
`origin/main` at `2cd0a1c6`, then rebased onto plan 700. `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0` (default quality for the plume fit), a fresh `-out`, `-saves`, `-content-settings`, `-game-settings` per run, one launch at a time. Pass is read from the harness JSON (`passed`/`failures`) and the exit code (before plan 700 a pass could exit non-zero or crash at teardown).

## Table
| Scenario | Result | Exit | Notes |
|---|---|---|---|
| `launch` Kerbal X (pad) | pass | 0 | 3896.5934 m, 265.0275 m/s, stage 6, 70 parts: the figure plan 677 set (not 3896.50, which was before 677). Frame mean 26.2 ms, worst 505.8 ms after warm-up (plan 605: 7.1 ms; the machine was shared with other agents, not comparable) |
| `launch` CPU Test 600 (stage every 2 s) | pass | 0 | 2551.726 m, 112.5203 m/s, stage 1, 35 parts: identical to the reference. Mean 40.0 ms, p95 56.1, worst 150.8, 10 frames over 50 ms |
| `pad-idle` Kerbal X, `PERIAPSIS_FRAME_PROF=1` | pass | 0 | mean 18.1 ms, p95 24.4, worst 24.0, 0 frames over 50 ms |
| `map` | pass (twice, alone) | 0 | plan 700 saw "a double click on the vessel did not focus it" under load; not reproduced |
| `tracking` | pass (JSON) | 139 | segmentation fault at teardown after the report was written (plan 700's) |
| `editor-fixes` | FAIL | 1 | wing face sweep and the mirror height checks, below |
| `editor-variants`, `partwindow`, `hud-layout`, `iva-windows`, `asteroids`, `glow`, `sound`, `version` | pass | 0 | |
| `career-ui` | pass at 1280x720; fails at the default 1152x648 | 0 / 1 | "the editor's top bar must lie inside the screen (x -8.5 to 1160.5 of 1152)"; the scenario is documented for 1280x720 and larger |
| `plumes` with `PERIAPSIS_PLUME_FIT=1` | known 4 | 1 | at default quality `fitMismatches` is 4, exactly the four limits already in known-bugs; at quality 0 the picture-based fit reads 9 (low quality draws flames differently), so run the fit at default quality |

## Failures
- **editor-fixes, wing face sweep** (`worstNormalDot` 0.481): bisected to plans 655 and 665 (yesterday, not 672 to 701); known-bugs entry with the numbers. Not fixed: limiting 655's squaring to 25 degrees did not clear it, so it is more than a one-line change.
- **editor-fixes, mirror height checks** (6 parts and 2 `children` checks): stale since plan 633b (2026-10-24); mirroring is off limits, so known-bugs entry only.
- **career-ui at 1152x648**: top bar 1169 px wide; not bisected (the scenario is run at 1280x720 and up). Listed here, not filed.
- Teardown crash of `tracking` is plan 700's.
