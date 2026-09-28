# 058-body-lod-perf.md — One detailed terrain from the texture swap down to the pad

**Status:** IMPLEMENTED (blocks 1–4 committed `c66c05b`; Block 5 docs done, profiler points open; Block 6 not
needed so far — see the task doc). Branch `058-body-lod-perf`, cut from `main` after 057 (`6a9588d`).
This is plan 006 Milestone 3 ("quadsphere LOD") in the form the user asked for.

## Goal

Near the home body the player sees two surfaces, not three: the textured sphere from far out, then one
detailed terrain all the way down to the pad. The middle stage is gone: the 64-subdivision globe coloured
by height, with the square holes cut in it for the rings. Near the planet it runs at least as fast as
today, and without the hitches from rebuilding rings. The original game shows about this much detail at
good frame rates, so the budget exists.

---

## Current state (investigated 2026-09-28)

Three stages for a body with an elevation map (`BodyRenderer.UpdateQuadsphereMesh`,
`UpdateSurfacePatches`):

| Stage | When | Mesh | Shading |
|---|---|---|---|
| Textured sphere | camera ≥ 1.17 × radius (`heightmapDistanceMultiplier`) | Unity primitive sphere | scaled-space map. **User: correct swap point, keep.** |
| "Shader globe" | below that, focused body | `Quadsphere` N = 64, ~25k verts, plus a matching water sphere | `TERRAIN_COLOR` height ramp. **User: looks worst, remove.** |
| Rings | Close tier, altitude < 10 / 3 / 8 km | regional 256², detail 256², decal 320² `SurfacePatch` squares | same ramp; the globe and water discard pixels in a square hole under each ring (`PatchClip.cginc`) |

Likely costs (**not measured yet**, Block 0 measures them):
- **`discard` in `ApplyPatchSquareClip`.** It runs on the globe and water shaders, so neither can use
  early depth rejection anywhere on screen, not only inside the hole. With the water drawn as a second
  full-screen layer, that is two full-screen passes without early-Z.
- **Rings rebuilt on the main thread.** `SurfacePatch.Generate` plus `QuadsphereMeshBuilder.Build`, one
  ring per frame (`rebuildBudget = 1`). Each is 66k–103k vertices sampled through a lambda, rebuilt
  whenever the centre cell or altitude band changes. That shows up as hitches.
- **Shading cost per pixel:** five height-map taps plus the ramp, over the whole visible planet.

Physics does not use any of these meshes (`FlightGroundCollider` builds its own patch). Changing them does
not affect contact.

---

## Solution

### 1. Cube-sphere quadtree (data, engine-agnostic)
- New `data/Geometry/TerrainQuadtree.cs`. Six root faces use the same cube-to-sphere projection as
  `Quadsphere`. Each node is one chunk of **32 × 32 quads** on its face. Node key: (face, level, x, y).
- **Split rule:** split while `distance(camera, node bounds) < splitFactor × node edge length`. Merge
  with hysteresis (×1.2), so hovering on a boundary does not thrash. Maximum depth is chosen so the
  finest edge is about 5 m, near the space-centre decal's resolution. For the home body that is level 13
  (face edge ≈ 942 km / 32 / 2¹³ ≈ 3.6 m). It is a setting, not hardcoded.
- **Neighbour levels differ by at most 1** (balanced tree), so seams are bounded.
- **Chunk generation** `TerrainChunk.Generate(key, radius, sampler, …)` is a pure function returning
  `MeshData`. Vertex positions are relative to the chunk centre, which keeps float32 precision at fine
  levels. Output includes min/max elevation for bounds and for water.
- Tests: tree split/merge from a camera position, balance invariant, chunk corners shared exactly
  between neighbours at the same level, positions recomputed from local + centre match `Quadsphere` to
  within 1 mm.

### 2. No holes: skirts instead of `discard`
- Each chunk gets a skirt: an edge row dropped inward by about one edge length. That hides cracks between
  levels without T-junction stitching.
- `PatchClip.cginc` and `_PatchClipHalf` are **removed** from `BodyLOD` and `Water`. No shader discards
  pixels any more, so early-Z works again.

### 3. Off the main thread, with an upload budget
- Generation runs on worker threads (`Task.Run` / thread pool). Before this is enabled,
  `BodyElevationSampler` is checked for thread safety; if it has lazy caches, it gets a lock-free
  read-only snapshot.
- The main thread only uploads finished `MeshData` to `Mesh`, with a per-frame time budget (default
  2 ms). It pools `Mesh`/`GameObject`s and caches recently merged chunks (LRU).
- A parent stays visible until all four children are uploaded, so there are never gaps, only brief
  coarser patches.

### 3b. Caching (the terrain never changes)
A chunk is a pure function of (body, key, height-map asset, exaggeration, generator version). Everything
derived from those inputs can be reused.
- **Shared topology.** Every chunk uses one index buffer (grid plus skirt), built once. Per chunk, only
  vertex positions, normals and UVs are uploaded.
- **Memory LRU.** Merged chunks keep their `Mesh` for reuse (budget by count, default 512). Returning to
  a region costs nothing.
- **Disk cache across sessions.** Each chunk's heights and normals (about 5 KB) are written under
  ~~`Application.persistentDataPath/TerrainCache/<inputsHash>/`~~ the shared Periapsis cache's `terrain/<inputsHash>/` (see task doc correction). That is per-user, never the repo or the
  install. `inputsHash` covers the map asset's bytes, exaggeration, sampler/decal settings and a
  `GeneratorVersion` constant, so any change invalidates old files automatically. Reads and writes run on
  the worker threads. Corrupt or short files are regenerated, never trusted. The cache is capped
  (default 500 MB, oldest-first eviction).
- **Background pre-bake of coarse levels.** Levels 0 to 5 (about 1 km per triangle on the home body,
  roughly 8k chunks, about 40 MB) are baked into the disk cache in the background on first run, at low
  priority, so the view from orbit never waits on generation.
- Tests: cache key changes when any input changes; round-trip of a chunk through the disk format is
  bit-exact; a truncated file is rejected.

### 4. Water per chunk
- The separate water quadsphere goes. A chunk whose minimum elevation is below 0 also gets a water mesh
  from the same key at elevation 0, drawn with the existing `Water` shader. Coastlines follow the same
  triangulation as the terrain, as plan 009 required.

### 5. Wiring and removal
- `BodyRenderer`: below the texture swap, the focused body renders the quadtree. The mid globe
  (`midQuadsphereSubdivisions`), the regional/detail/decal rings, `SetGlobeAndRingClips`, the ring
  settings and the ring debug line are removed, and the debug overlay shows chunk count, pending jobs and
  upload ms instead.
- The decal (space-centre 16-bit map) and site levelling carry over unchanged: the chunk sampler calls
  the same `TryGetRenderElevationMetres` / `SiteInfluence` as the rings do today.
- Shading stays the `TERRAIN_COLOR` ramp. Changing colours is out of scope. The mid globe's poor look
  came from its 25 km facets, not the ramp; if the ramp still looks wrong on the detailed terrain,
  that is a separate entry.

### 6. Add-on (optional, after Block 5): displacement on the GPU
Only if the Block 5 profile still shows chunk generation or upload as a cost. Past level 5 a finer chunk
adds no stored information (the global map is about 920 m per texel), only interpolation and the
space-centre decal. So:
- Every chunk draws the same flat grid mesh; per chunk only uniforms change (face, level, x, y, centre).
- The vertex shader projects each grid point to the sphere and samples elevation from the already uploaded
  `_HeightMap` (plus the decal as a second texture) with the same bicubic filter and site blend as
  `BodyElevationSampler`. Normals come from the same taps.
- CPU generation stays for levels 0–5 and remains the source of truth for heights. A test harness
  compares GPU-read-back heights with `TryGetRenderElevationMetres` at sample points (target within 0.5 m).
- Risks: two implementations of the height function must agree; float precision at level 13 needs
  chunk-relative maths in the shader; the site-levelling blend must be reproduced exactly or the pad
  floats. Its own acceptance measurement is required before it replaces anything.

### Not in scope
- Terrain colour and texturing, and scatter (006 Milestone 4).
- Collision from the quadtree.
- Other bodies beyond "it works on any body with an elevation binding". Tuning is done on the home body.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Geometry/TerrainQuadtree.cs` | New | Split/merge/balance, node keys |
| `data/Geometry/TerrainChunk.cs` | New | Chunk mesh plus skirt, chunk-local positions, min/max elevation |
| `tests/Periapsis.Data.Tests/TerrainQuadtreeTests.cs`, `TerrainChunkTests.cs` | New | Invariants above |
| `data/Scene/BodyElevationSampler.cs` | Modify only if needed | Thread-safe reads |
| `unity/.../Scripts/TerrainQuadtreeRenderer.cs` | New | Jobs, upload budget, pooling, LRU, water chunks |
| `data/Geometry/TerrainChunkCache.cs` | New | Inputs hash, disk format, read/write/evict |
| `tests/Periapsis.Data.Tests/TerrainChunkCacheTests.cs` | New | Key invalidation, round-trip, corrupt file |
| `unity/.../Shaders/BodyLOD.shader` (add-on) | Modify | GPU displacement variant, only in step 6 |
| `unity/.../Scripts/BodyRenderer.cs` | Modify | Use the quadtree; remove mid globe and rings |
| `unity/.../Shaders/BodyLOD.shader`, `Water.shader`, `PatchClip.cginc` | Modify / delete | Remove discard |
| `unity/.../Scripts/DebugOverlay.cs` | Modify | Chunk stats |
| `docs/plans/known-bugs.md`, `006`/`014` status lines | Modify | Milestone 3 done; ring notes superseded |

## Implementation Order

0. **Baseline measurement** (with the user in play mode). Profiler frame time (CPU main, render thread,
   GPU) and the worst frame over 10 s at: 50 km, 5 km, and on the pad looking at the horizon. Then the
   same with only `discard` disabled, to learn how much Block 2 alone is worth. The numbers are recorded
   in this plan.
1. Data: quadtree and chunk, with tests.
2. Unity renderer: synchronous first (correctness), then worker threads plus upload budget.
3. Skirts; remove `discard`; water per chunk.
3b. Caching: shared topology, memory LRU, disk cache, coarse pre-bake.
4. Remove the mid globe and rings; update the debug overlay.
5. Re-measure the Block 0 points (cold cache and warm cache); sync plugins; suites; docs.
6. Add-on: GPU displacement, only if step 5 shows generation or upload still costs; its own measurement.

## Verification

- Data and sim suites green, including the new quadtree/chunk tests.
- In the editor (user): textured sphere down to 1.17 × radius, then detailed terrain with no middle
  stage; no square cutouts; no cracks or gaps while climbing or descending; the pad still sits on its
  levelled bench; coastlines look right.
- Measured: frame time at each Block 0 point is no worse than baseline, and no worst frame above 16 ms
  comes from terrain (generation is off the main thread; upload stays within budget).

## Risk / Trade-offs

- **Largest change to rendering so far.** Mitigated by building it next to the old path (Blocks 1–3)
  and removing the old one only in Block 4, after it looks right.
- **Sampler thread safety is unknown.** If it cannot be made safe cheaply, generation falls back to
  time-sliced work on the main thread (less smooth, still no big hitches).
- **Skirts can show at grazing angles** as thin vertical walls. The standard fix is to shade them like
  the terrain; if that is not enough, T-junction stitching on the finer side replaces them.
- **Float precision at level 13** depends on chunk-local positions and on how the body's spin transform
  and floating origin are applied. The known terrain wobble entry (`known-bugs.md`) is not fixed by
  this plan and must not get worse.
