# Plan 1669: terrain prebuild by time to reach, no spike on a warped descent

**Branch:** `1669-terrain-prebuild-by-time`. Task doc: `1669-descent-prebuild-by-time-task.md`. Owner report 2026-11-14 (playing main): still a lag spike falling toward the hot inner planet at about 40 km, at 10x warp. Owner direction: start the prebuild by time to reach (descent speed times warp), not a fixed altitude, and spread the work so a fast warped descent has no spike.

## Problem (measured)

Harness: `-harness landing` with `PERIAPSIS_LANDING_DESCENT=1` and the new knobs `PERIAPSIS_LANDING_BODY=Moho`, `_START_KM`, `_SPEED`, `_WARP`, `_WAIT`, `_SECONDS` (below), plus `PERIAPSIS_FRAME_PROF=1 PERIAPSIS_HITCH_MS=50 PERIAPSIS_QUALITY=0`.

- **Ground-bake texture arrays, 349 ms in one frame** (`terrain.create-bake` 355 ms, log "arrays 349 ms"). This happens when the inner planet's 80 MiB bake arrays are allocated while the home body's terrain (and its arrays) is still held in its 8 s grace period. When the home terrain had already been freed, the same allocation took 1 ms. One of three 10x runs hit it (worst frame 398 ms).
- At 10x from 90 km at 300 m/s, the fixed 1.33x band (about 17 km above the 51 km show altitude) is crossed in under 6 s of real time. The material, node and first-chunk frames (`terrain.create-material` 21 to 24 ms, `terrain.create-nodes` 31 ms) land within a few seconds of the show threshold.
- The planet's surface objects (one object, the random monolith) are built from **40 km** (`Boot.SurfaceObjectRangeMetres`), the owner's altitude. In these runs they cost 6 ms a frame or less (the build is budgeted). The 368 ms `pn.site` frames in the first runs were the home space centre still building after the harness jumps from the pad to orbit (`site.space-centre`). That is a harness artefact, so the descent now waits (`PERIAPSIS_LANDING_WAIT=15`) and the measured window restarts at the throw.
- Not this plan: `landing.predict` (30 to 55 ms on some frames, with JIT the first time), the impact explosion (`effects` 120 to 270 ms) and the end-of-run frame. All three show in both baseline and branch.

## Change

- `TerrainDisplayRule.WantsPrebuild` (data, tested): the terrain is built hidden when the camera is inside the show distance or the fixed band, or when, closing at its present speed (camera distance per real second, so warp is included), it would reach the show distance within `PrebuildLeadSeconds` (15 s; `PERIAPSIS_TERRAIN_PREBUILD_LEAD`, 0 = band only). `BodyNodes.UpdateClosingSpeed` measures the speed per body (rises at once, falls back over about 2 s, capped at 200 km/s for camera jumps).
- Ground-bake arrays are pooled (`TerrainBakeSystem`): a disposed bake system parks its pair of arrays, and the next terrain takes them over ("arrays 0 ms (reused)"). After the first terrain is freed, 80 MiB of video memory stays held.
- When a new body's prebuild starts, any other terrain still in its grace period is freed at once (`BodyNodes.FreeLeftTerrains`), so the arrays come from the pool and are not allocated beside a held set.
- Surface objects are also built while the body's terrain is under way (`BodyNodes.TerrainUnderway`), so they come from the prebuild altitude and not from 40 km.
- Profiler scopes `site.space-centre`, `site.surface-create/-step/-finish/-tree/-attach-collision`; `FrameProfiler.FrameIndex`; the landing harness records altitude by profiler frame (`altitudeKmByProfilerFrame`).

## Outcome

Baseline worktree of origin/main (`fee23f6f`) with only the harness and profiler files copied in, run alternately with the branch. Moho, 15 s wait, window from the throw:

| run | worst frame after warm-up (ms) | frames > 50 ms | terrain/site scope in a hitch |
|---|---|---|---|
| 10x base 1 / 2 | 408.3 / 303.0 | 4 / 2 | none |
| 10x fix 1 / 2 | 142.5 / 273.0 | 3 / 2 | none |
| 1x base 1 / 2 | 92.0 / 157.9 | 1 / 1 | none (`bodies.relief` 33 ms once) |
| 1x fix 1 / 2 | 80.9 / 101.8 | 1 / 1 | none |
| 50x base 1 / 2 | 181.4 / 362.7 | 2 / 5 | none |
| 50x fix 1 / 2 | 312.4 / 368.1 | 2 / 7 | none |

In every row the worst frame is the impact explosion (`effects`) or the end-of-run frame, not the descent; the scenario length ran past impact. With the wait, neither baseline nor branch showed a terrain or surface-object scope over 50 ms in these runs. The difference on the descent is the 349 ms array allocation, which the pool and the early free remove: every branch run logs "arrays 0 to 1 ms (reused)". The earlier unwaited runs had that spike in one of three baseline runs, at 56 km. With the time-based lead, the 10x descent begins its prebuild about 45 km above the band (3 km/s real closing speed times 15 s), not 17 km above the show altitude.

Open: `landing.predict` frames (30 to 55 ms, JIT-heavy the first time) on a fast descent are the next largest descent cost. They are not a terrain cost.
