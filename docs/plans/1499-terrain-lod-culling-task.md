# Task 1499: terrain level of detail and culling

Plan: `1499-terrain-lod-culling.md`. Not approved yet; no slice 1 to 5 code exists. On the branch only the measurement hooks (slice 0) are in.

Slice 0 (done): `TerrainNodes.ViewStats`, `PERIAPSIS_TERRAIN_HIDE`, `PERIAPSIS_TERRAIN_PLAIN`, `BodyLookCheck.FindRough` (`-look-find`), `PERIAPSIS_LOOK_MEASURE`, the tour's `terrainView`, Boot scopes `render.primitives-k`, `render.main-primitives-k`, `terrain.drawn-chunks`, `terrain.view-*`.

To do after approval, in order, each with the nine-view table before and after:

1. `-harness terrain-lod` (nine views, JSON, pictures) and `PERIAPSIS_TERRAIN_LOD=legacy`.
2. Slice 1: horizon culling of drawn terrain and water chunks, build requests skipped below the horizon; cull equality check.
3. Slice 2: water on 16 and 8 grids by chord sag; shoreline check.
4. Slice 3: screen-space split rule, per-preset targets, hysteresis, field of view and viewport height input, near-ring guard (1 km); unit tests in `data/`; pop and hysteresis checks.
5. Slice 4: decimated index buffers for far chunks (only if the numbers need it).
6. Docs: `docs/00-project-plan.md`, `godot/README.md` harness list.

Verify: `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), quick tier plus the targeted `data/` tests, the harness scenarios in the plan's check list.
