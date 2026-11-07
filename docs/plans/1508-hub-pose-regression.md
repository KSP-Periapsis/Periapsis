# Plan 1508: hub `hub.pose` CPU "regression" (it was the measurement window)

**Branch:** `1508-hub-pose-regression`. Task doc: `1508-hub-pose-regression-task.md`. Status: **done, see Outcome**.

## Problem

Plan 1498's hub measurement (`-harness tour -tour-ab-only zzzz -tour-shadow-distance 5000`, Medium `-tour-quality 1`, 1920x1080, vsync off, `PERIAPSIS_FRAME_PROF=1`) read `hub.pose` at 1.1 to 2.0 ms a frame on `4f3379b6`. The same run on `origin/main` after plans 1499 (terrain LOD and culling), 1502, 1503 (hub render cost), 1504 and 1505 (loading time) read 3.8 to 9 ms, with worst single frames of 25 to 525 ms (spikes in `terrain.scheduler`, `hub.pose.surface-objects`, `hub.pose.camera`) against 7 to 12 ms. The question: warm-up frames inside the profile window, or steady per-frame work added by 1499 (horizon cull per view change, index decimation, pixel split rule), 1503 (water switching, shell cull) or 1505?

## Cause

1. **The profile window was the wrong window.** The hub printed its per-scope table 300 frames after a 150-frame warm-up counted from the first hub frame. That window covers whatever the hub is still doing at the start. Plan 1505 cut the data load a fresh game waits for (from about 18 s to about 3 s: `load ... ready in` 28.7 s before, 16.6 to 18.1 s after), so the work that used to finish under the loading screen now runs in the hub's first frames: the relief maps (4.4 to 4.7 s on a worker before, 6.6 to 8.5 s now, the main thread and the workers share the cores), the terrain build and upload (up to 9 ms `terrain.scheduler` frames), the surface objects' colliders and the ground bake. The terrain is settled and the bake idle after about 300 hub frames on `4f3379b6` and about 700 on `origin/main`, so the old window (frames 150 to 450) was almost all loading on the new build and almost all steady on the old one. The 25 to 525 ms frames are the same loading work plus GPU and process contention on the shared machine (in those frames `hub.pose` itself was 0.5 to 2 ms; the wall time was elsewhere).
2. **The steady cost did not move.** With the window started when the terrain has settled and its ground bake is idle (plus 20 frames), 250 frames: see Outcome. `hub.pose` is the same within the run-to-run drift of this machine (0.77 to 1.13 ms on either build; the camera scope, which no plan touched, moved by as much).
3. Two small steady costs remained and were removed: the scheduler's once-a-second forced refresh of an unchanged view re-ran the horizon cull, the water switch and the decimation walk (identical answers; 1.5 to 2 ms worst frame, 0.004 to 0.02 ms mean a frame), and the atmosphere's sub-pixel shell test read the viewport and field of view once per shell instead of once a frame.

## Change

- `FrameProfiler.RestartWindow(skipFrames)` (sim): drops the totals, worst frames and hitches so far and counts the next frames as warm-up.
- Hub profile: with `PERIAPSIS_FRAME_PROF=1` the window starts when the site is done, the terrain settled and its bake idle (`[hub-prof] steady window starts ... after N frames` says when), then 20 warm-up frames and 250 measured; it prints the scope table and every hitch (`PERIAPSIS_HITCH_MS`, default 50) of that window: `[hub-prof]` and `[hub-hitch]` lines in the run's log, `hitches N` last.
- `TerrainNodes.Update`: the horizon cull, the water opaque switch and the index-step walk run when the view, the preset or the drawn set (`_drawnVersion`, bumped where chunks join, leave or are all freed) changed, or while a budgeted decimation still has steps left; not on the forced refresh of an unchanged view. New scopes `terrain.edge-normals`, `terrain.cull`, `terrain.decimation` under `terrain.scheduler`.
- `AtmosphereNodes.Update`: the pixel angle is read once a frame.
- Test: `FrameProfilerWindowTests`.

## Found, not changed

The hub never gives the terrain its camera's field of view and viewport height (`BodyNodes.CameraFovDegrees`, `ViewportHeightPixels` are set in `Boot.PoseNodes`, not in `PoseHub`), so the hub keeps plan 1499's legacy distance rule and whole index grids: 213 chunks drawn before and after, the pixel split rule and decimation act in flight only. Wiring it would change the hub's picture and GPU cost (the hub is GPU-bound, plan 1498), so it is a separate decision. (Done by plan 1537: no visible change, 6 % fewer triangles.)

## Outcome

Method: `-harness tour -tour-ab-only zzzz -tour-quality 1 -tour-shadow-distance 5000`, 1920x1080 (the window at that size), `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_HITCH_MS=20`, baseline worktree `4f3379b6` with only the profile-window change copied in, `origin/main` + this branch, run alternately one at a time, three runs each in three rounds. Steady window means, ms a frame (worst frame in the window after the slash):

| | baseline `4f3379b6` | `origin/main` before the fix | this branch |
|---|---|---|---|
| `hub.pose` | 0.88/6.3, 1.05/6.4, 0.85/6.7; 0.77/4.2, 0.94/6.8, 0.79/3.8; 0.97/4.6, 0.92/7.7, 0.80/6.8 | 1.51/11.3 (renderer GPU 16 ms: contended), 0.92/7.6, 0.90/7.3 | 0.92/5.8, 1.02/9.3, 1.12/6.8; 1.13/5.8, 0.94/8.8, 0.83/6.5 |
| `hub.pose.bodies` | 0.38 to 0.57 | 0.44 to 0.80 | 0.42 to 0.58 |
| `hub.pose.camera` | 0.20 to 0.26 | 0.23 to 0.38 | 0.21 to 0.30 |
| `terrain.scheduler` | 0.004 to 0.011 | 0.018 to 0.029 | 0.006 to 0.021 |
| frames of 20 ms or more in the window | 3, 40, 34; 2, 40, 2; 40, 40, 2 | 40, 40, 3 | 5, 5, 13; 4, 9, 5 |

The runs of one build differ from each other by more than the builds differ (the shared GPU and other processes: renderer GPU time 10.5 to 16 ms for the same scene, the untouched `hub.pose.camera` moved 0.20 to 0.38), so the claim is: steady `hub.pose` is 0.8 to 1.1 ms on both, no regression above the noise (about 0.1 ms), and the hitches in the steady window are wall time outside our scopes (the 20 ms frames show `hub.pose` of 1 to 2 ms). The hub frame time itself is GPU-bound as plan 1498 found (12 to 14 ms wall, 10.5 to 12.7 ms GPU).
Old-window readings (3.8 to 9 ms) were loading: the steady window starts after 173 to 303 hub frames on the baseline and 697 to 754 on `origin/main`.
