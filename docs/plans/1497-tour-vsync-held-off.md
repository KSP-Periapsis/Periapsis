# Plan 1497: the tour scenario reads frame times with vertical sync off at every step

**Branch:** `1497-tour-vsync-held-off`. Task doc: `1497-tour-vsync-held-off-task.md`.

## Problem

After plan 1487 `-harness tour -tour-bodies 1` failed "the hub after the tour is 333 % of the fresh hub's median". Steps 5 (tracking station) and 6 (hub after the tour) read a flat 16.67 ms.

## Diagnosis (measured, nothing guessed)

`-harness tour -tour-bodies 1`, `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_QUALITY=0`, no fps cap, fresh temp saves and settings, two detached worktrees:

| Build | fresh hub median | step 5 | hub after tour | verdict |
|---|---|---|---|---|
| 1487 (44b58906) | 5.00 ms | 16.67 | 16.67 (333 %) | FAILED |
| before 1487 (a19ebd23) | 4.55 ms | 16.67 | 16.67 (366 %) | FAILED the same way |

The baseline fails alike, so 1487 is not the cause. The scenario switches vertical sync off once, at the first hub; entering the tracking station and leaving it applies the player's settings again (vsync on), so steps 5 and 6 are held to the display's 60 Hz. The renderer's own numbers show it: step 5 draws 3 calls with 1.9 ms GPU yet takes 16.67 ms.

## Fix

`TourCheck.Sample` sets vsync disabled at the start of every sample if it is not. Nothing else changes.

## Outcome

With the fix (the machine was shared with other work, so the table drifts; medians in ms, fresh hub / hub after the tour):

| Build | run 1 | run 2 | run 3 |
|---|---|---|---|
| 1487 + fix | 8.33 / 18.52 (GPU 4.9 / 9.9) | 9.52 / 13.64 | 7.14 / 6.67, 6.25 / 6.94 |
| before 1487 + fix | 9.09 / 8.33 | 6.25 / 9.09 | |

Step 5 is no longer capped (3.3 to 8 ms). The remaining spread is GPU load from other processes (the GPU time of the same scene moved from 2.5 to 7.7 ms between runs). 1487 is not worse than its predecessor (after over fresh: 0.93, 1.11 and 1.43 in a noisy run, against 0.92 and 1.45 before). The 10 % check on wall time stays; read it on a quiet machine, or by `cpuRenderMs`, which is stable.
