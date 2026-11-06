# Plan 1499: terrain level of detail and culling (all bodies)

**Branch:** `1499-terrain-lod-culling`. Task doc: `1499-terrain-lod-culling-task.md`. Status: **implemented (slices 1 to 4), see Outcome at the end**.

## Problem

Plan 1498 found the hub GPU-bound at Medium 1080p with the home body's terrain at about 80 % of the GPU time (964 k primitives, 883 draw calls). The owner asked for dynamic level of detail by distance and heavier culling for every body's terrain, with low CPU and modest GPUs as the priority, and asked for the numbers to be taken over mountains in daylight, not over water.

## How the terrain works today (read from the code)

| Part | What it does | File |
|---|---|---|
| Chunk | One mesh per quadtree node: a **32 x 32 quad grid** (2048 triangles) plus a skirt (256), identical at every level. Six cube faces, deepest level 12 (`TerrainNodes.MaxLevel`). | `data/Geometry/TerrainChunk.cs` |
| Split rule | A node splits when `distance(camera, node centre) < 1.5 x (edge arc / 2)`, so a leaf's edge is 0.67 to 1.33 times its distance: **one constant, 1.5, for every body, preset, field of view and resolution**. No pixel measure. `Hysteresis` and the `_split` sets are declared in `TerrainQuadtree` and never read, so there is no hysteresis. | `data/Geometry/TerrainQuadtree.cs` |
| Horizon | Only stops a node from **splitting** on the far side (`aboveHorizon`). Far-side nodes stay leaves at coarse levels and are drawn. | same |
| Balance | 2:1 across faces, so a leaf never borders one more than a level coarser. | same |
| Display choice | `TerrainChunkScheduler` draws each ready leaf; a leaf not built yet is covered by its drawn parent or children (no holes, no overlap). LRU of 512 built chunks. | `TerrainChunkScheduler.cs` |
| Cracks | Skirts (depth = chunk edge, capped at 1 % of the radius) hide level steps; edge **normals** of a chunk beside a coarser neighbour are taken over twice the step so the lighting meets. | `TerrainNodes.RefreshEdgeNormals` |
| Build | Elevation grids are sampled on `ProcessorCount - 2` worker threads (`TerrainBuildQueue`), requests ordered by distance weighted up to 4x for behind the camera. The **main thread** turns finished data into an `ArrayMesh` (`BuildMesh`: positions, normals, UV, UV2, three custom streams) inside a 2 ms per frame budget. | `TerrainNodes.Upload` |
| Culling | Godot's own per-instance frustum culling on each chunk's box (the "objects" count is after it). **No horizon culling.** Everything is in the depth pre-pass. | engine |
| Water | The home body only: a second mesh per chunk that dips below 0 m, the **same 32 x 32 grid at sea level**, transparent, no skirt. | `TerrainChunk.GenerateWater` |
| Ground contact, camera collision | Use `BodyElevationSampler` / `SurfaceQuery.TryGetRenderElevationMetres`, not the mesh (checked: the only non-harness `TerrainNodes.TryRayCast` user is the terrain check). The mesh is purely visual. | `sim/Bodies/SurfaceQuery.cs`, `sim/Collision/WorldGroundProbe.cs` |
| Home ground colour | Plan 501 bakes mid and far chunk colour on a worker; the other bodies run the full ground shader on every chunk. | `TerrainBakeSystem.cs` |

Consequence of the split rule: every distance ring holds about the same number of chunks, so the cost is `levels in view x chunks per level x 2304`. The measured vertex spacing is 16 to 24 px median and 30 to 39 px at the worst chunk (vertical field of view about 75 degrees), already coarse; a pixel rule tuned for quality would add triangles, so the rule has to be tuned for cost.

## Measurements (Medium, 1920x1080, sun 80 degrees above the spot, vsync not capped, one run per row unless said, shared machine: the same badlands view read 22.29 and 22.20 ms in two runs; GPU ms = renderer GPU time of the viewport, median of 90 frames)

Method, all on the branch: `-harness bodylook -look-body <id> -look-find <biome key|rough> -look-sun 80 -look-heights ... -look-pitches ...` with `PERIAPSIS_LOOK_MEASURE=1`, `PERIAPSIS_QUALITY=1`, `PERIAPSIS_HUD=off`, `PERIAPSIS_FRAME_PROF=1`, `--resolution 1920x1080 --gpu-profile`. `-look-find` takes the roughest place (standard deviation of nine elevation samples within 5 km) of the named biome on a 1.5 degree grid: Badlands = lat -29.5, lon 22.5, 1426 m, spread 795 m; Mountains = lat 62, lon 45, 2243 m, spread 2178 m; the airless body (id 6) = lat -68.5, lon 22.5, 5088 m, spread 1222 m. Switches: `PERIAPSIS_TERRAIN_HIDE=1` + `PERIAPSIS_NO_WATER=1` (scene without terrain), `PERIAPSIS_TERRAIN_PLAIN=1` (a plain lit material on every chunk: the vertex and raster floor), `PERIAPSIS_LOOK_PARAM=detail_on=0`. "Prims" = triangles of the main viewport. "In frustum" = drawn chunks whose box the camera frustum touches; "below horizon" = of those, chunks wholly behind the body's horizon (conservative: horizon over the highest ground plus the chunk's angular half size).

### Mountain and airless views (the worst cases)

| View | GPU ms | Prims k | Draw calls | Chunks drawn / in frustum (below horizon) | Water in frustum | No terrain: GPU ms, prims k | Plain material: GPU ms | detail off: GPU ms |
|---|---|---|---|---|---|---|---|---|
| Badlands 300 m, pitch 30 | **22.3** | 628 | 222 | 216 / 105 (20) | 35 | 6.2, 315 | 8.3 | 10.7 |
| Badlands 10 km, pitch 40 | **15.3** | 501 | 161 | 102 / 47 (14) | 30 | 6.3, 331 | 7.0 | 10.2 |
| Badlands 3 km, pitch 3 (along the range to the horizon) | **11.3** | 457 | 91 | 147 / 58 (10) | 29 | 6.1, 264 | 6.7 | 8.1 |
| Mountains 300 m | 19.5 | 506 | 126 | 144 / 68 (11) | 33 | - | - | - |
| Mountains 10 km | 15.7 | 460 | 108 | 99 / 48 (9) | 33 | - | - | - |
| Mountains 3 km, pitch 3 | 11.9 | 441 | 84 | 120 / 50 (8) | 30 | - | - | - |
| Airless body 300 m, pitch 30 | **26.9** | 401 | 96 | 183 / 87 (13) | 0 | 3.9, 201 | 7.3 | 9.0 |
| Airless body 10 km | 16.6 | 291 | 48 | 78 / 39 (10) | 0 | 3.9, 201 | 5.5 | 7.1 |
| Airless body 3 km, pitch 3 | 12.6 | 290 | 46 | 99 / 39 (8) | 0 | 4.0, 200 | 4.8 | 5.6 |

Levels in frustum, badlands 300 m: `0:1 1:5 2:9 3:12 4:9 5:7 6:10 7:10 8:11 9:12 10:9 11:7 12:3` (about 7 to 12 per level at every level: the ring structure above). Vertex spacing: median 18 px, worst 32 px (badlands 300 m); 9.8 and 26 px (airless 300 m).

### Hub and water views (what plan 1498 and this plan's earlier runs measured)

| View | GPU ms | Prims k | Chunks drawn / in frustum (below horizon) | Water drawn / in frustum (below) | No terrain: GPU ms |
|---|---|---|---|---|---|
| Hub, 1920x1080 (tour, three runs) | 6.6 to 9.8 (noisy) | 964 | 213 / 83 (23) | 153 / 61 (23) | - |
| Pad, 3 s after launch | 7.2 | 658 | 233 / 93 (22) | 161 / 53 (22) | 6.2 |
| 500 m over the pad | 8.9 | 596 | 205 / 73 (21) | 156 / 49 (21) | 6.4 |
| 10 km over the sea (two runs) | 14.0 / 10.5 | 472 | 88 / 37 (13) | 81 / 32 (13) | 6.1 |
| Orbit 100 km | 6.0 | 387 | 37 / 24 (4) | 37 / 24 (4) | 4.4 |
| Orbit 1000 km (far globe, no chunks) | 4.0 | 282 | 0 | - | - |

Hub accounting: about 214 terrain chunks x 2304 + 153 water chunks x 2048 = 805 k of the 964 k primitives; buildings and the rest are about 160 k.

GPU passes (hub-like views, ms): opaque 3.3 to 5.6, depth pre-pass 0.3 to 0.8, transparent 1.1 to 2.1, tonemap 1.3 to 1.7 (high for one pass: plan 1498 item), sun shadow maps 0.1 to 0.4.

### What the measurements say

1. **At the worst views the terrain's own geometry is the smaller part.** With a plain material the whole terrain-plus-water costs 2.1 ms (badlands 300 m: 8.3 against 6.2 with no terrain), 0.7 ms at 10 km, 0.6 ms along the range, 3.4 ms on the airless body at 300 m. The remaining 14 ms (badlands) and 19.6 ms (airless) are the **ground shader**, and switching only the detail textures off (`detail_on=0`) takes 22.3 to 10.7 ms and 26.9 to 9.0 ms. So triangle-count LOD and culling can win about 1 to 2 ms at 300 m, not 10. The ground bake (plan 501) made no difference in these views (`PERIAPSIS_TERRAIN_BAKE=off`: 21.9 against 22.3): it does not cover the near ground, and the airless body has none.
2. **A quarter of the in-frustum chunks are behind the horizon** (13 to 27 %: 23/83, 22/93, 20/105, 14/47, 13/87) and are drawn, in the pre-pass and in the main pass. Those are coarse, so each costs a full 2304 triangles of a large chunk.
3. **Water is a third of the hub's triangles** and a flat sphere that needs no 32 x 32 grid at fine levels: 153 water chunks x 2048 = 313 k triangles in the hub (125 k in the frustum), 30 to 35 chunks in every mountain view (the coasts), all in the transparent pass (1.1 to 2.1 ms).
4. **The depth pre-pass must stay.** With `rendering/driver/depth_prepass/enable=false` the hub went from about 7 to 14.6 ms (opaque pass 3.3 to 9 to 11 ms): the expensive ground shader then runs on overdraw. Leaving only the terrain out is not possible per material in Godot (the pre-pass takes every opaque surface); an engine patch is not recommended.
5. **CPU is not the problem.** `terrain.scheduler` costs 0.14 to 0.27 ms per frame (6.7 ms worst frame while the orbit at 100 km kept moving), the 2 ms upload budget is held, render CPU 1.7 to 2.5 ms is hidden under the GPU. Draw calls (82 to 222) are not what the GPU waits on, so **merging chunks to cut draw calls is not worth its cost** (it would also defeat per-chunk culling and the bake slots).
6. The split rule ignores field of view and resolution (a zoomed camera or a 4K window gets the same chunks) and has no hysteresis.

## Proposal

Slices in order of expected gain per risk. Each is measured with the slice-0 harness before and after, and the picture at each view is compared to the previous (no visible change outside the intended one).

### Slice 0: measurement harness (done on the branch, commit "measurement hooks")

`TerrainNodes.ViewStats`, `PERIAPSIS_TERRAIN_HIDE`, `PERIAPSIS_TERRAIN_PLAIN`, bodylook `-look-find` and `PERIAPSIS_LOOK_MEASURE`, the tour's `terrainView`, Boot profile scopes (`render.primitives-k`, `terrain.view-*`). To add: a `-harness terrain-lod` scenario that runs the nine views above in one go and writes one JSON table (so the acceptance table is one command), and a pixel-error check (see Harness checks).

### Slice 1: horizon culling (expected: 13 to 27 % of the in-frustum chunks, about 10 to 20 % of the terrain and water triangles, and the same share of the pre-pass)

Per update (the scheduler already runs when the view moves) compute, for each drawn chunk, whether it lies wholly behind the horizon: the angle between the chunk's direction and the camera's direction is larger than `acos(R / d) + acos(R / (R + hMax)) + chunk angular radius` (`hMax` = the body's highest ground, `MaximumProceduralElevationMetres` plus the map's maximum). Set `Visible = false` on those nodes (kept in the drawn set, so the scheduler and the cache are unchanged and there are no holes when the camera moves back). Water chunks use the same test. A camera below the sea or inside a crater (camera under `R`) disables the test. Cost: one dot product and `acos` per chunk, about 200 chunks, well under 0.05 ms; cache the horizon angle per camera position (the update already skips an unchanged view).
Risk: a wrong margin hides a visible chunk (a mountain beyond the horizon seen over the bulge). The margin is the full height range, so it errs on the side of drawing. The harness compares a picture with and without the cull and fails on any pixel difference.
Extension in the same slice: do not **request** builds for leaves wholly below the horizon (they are drawn only at the coarse levels that are already cached), saving worker time; keep them in the quadtree.

### Slice 2: water on a coarser index grid (expected: 100 k of the hub's 125 k in-frustum water triangles, 0.3 to 0.5 ms of the transparent pass; 30 to 35 chunks in every mountain view)

Water is a sphere at sea level; only its depth-tested edge against the terrain matters. Build the water mesh of a chunk at 16 x 16 or 8 x 8 quads when the chord sag stays under 0.25 m (sag of a quad = `s^2 / (8 R)`: level 5 and below keep 32, level 6 to 7 take 16, level 8 and deeper take 8 on the home body; computed from the body radius, so any ocean body). Keep the same vertex positions as the 32 grid at the shared corners so coastlines do not move. Expected tie to the terrain's own sag (0.3 m at 32 quads) is the acceptance bar: shoreline position against the current picture within 1 px.

### Slice 3: a cost-tuned screen-space split rule with hysteresis (expected: 30 to 45 % fewer chunks in the dense rings at Low and Medium)

Replace `SplitFactor` by a pixel measure: split a node while the projected vertex spacing `s / d x viewportHeight / (2 tan(fov/2))` exceeds a target in pixels, `TerrainQuality.TargetSpacingPixels` (candidates: Low 40, Medium 32, High 24; today's measured worst is 29 to 39, median 16 to 24, so High is about the current look). The camera's field of view and viewport height come from the head each update (`TerrainNodes.Update` gets them), so a zoomed camera refines and a 4K window does too. Use the hysteresis that the quadtree already declares and never applies (`_split`: a node stays split until the measure is 1.2 x the target) so a camera hovering at a boundary does not rebuild chunks, and so the level change is not a pop on every small move. Distance terms stay in metres near the camera: **chunks within 1 km of the camera never get coarser than today** (the drawn mesh must stay within a few cm of the surface the vehicle's contact sees; contact itself is untouched, it samples the elevation function).
Cost model: ring chunk count is proportional to the square of the split factor, so a Medium target of 32 px against today's effective 1.5 (about 26 px) cuts the dense levels by roughly `(26/32)^2 = 0.66`.
Popping: the geometric error at the switch is at most the target in pixels over two, so a switch moves a silhouette by under a pixel at High and up to 2 px at Low; add a 0.3 s cross-fade only if the harness picture diff shows visible pops (open decision 3); do not build geomorphing in this plan.

### Slice 4: index-decimated far chunks (expected: a further 25 to 50 % of the remaining far triangles)

A chunk keeps its 33 x 33 vertex data (normals, UVs, bake slot, edge-normal rule stay as they are) but draws with a **16 x 16 or 8 x 8 index buffer** when its projected spacing at the 32 grid is under a lower threshold (chosen as a third rule beside the split rule: a leaf is drawn at 32 while spacing is over the threshold, 16 under half of it, 8 under a quarter). The index buffers are shared per cube face and per decimation (three arrays, built once; the skirt indices decimated to match). Cracks between chunks of different decimation are hidden by the existing skirts, as level steps are today; the decimated edge row follows every second vertex so the skirt keeps its depth. This is cheaper and safer than variable grid sizes (which would break `TerrainChunk.QuadsPerSide`, the bake attributes and the cache).
Check before building: the ground bake and the shader read vertex attributes only, so they do not care about the index buffer. Gain is measured after slice 3 (the far rings may already be cheap enough).

### Slice 5: data-driven flat chunks (optional, only if slices 1 to 4 fall short)

When a chunk is built, its grid gives the residual of its odd vertices against the average of their neighbours: a chunk whose largest residual is under a fraction of a pixel at the distance it is drawn at can draw with the 8 x 8 index buffer whatever its level (sea floor, plains). Stored with the chunk, so no extra sampling. Deferred because it needs the build result before the choice and makes the draw set depend on data.

### Out of this plan but the bigger lever (open decision 1)

The ground shader is 14 to 20 ms of the 22 to 27 ms at 300 m in mountains and on the airless body, with the detail lookups alone 11.6 and 17.9 ms. A separate plan (1500, proposed) should: stop detail fetches by fragment distance more aggressively (fine detail already fades 60 to 700 m, coarse 500 to 6000 m, smooth 1500 to 8000 m; measure what is really fetched by pixel), use the 8x anisotropic setting only where the surface is steep to the view, extend the ground bake (plan 501) to the near levels and to the airless bodies, and re-read the tonemap pass at 1.3 to 1.7 ms. This plan changes no shader.

## What stays unchanged

Ground contact, camera collision, the cache, the worker count, the 2 ms upload budget, the skirts, `MaxLevel` 12, the shader, the ocean rule and the display distance (1.17 radii). `TerrainChunkScheduler` keeps its no-hole coverage rule.

## Expected effect, honestly

| View | GPU ms now | Where the saving comes from | Expected after (ms) |
|---|---|---|---|
| Hub | 6.6 to 7.6 (plan 1498) | slices 1, 2, 3: about 200 k of 805 k terrain and water triangles | 0.8 to 1.2 less |
| Badlands 300 m | 22.3 | the 2.1 ms geometry floor falls by about 40 %; the shader (14 ms) does not move | 21.0 to 21.5 |
| Badlands 10 km | 15.3 | 0.7 ms floor and 1.0 ms of water | 14.4 to 14.8 |
| Along the range | 11.3 | 0.6 ms floor | 10.9 to 11.1 |
| Airless 300 m | 26.9 | 3.4 ms floor falls by about 40 % | 25.5 |
| Orbit 100 km | 6.0 | few chunks | no change |

These are small next to the shader. If the owner wants a real change at the mountain views the approval question is open decision 1.

## Acceptance (all at Medium 1920x1080, vsync not capped, `-harness terrain-lod`, median of 90 frames, two runs, the GPU compared inside one run)

- Triangles (main viewport, prims) at the nine views: hub 964 k to at most 760 k; badlands 300 m 628 k to at most 480 k; badlands 10 km 501 k to at most 400 k; badlands horizon 457 k to at most 380 k; airless 300 m 401 k to at most 330 k; airless 10 km 291 k to at most 250 k.
- Chunks drawn below the horizon in the frustum: 0 at every view.
- GPU ms: no view slower; the hub 0.8 ms or more faster; the badlands and airless 300 m views 1 ms or more faster; badlands 10 km 0.5 ms or more.
- CPU: `terrain.scheduler` stays at or under 0.3 ms steady and the worst frame at or under 7 ms in the moving orbit; upload main-thread time not above 2 ms.
- Quality: the horizon cull picture identical to the uncut one at every view; vertex spacing in pixels (worst) at most the preset's target at High and no more than 40 px at Low; shoreline within 1 px; contact unchanged (existing `terrain`, `landing`, `contacts` scenarios pass).
- Chunks within 1 km of the camera: same levels as before the change.

## Harness checks

1. `-harness terrain-lod`: the nine views, one JSON row each (GPU median, prims, draw calls, chunks drawn, in frustum, below horizon, water, levels, spacing median and worst in px), with the pictures. A mode that runs a view with the new rules off (`PERIAPSIS_TERRAIN_LOD=legacy`) so before and after come from the same build.
2. Cull equality: the same view with the horizon cull on and off, pixel diff must be zero.
3. Pixel error: for 2000 points of the drawn chunks' interiors, the mesh height against the sampler, projected to pixels at the camera: the 99th percentile at most the target, reported per level.
4. Pop check: move the camera 100 m and 1 km at 30 m/s over the badlands and count frames in which more than 40 chunks changed level, and the largest pixel difference between consecutive frames that is not the camera's motion.
5. Hysteresis: a camera held at a split boundary for 120 frames builds no chunk after the first frames.
6. Contact: `terrain`, `landing`, `contacts`, `wheels` scenarios (the sim's own ground sampling).

## Risks

- **Over-promising:** the shader is most of the cost; this plan cannot fix that (see decision 1).
- Horizon margin (slice 1) wrong at a body with big relief on a small radius: the margin is computed from each body's own highest ground, and the equality check runs on the small bodies too.
- Pixel rule on a ultra-wide or zoomed camera sends a lot of builds: the worker queue is distance-ordered and the cache holds 512; the check counts builds during a zoom.
- Water decimation shifts the coast (slice 2): bounded by the sag rule and the 1 px check.
- Popping (slice 3): bounded by the hysteresis and the target; a fade is available if the pop check fails.
- Index decimation (slice 4) and the edge-normal rule: the normals still come from the 33 grid; at a 16 grid the shading is smoother than the geometry, checked in the picture diff.

## Open decisions for the owner

1. **Is the ground shader in scope?** It is 14 to 20 ms of the 22 to 27 ms at mountain and airless views at 300 m; this plan's geometry work is about 1 to 3 % of that. Recommended: approve this plan as it stands (hub and distance wins, small at 300 m) and open plan 1500 for the shader.
2. Pixel targets per preset: Low 40, Medium 32, High 24 (High is about today's look). Is a visible loss of mesh fineness at Low acceptable?
3. A 0.3 s cross-fade at level switches if the pop check fails, or accept up to 2 px pops at Low?
4. Water: is a 0.25 m sag limit (shoreline within 1 px) right, or should water stay on the 32 grid for the High preset?
5. Slice 5 (flat chunks by data) in or out of this plan.
6. Keep the measurement switches (`PERIAPSIS_TERRAIN_HIDE`, `PERIAPSIS_TERRAIN_PLAIN`, `PERIAPSIS_LOOK_MEASURE`, `-look-find`) in main as harness-only tools (recommended; they cost one static bool each).

## Notes for the implementer

- `TerrainNodes.Update` gets the camera's field of view and viewport height (the head has both: `Camera3D.Fov`, `Viewport.GetVisibleRect`); `TerrainQuadtree.BuildNode` takes the pixel target as a field.
- A new quadtree rule is engine-free and unit-tested in `data/` (distance, fov, resolution to leaf set; hysteresis; 2:1 balance still holds; no hole in the scheduler's coverage).
- Per AGENTS.md: measure ms per frame against the stock baseline, repeat runs, keep new work out of the per-frame path when the view is unchanged (`Update` already skips a settled view).
- Harness scenarios: temp `-saves`, `-content-settings`, `-game-settings`, `--audio-driver Dummy`, `--max-fps` only when not measuring.

## Outcome (2026-11-06, implemented: slices 1 to 4; slice 5 out by the owner's decision)

Status: **implemented, owner-approved** ("improve everything we can without losing fidelity; distant fidelity that is not perceivable is fine"). Decisions taken: targets Low 40 / Medium 32 / High 24 px, near guard 1 km, water by sag 0.25 m, measurement switches stay as harness tools, no cross-fade (the pop check passed).

### What was built

- **Slice 1, horizon cull** (`TerrainHorizon`, `TerrainNodes.CullHorizon`). A drawn chunk (terrain and water) is hidden (`Visible = false`, kept in the drawn set) when its cap (direction of its centre, the largest angle to a vertex, its largest radius, all read from its own vertices) is wholly behind the horizon of a ball inside the ground: radius = lowest ground of the body (sampled once a degree on a worker) less 15 % of the relief range. This is rigorous (anything hidden by the ball is hidden by the body) and so less aggressive than the plan's measure (`ViewStats`' old "below horizon" count used the sea-level sphere and 8 km of relief): measured, **0** visible chunks are below that old horizon at every view, and 23 to 46 of the drawn chunks are hidden. The horizon test is checked by brute force in `TerrainLodTests` (4000 random cameras and chunks, 40 points each: a hidden chunk's every point is behind the ball).
- **Slice 2, water grid** (`TerrainChunk.WaterStep`, `GenerateWater`). Water at level 7 takes every second vertex of the 32 grid, level 8 and deeper every fourth (compact 17 x 17 and 9 x 9 meshes, the full grid's corners, coastline vertices unchanged); the worst sag (middle of a quad's diagonal) is under 0.25 m (test). Water chunks drawn in the frustum cost 128 or 512 triangles instead of 2048.
- **Slice 3, pixel split rule** (`TerrainQuadtree.TargetSpacingPixels`, `ProjectionScalePixels`, `TerrainLodRules`). A node splits while its vertex spacing (edge arc over 32, at its centre's distance, times height / (2 tan(fov / 2))) is over the preset's target; a node that split last time holds on until it is 1.2 times under it (the hysteresis the quadtree had declared and never used); a node that reaches within 1 km of the camera keeps the legacy rule. The head feeds the camera's field of view and the viewport height every frame, so a zoom or a 4K window refines. **Finding:** the 2:1 balance grades every ring outward from the finest leaves near the camera, so the leaf count hardly depends on the target (Low and Medium equal the legacy count at 300 m; the test says so). The rule's real gain is hysteresis and fov/resolution awareness, and what slice 4 needs.
- **Slice 4, index decimation** (`TerrainChunk.DecimatedTriangles`, `TerrainLodRules.DecimationStep`, `TerrainNodes.UpdateDecimation`). Because slice 3 alone cannot remove the balance-forced chunks, a drawn chunk is drawn with every 2nd or 4th vertex (the vertex data is the full chunk's, skirt included) at the coarsest step that keeps its on-screen vertex spacing at or under the preset's target (a 10 % band against flipping; a chunk within 1 km of the camera is always whole; finer is applied at once, coarser within a 1.5 ms budget). Every drawn mesh therefore has vertices at most the target apart, whatever level the balance forced: the picture at High keeps its 24 px or better. Chunks decimated in the views: 5 to 39 of 44 to 93 drawn in the frustum.

### Measured (Medium, 1920x1080, sun 80 degrees up, `-harness terrain-lod`; before = `PERIAPSIS_TERRAIN_LOD=legacy PERIAPSIS_TERRAIN_CULL=off` of the same build; prims = triangles of the main viewport, which counts the depth pre-pass and the colour pass, so a terrain triangle counts twice; the GPU was shared with other agents running Godot: GPU ms differ by up to 2 ms between identical runs, read them as an order only)

| View | Prims k before / after | Target | Draw calls before / after | GPU ms before / after | Chunks in frustum before / after (+ hidden) | Worst spacing px |
|---|---|---|---|---|---|---|
| Badlands 300 m | 628 / 490 | 480 | 222 / 184 | 12.7 / 12.1 | 105 / 90 (+43) | 31.9 |
| Badlands 10 km | 501 / 457 | 400 | 161 / 144 | 11.1 / 9.1 | 47 / 44 (+36) | 31.6 |
| Badlands 3 km along the range | 457 / 389 | 380 | 91 / 66 | 10.6 / 11.1 | 58 / 49 (+41) | 31.9 |
| Mountains 300 m | 506 / 448 | - | 126 / 144 | 10.0 / 9.1 | 68 / 93 (+46) | 27.7 |
| Mountains 10 km | 460 / 412 | - | 108 / 88 | 10.9 / 10.5 | 48 / 41 (+34) | 30.7 |
| Mountains 3 km | 441 / 386 | - | 84 / 64 | 8.8 / 8.8 | 50 / 43 (+39) | 31.1 |
| Airless 300 m | 399 / 256 | 330 | 92 / 76 | 13.6 / 10.1 | 87 / 71 (+30) | 28.8 |
| Airless 10 km | 291 / 256 | 250 | 48 / 44 | 10.2 / 8.5 | 39 / 35 (+23) | 28.6 |
| Airless 3 km | 290 / 248 | - | 46 / 38 | 10.9 / 10.6 | 39 / 31 (+26) | 30.0 |

The "in frustum" before counts include chunks behind the horizon (they were drawn); after, the hidden ones are in brackets and are not drawn.

Not met, and why: the plan's triangle targets at badlands 10 km (400 k) and 300 m (480 k), the range view (380 k) and airless 10 km (250 k). The scene without any terrain already costs 331 k primitives at badlands 10 km (plan 1499 measurements: sky, buildings, sea), so the target of 400 k left 69 k for the whole terrain; the result is 457 k, within 14 % of the floor. Triangle count at 300 m fell by 22 % (badlands) and 36 % (airless). The GPU did not move 1 ms at badlands 300 m: the ground shader (14 ms of 22 on a quiet GPU) is the cost there, as the plan said (plan 1502 works on it).

- **Cull equality:** with the water hidden, the picture with the cull on against the cull off differs in 0 pixels in the four views whose own repeat (cull on against cull on, a few frames later) differs in 0, and in 31 to 494 pixels (largest channel difference 2) in the five views whose own repeat differs in 14 to 425 (the render noise of the water's neighbours and the ground bake; both counts are in the JSON: `CullOffDifferentPixels`, `NoiseFloorDifferentPixels`). The cull-off count never exceeds the noise floor by more than the noise itself.
- **Pop check:** a 1 km flight at 30 m/s over the badlands at 3000 m (2000 frames): 4 chunk changes in all (legacy 15), none in a frame above 4; worst frame 30.6 ms (legacy 27.9, the vsync step), upload at most 1.93 ms.
- **Hysteresis:** a camera swung 15 % in height (4 cycles of 90 frames): 0 chunk changes in any cycle (legacy 15 per cycle, 45 after the first).
- **CPU:** `terrain.scheduler` unchanged in the flight (frame median 16.67 ms, the vsync step); upload 1.93 ms against the 2 ms budget. Render CPU 3.1 against 3.2 ms (badlands 300 m), 2.1 against 3.2 (10 km).
- **Contact:** unchanged by construction (the sim samples the elevation function, not the mesh); the quick tier plus the targeted terrain tests pass.
- **Not done:** the plan's skipped "no build requests below the horizon" (workers only); the 99th percentile mesh height error per level (the decimation keeps spacing at or under the target; it was not measured as height error).

Pad scene (`-harness pad-idle`, Medium, 1920x1080, the home pad 3 s after launch; the hub's terrain and water are this view): main-viewport primitives **654 k before, 479 k after (-27 %)**; chunks in the frustum 92 before (some behind the horizon), 71 after. The 964 k of plan 1498's hub counted the hub's buildings and the 883 draw calls; the terrain-and-water part falls by the same 175 k. The full hub tour was not re-run (one tour is about an hour on the shared GPU).

Corrections to the lines above: the scheduler's own cost was not measured separately from the frame (the flight's frame median is the vsync step), and the cull equality holds to the noise floor of the renderer (the cull-off count is within the cull-on repeat's count in every view), not to zero pixels in the five noisy views.
