# 261-godot-terrain.md — Height-mapped terrain in the Godot head (Godot step 2, part A)

**Status:** DONE (2026-10-15). Terrain chunk scheduling shared in `data/Geometry`; Godot draws height-mapped terrain. Deferred: Unity in-Editor terrain comparison; crack issue in `known-bugs.md`.

## Goal

Near the ground the Godot head shows the same terrain the sim collides with: the home body (and any focused body with a
height map) drawn as quadtree LOD chunks with the elevation map plus plan 256's procedural detail, instead of a smooth
sphere and a flat plane. Roadmap `docs/plans/godot/README.md` step 2. The pad and runway facility models, their
collision and the wheel-load parity check are part B (plan 262).

## Problem

The Godot head draws each body as a sphere (`godot/Scripts/BodyNodes.cs`) and puts a flat 800 m plane under the craft
(`PadGround.cs`). Anything that happens away from the pad (a runway roll, a landing, a low pass over hills) has no visible
ground. The Unity head renders terrain with `unity/.../TerrainQuadtreeRenderer.cs`, but the parts that are not
presentation sit in that file too:

- **Display-set selection** (`ChooseDisplay`/`ApplyDisplay`, `NearestAncestor`, `IsDescendant`, `HasAncestorIn`): which built
  chunks to draw so that the surface has no holes or overlaps while chunks are in flight.
- **Mesh LRU bookkeeping** (`CacheMesh`, `_meshCache`, `_cacheOrder`, capacity 512) and the request ordering by distance
  (`RequestMissing`, `CancelUnwanted`).
- **Skirt depth per level** (`SkirtDepthForLevel`).

The chunk geometry itself (`TerrainQuadtree`, `TerrainChunk`, `TerrainBuildQueue`, `TerrainChunkCache`) is already in
`data/Geometry`.

## Solution

- **Shared scheduler in `data/Geometry`.** A `TerrainChunkScheduler<TMesh>` (name free) that owns the quadtree, the build
  queue, the "what to draw" selection, the mesh LRU, request ordering, cancellation and skirt depth. It is generic over the
  head's mesh handle: each frame it takes the camera position in body-fixed metres and two callbacks — upload (finished
  `MeshData` → `TMesh`, within a time budget) and release (`TMesh` evicted from the LRU) — and exposes the set of keys to draw
  with their meshes. Selection logic moves verbatim from Unity; this is a move, not a redesign.
- **Unity renderer becomes a thin head.** `TerrainQuadtreeRenderer` keeps Unity mesh building (`BuildUnityMesh`,
  `BuildWaterMesh`), the chunk `GameObject` pool, and visibility; it delegates the rest. Its public counters stay (other code
  and the harness read them).
- **Godot `TerrainNodes`.** One per body with a height map, parented under the body's spin node in `BodyNodes`. It turns
  `MeshData` into `ArrayMesh` (positions, radial normals, UV, elevation in a custom channel or `UV2`) through `GodotFrames`
  (the axis rule and the `.mu`-style reflection do not apply: this is sim-frame geometry, so it uses the sim→Godot rotation
  only). Material: the body's colour map on the chunk UVs, lit; water chunks for ocean bodies with a plain material. The
  body sphere hides when terrain is shown, as in Unity (same distance rule, read from `BodyRenderer`'s criterion and moved to
  `data/` if it is a rule).
- **Precision.** Chunks are positioned relative to their `CentreWorld` with local float offsets, as the data already gives,
  and placed camera-relative like the body. The double-precision engine build means no extra rebasing is needed; note it in
  the plan outcome if jitter shows.
- **`PadGround` stays** until plan 262 brings the real pad; it is drawn only within its 800 m.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Geometry/TerrainChunkScheduler.cs` | New | Shared selection/LRU/requests |
| `unity/.../TerrainQuadtreeRenderer.cs` | Modify | Delegate to scheduler |
| `godot/Scripts/TerrainNodes.cs` | New | Godot meshes and nodes |
| `godot/Scripts/BodyNodes.cs`, `Boot.cs`, `Harness.cs` | Modify | Wire terrain; harness scenario |
| `tests/Periapsis.Data.Tests/TerrainChunkSchedulerTests.cs` | New | No holes, no overlaps, LRU |
| `godot/README.md`, roadmap | Modify | Docs |

## Implementation Order

1. Scheduler in `data/` with tests (fake mesh handle).
2. Unity renderer on the scheduler; offline compile; Unity terrain unchanged.
3. Godot `TerrainNodes`, wired in `BodyNodes`/`Boot`.
4. Harness scenario `terrain` and the height check.
5. Sync plugins, docs.

## Verification

- **Unit:** for a scripted camera path, after each step the drawn set covers the sphere exactly once (sum of drawn key areas
  = 6 faces, no drawn key has a drawn ancestor), once every request has finished; LRU never exceeds capacity and evicts
  oldest first; skirt depth for level 0 and 10 against hand values.
- **Height check (Godot harness `terrain`):** with the craft on the runway (or a known lat/lon off the KSC flatten, e.g. a hill
  west of KSC), ray-cast down in the Godot scene at three known points and compare the hit radius minus body radius with
  `BodyElevationSampler`'s render elevation (plus plan 256 detail if that is what the mesh carries). Tolerance: the chunk's
  triangle interpolation error at the finest level, stated in metres.
- **Visual:** screenshots from the pad looking west (hills), and from 20 km up; no holes or cracks (skirts).
- **Regression:** Unity terrain unchanged (offline compile; MCP capture of the pad view before/after if reachable); Godot
  `pad-idle`/`launch` numbers unchanged; Godot frame time recorded with terrain on.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Move breaks Unity's no-hole selection | High | Verbatim move; coverage invariant test |
| Godot main-thread upload spikes | Medium | Same upload budget (2 ms) as Unity |
| Elevation value channel differs by head | Low | Both read `MeshData.ElevationsMetres` |
| Terrain colour differs from Unity | Low | Looks need not match (roadmap "Not on this list") |

## Future Enhancements

1. Plan 262: facility models, collision, wheel-load parity.
2. Terrain shader with slope/height colouring like Unity's `BodyLOD`.

## Outcome

- `dotnet test`: Data 866 (15 new scheduler tests incl. the coverage invariant), Sim 2460, all pass. Plugins synced; Unity offline C# 9 compile clean. Unity not run in the Editor.
- Godot `terrain` height check (ray cast through uploaded triangles vs `BodyElevationSampler`): site centre 63.785 m diff 0; hill 399.191 m diff 0; sea floor −943.059 m diff 0.002 m (tolerances 0.05–0.06 m).
- Godot `pad-idle`/`launch` sim numbers unchanged. Steady terrain frame 0.72 ms mean at the pad, 225 chunks, level 12.
- Departure: the body sphere is kept, shrunk to R − 5 km, as backing for pixel cracks (known-bugs). Reviewer tried disabling culling; worse, reverted.
- Plan 296 (2026-10-16) removed that departure: the cracks were skirt walls wound into their own chunk (`data/Geometry/TerrainChunk`), not a depth problem; the backing sphere is gone.
