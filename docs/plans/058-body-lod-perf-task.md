# 058 task — one detailed terrain, quadtree LOD

Plan: `058-body-lod-perf.md`. Read it first. Branch: `058-body-lod-perf`. Stop before committing. C# 9 in
`unity/Assets/**`. After any `data/` or `sim/` change run `powershell -File unity/sync-plugins.ps1`.

Read before starting: `unity/.../Scripts/BodyRenderer.cs` (`UpdateQuadsphereMesh`, `UpdateSurfacePatches`,
`EnsurePatch`, `SetGlobeAndRingClips`), `data/Geometry/Quadsphere.cs`, `data/Geometry/SurfacePatch.cs`,
`data/Scene/BodyElevationSampler.cs`, `unity/.../Shaders/PatchClip.cginc`.

### Block 0 — baseline (with the user)
- [ ] Profiler at 50 km, 5 km, pad/horizon: CPU main, render, GPU ms, and worst frame over 10 s. Record here.
- [ ] Same points with `ApplyPatchSquareClip` disabled. Record the difference.

### Block 1 — data
- [x] `TerrainQuadtree`: face/level/x/y keys, split/merge with hysteresis, balance (neighbours differ ≤ 1).
- [x] `TerrainChunk.Generate`: 32² quads plus skirt, chunk-local positions plus centre, min/max elevation.
- [x] Tests: split/merge, balance, shared corners, match to `Quadsphere` within 1 mm.

### Block 2 — Unity renderer
- [x] `TerrainQuadtreeRenderer`: synchronous first; mesh leak fixed; skirt depth scaled to edge length.
- [x] BodyRenderer integration: quadtree activates when focused + close, hides old globe/rings, clears clip uniforms.
- [x] Sampler thread safety checked; worker-thread generation; upload budget (2 ms); parent-kept-until-uploaded.
      `TerrainBuildQueue` (data): logical cores − 1 below-normal workers (`terrainWorkerThreads`, 0 = auto),
      urgent view requests before background pre-bake jobs (the pre-bake shares the pool, no thread of its
      own), cancel-before-start, one-request-per-key until drained. Tests (6). Renderer: nearest-first
      requests, main thread only converts results to `Mesh` inside 2 ms; display rule = ready leaf, else
      drawn descendants (merge) or nearest drawn ancestor (split), else a built ancestor ≤ 2 levels up;
      nothing drawn under a drawn ancestor — no holes, no overlap.

**Review findings fixed (2026-09-28):** square cutout (old globe/rings re-enabled every frame);
camera in wrong space (`InverseTransformPoint` on the spin transform, `_camera.UnityCamera`);
skirt UVs broke `RecalculateTangents` → analytic east tangents; ramp not applied → `ApplyGlobeAlbedo`
+ `_LodBlend = 0`; hysteresis was unused; interim sea-level water sphere (N = 128, ≤ ~30 m sag).
**Balance bug:** `EnforceBalance` over-split and was O(n²): 1,854 leaves / 41 ms per update at 462 m;
work-queue rewrite gives 174 leaves / 0.28 ms (regression test `NearSurfaceCamera_LeafCountStaysSmall`).
User measurement after fix: 150–200 fps at the space centre, ~120 fps on the pad with a small craft,
smooth camera rotation (baseline before plan: ~110). Still open: brightness, cube-edge cracks, ±180° seam.

### Block 3 — skirts, no discard, water
- [x] Remove `PatchClip.cginc` use from `BodyLOD` and `Water` (file deleted; C# clip plumbing goes in Block 4).
- [x] Water mesh per chunk where min elevation < 0 (`TerrainChunk.GenerateWater`: same grid, no skirt — water
      is transparent without ZWrite, so a skirt would show as a wall; level-edge sag mismatch < 0.2 m at L5).
      Tests: sea-level radius, triangulation identical to terrain grid. Interim water sphere removed.

### Block 3b — caching
- [x] Shared index buffer (grid plus skirt) for all chunks — one per cube face (`TerrainChunk.SharedTriangles`);
      winding resolved once on the flat level-0 chunk, so skirt winding no longer varies with terrain.
- [x] Memory LRU of merged chunk meshes (default 512).
- [x] `TerrainChunkCache`: inputs hash, disk format under ~~`persistentDataPath/TerrainCache/<hash>/`~~
      **`<shared Periapsis cache>/terrain/<hash>/`** (CORRECTION 2026-09-28, user: the project already has a cache
      root — `UnityCachePathProvider`, `%LOCALAPPDATA%/Periapsis/Cache` on Windows — and `persistentDataPath` put it
      under Unity's `DefaultCompany` placeholder. Now `CacheLayout.TerrainSubdir` / `GetTerrainChunkDirectory`,
      so `ClearAllCache` covers it too),
      worker-thread I/O, reject corrupt files, 500 MB cap with oldest-first eviction. Tests (7).
      Stores only the 33² float32 elevation grid (4,392-byte file incl. FNV-1a 64 checksum); positions are
      rebuilt by `TerrainChunk.Build`. Exaggeration is therefore **not** an input (grid is raw metres);
      the hash covers `BodyElevationSampler.RenderInputsFingerprint` (maps, decals incl. settable knobs,
      site levelling) + `GeneratorVersion` + grid size + body. Reads are on the main thread inside the
      generation budget until Block 2 threading; writes are `Task.Run`.
- [x] Background pre-bake of levels 0–5 on first run, low priority (below-normal thread, cancelled in
      `OnDestroy`; 8,190 chunks, ~36 MB). Sampler checked: read-only after `AddSiteFlatten` at session start.

### Block 4 — remove the old path
- [x] Mid globe, rings, clip plumbing, ring settings removed; debug overlay shows chunk stats
      (`terrain chunks N pending P pooled Q disk hit/miss`). Also removed: the sea-level water sphere and
      its meshes (unused far out — it was only ever shown with the mid globe). `BodyRenderer.cs` 2,409 →
      ~1,420 lines. Found while removing: the decal inspector tuning (`decalMetresKnobOverride`,
      `decalLittleEndian`) was applied only inside the ring path, so the quadtree sampled stored defaults;
      now applied when the quadtree is created, before the cache fingerprint. Left in place (engine-agnostic,
      tested, now unused by rendering): `data/Geometry/SurfacePatch.cs` and
      `QuadsphereMeshBuilder.Build(SurfacePatch.MeshData)`.

### Block 5 — verify and docs
- [x] Re-measure the Block 0 points, cold and warm cache (measured with `PeriapsisHarness.Launch` + camera
      `orbitMetres` + MCP profiler, 2026-09-28; Editor Play mode, Editor unfocused, `launch.craft` on the pad).
      Block 0 was never recorded; the only "before" is the user's ~110 fps at the space centre.

      | Point (camera from craft) | Chunks / verts | Frames in window | Median CPU | Worst frame | `BodyRenderer.LateUpdate` |
      |---|---|---|---|---|---|
      | Pad, 100 m, warm | 189 / 230,769 | 1,141 in 10 s (~114 fps) | 9.95 ms | 43 ms | 0.70 ms |
      | 5 km, warm | 147 / 179,487 | 1,120 in 12 s (~93 fps) | 12.2 ms | 58 ms | — |
      | 30 km (orbit cap), warm | 90 / 109,890 | 1,035 in 12 s (~86 fps) | 11.9 ms | 81 ms | — |

      The worst frames at 5 and 30 km are `TimeUpdate.WaitForLastPresentationAndUpdateTime` (40 / 65 ms: waiting
      on the previous present), not script or terrain work. EditorLoop is 4–6 ms of every frame; a player build
      would be faster. Terrain does not show in the median frame.

      **Cold cache — two defects found and fixed here:**
      1. **The elevation sampler allocated 416 bytes per sample** (`MitchellNetravaliFilter.GetAxisTaps` returned
         two new arrays per axis, four per bicubic lookup, plus a boxed enumerator from `foreach` over
         `IReadOnlyList` decals). One pre-bake = 3.6 GB of garbage; the session logged ~5,000 collections and the
         Mono heap grew to 27.6 GB reserved (1.2 GB used; Boehm never returns it — restart the Editor to reclaim).
         Fixed with a `Span` overload and indexed loops: 0 bytes/sample (regression test
         `BodyElevationSamplerAllocationTests`), pre-bake 455 → 12.8 KB/chunk, view chunk 510 → 67.5 KB. Values
         unchanged (sampler suites green). This path also serves contact/physics queries.
      2. **The pre-bake shared the whole worker pool**; with the sampler fixed, a cold launch still rendered 4 frames
         in ~100 s. Moved to one lowest-priority thread that stands aside while view requests are queued; view
         workers are cores − 2 (so pool + bake thread = cores − 1).

      After both fixes, cold launch: full view (189 chunks, 178 sampled) ~25 s after `Launch` including the
      scene load; 13–16 ms frames (~73 fps) while the pre-bake continues at ~125 chunks/s.
      - Block 6 (GPU displacement) is not justified: terrain is absent from the warm median frame and the cold
        start is now bounded by the scene load, not terrain.
- [x] Sync plugins, suites green (data 628, sim 1,264), Unity console clean; `known-bugs.md` (4 entries: cube-edge
      cracks, ±180° seam, cache disk overhead, unmeasured Block 5 points), 006 Milestone 3 and 014 status lines.

### Block 6 — add-on: GPU displacement (only if Block 5 shows generation/upload still costs)
- [ ] One flat grid mesh for all chunks; per-chunk uniforms.
- [ ] Vertex shader: sphere projection, bicubic `_HeightMap` plus decal, site blend, normals from taps.
- [ ] Harness: GPU heights vs `TryGetRenderElevationMetres`, within 0.5 m. Measure before replacing anything.
