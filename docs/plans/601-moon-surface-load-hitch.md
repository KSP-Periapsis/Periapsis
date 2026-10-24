# 601: no lag spike when a moon's real surface loads during a descent

Owner report 2026-10-24: a big lag spike when the Mun's real surface loads while landing.

## Problem (measured)

Harness: `-harness landing` with `PERIAPSIS_LANDING_DESCENT=1` (the craft starts 50 km over the Mun and is thrown straight down at 1 km/s; the terrain is wanted at 34 km),
`PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_HITCH_MS=30`, `PERIAPSIS_QUALITY=0`. Worst frame after the warm-up: **618 ms**; three frames over 50 ms:

| frame | wall | what |
|---|---|---|
| terrain wanted | 362 ms | `bodies.terrain` 310 ms: the body's biome images baked on the main thread (259 ms) in the frame the terrain is built |
| 4 frames later | 622 ms | `texture-decode-wait` 597 ms: the first placed surface object's textures decoded on the main thread |
| next | 545 ms | `texture-decode-wait` 486 ms: the next object's textures |

The surface objects (`SurfaceObjectNodes`) also did their extraction and collision world on the main thread, one object a frame.

## Change

- `BodyNodes`: from 1.6 x the terrain distance (about 120 km over the Mun) a body's terrain assets are made ahead of the switch: the biome images bake on a worker (`StartBiomeBake`), the detail textures
  not yet read are read one per frame (`PrefetchTerrainAssets`). When the prefetch began before the terrain was wanted, the switch waits (the far globe stays) until it is ready. A body the camera
  appears at (first frame, a jump) has no prefetch and builds at once as before, waiting for the worker's bake on the main thread.
- `SurfaceObjectNodes`: the next object's placement, extraction, collision world and the decode of every texture it names are one worker job; the main thread only builds nodes from the result and uploads
  textures under the existing per-frame budget. `SurfaceObjectSource.Extract` is serialised with a lock (the extractor keeps caches).
- `LandingCheck`: `PERIAPSIS_LANDING_DESCENT=1` descent mode (the measurement scenario above).

## Outcome

Same scenario, after: worst frame after the warm-up **42.5 ms** (was 618 ms), no frame over 50 ms (was 3). The frame that builds the Mun's terrain is 37 ms (`bodies.terrain` 20 ms: the material, the
quadtree and the node tree; the biome images waited 0 ms); the surface objects build without a texture wait. The 30 to 45 ms frames left in the list are the run's ordinary frames (HUD, sim step) and
a 32 ms texture upload.
