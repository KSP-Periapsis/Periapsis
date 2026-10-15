# 261 task — Height-mapped terrain in the Godot head

Read `docs/plans/261-godot-terrain.md` first, then `AGENTS.md` (Unity compile-check sections), `godot/README.md`,
`docs/23-axes-and-handedness.md`. Branch `261-godot-terrain` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/TerrainQuadtreeRenderer.cs` (all), `BodyRenderer.cs` around the `TerrainQuadtreeRenderer`
  construction and where it decides terrain vs sphere, `QuadsphereMeshBuilder.cs`
- `data/Geometry/TerrainQuadtree.cs`, `TerrainChunk.cs`, `TerrainBuildQueue.cs`, `TerrainChunkCache.cs`
- `data/Scene/BodyElevationSampler.cs`, `BodyElevationCatalog.cs`, `TerrainDetail.cs`
- `godot/Scripts/BodyNodes.cs`, `Boot.cs`, `GodotFrames.cs`, `PadGround.cs`, `Harness.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft "<install>/Ships/VAB/Kerbal X.craft" -harness <scenario> -out <temp dir>` (add `-site runway` / an SPH craft where needed; see `godot/README.md`).
- Unity offline compile: `AGENTS.md` recipe, Unity at `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`, csproj in your temp dir.
- Unity MCP via ToolSearch ("unity") if connected.

## Blocks

0. **Baseline:** Godot `pad-idle`, `launch` JSON; Unity pad-view capture via MCP if reachable.
1. **Scheduler** in `data/Geometry`, generic over the mesh handle, moving selection/LRU/request/cancel/skirt logic verbatim.
   Tests with a fake handle and a synchronous or drained build queue: coverage invariant (drawn keys cover the cube faces
   exactly once once builds finish), no drawn key under a drawn ancestor at any step, LRU capacity and order, skirt depths by hand.
2. **Unity** `TerrainQuadtreeRenderer` delegates to it; public counters unchanged. Offline C# 9 compile. Grep changed Unity
   files for lines beginning with a quote.
3. **Godot `TerrainNodes`**: per body with a height map, under the body's spin node; `ArrayMesh` per chunk; body colour map
   material; water for ocean bodies; sphere hidden when terrain is shown (same rule as Unity). 2 ms upload budget.
4. **Harness `terrain`**: three ray casts down at known lat/lon (state them, at least one off the KSC flatten on a hill) →
   compare with `BodyElevationSampler`; JSON with expected/measured/diff; screenshots `terrain-west.png` (pad looking west)
   and `terrain-high.png` (20 km up). Record frame time.
5. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile; Godot build with
   no new warnings; rerun baselines; `godot/README.md` scenario table; roadmap step 2 links plans 261/262.

## Acceptance criteria

- [x] Selection/LRU/request/skirt logic exists only in `data/Geometry`
- [x] Scheduler tests include the coverage invariant and pass
- [x] Godot terrain height at three points matches the sampler within the stated tolerance (numbers in report)
- [x] Screenshots show terrain without holes; frame time reported
- [x] `dotnet test` green; plugins synced; Unity offline compile OK; Godot build clean
- [x] Godot `pad-idle`/`launch` unchanged; Unity capture compared if MCP reachable (else say not run)
- [x] Docs updated

## Notes

- Unity scripts C# 9; `data/` no engine types; SPDX headers; one Godot class per file, `partial` for node scripts.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
