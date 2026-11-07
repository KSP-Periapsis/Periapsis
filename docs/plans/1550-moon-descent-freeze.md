# Plan 1550: no freeze when a moon's terrain comes up the first time

**Branch:** `1550-moon-descent-freeze`. Task doc: `1550-moon-descent-freeze-task.md`. Owner report 2026-11-07: going from above to below 30 km over the home body's first moon freezes the game for several seconds, the first time only (a second descent after a quickload was smooth).

## Problem (measured)

Harness: `-harness landing` with `PERIAPSIS_LANDING_DESCENT=1` (50 km over the moon, thrown straight down at 1 km/s; the terrain is wanted at 34 km), `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_HITCH_MS=60`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`. Origin/main (plan 1524's airless bake in): worst frame after the warm-up **315 to 332 ms**, in the frame the terrain is built:

| scope | ms |
|---|---|
| `terrain.create-bake` | 272 (of it `terrain.bake-map-readback` 42) |
| `terrain.create-material` | 16 |
| `terrain.create-nodes` | 6 |

Inside the bake system: the texture arrays 1 ms, the baked material (`TerrainShader.CreateBakedMaterial`: the new `BakedAirlessShader` program and its uniform list) **212 ms**; the home body's variant took 75 ms, at load. Only the first map-based body pays it (the shader is static).

## Change

- `TerrainShader.WarmBakedShaders`: both baked programs and their uniform lists are made once ahead (at load, in the home body's bake creation, and from the prefetch of a map-based body).
- `BodyNodes.StartAirlessMapMips`: the colour map's read-back and blurred copies start from the prefetch, not from the bake creation.
- **Prebuild band (owner):** a body's terrain is built hidden before it is shown, a step a frame (assets, then material and bake system, then nodes), and updated hidden so the first chunks and their bakes (low-priority workers) are ready when the show threshold is crossed. It starts at `BodyNodes.TerrainPrebuildAltitudeFactor` (1.33, the moon's 30 km shown, 40 km built) times the body's own show altitude, never an absolute altitude. `PERIAPSIS_TERRAIN_PREBUILD_FACTOR` overrides it for a run (1 = as before).
- FrameProfiler scopes: `terrain.create-material`, `terrain.create-bake`, `terrain.create-nodes`, `terrain.bake-material`, `terrain.bake-map-readback`, `terrain.warm-baked-shaders`.

## Outcome

Same scenario after: the baked material takes 1 ms (was 212), the terrain's creation frame is 106 ms wall (was 332: `create-bake` 58 of it, the texture arrays' 52 ms, then `create-material` 11), `frameTimeMaxAfterWarmupMs` 77.8 (was 315.5), 2 frames over 50 ms (was 3). That frame now falls in the hidden prebuild band, not at the show threshold. Remaining hitches: the arrays' 52 ms one-off, and a 105 ms frame late in the descent with 121 JIT-compiled methods (also in the baseline; not this plan's).
