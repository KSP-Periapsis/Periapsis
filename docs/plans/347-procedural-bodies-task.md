# 347 task: terrain for the bodies with no height map

Read `docs/plans/347-procedural-bodies.md` for the findings, the design and the measurements. Context files: `data/Scene/BodyElevationSampler.cs`, `data/Scene/BodyElevationCatalog.cs`, `data/Scene/TerrainDetail.cs` (plan 256, the other procedural layer), `data/Scene/StockBodyConfigGenerator.cs`, `sim/Bodies/SurfaceQuery.cs`, `godot/Scripts/BodyNodes.cs`, `godot/Scripts/BodyLookCheck.cs`, `godot/Scripts/RoverTerrainCheck.cs`, `docs/14-planetary-scene-data.md` sections 7.14 and 7.23, `docs/15-celestial-body-data.md` section 11, `docs/analysis-tools/assetprobe/ProcMods.cs`.

Done (2026-10-18):

- Research: the 360 components under the 18 terrain roots, the families that displace height, their layouts and the five bodies' values (`docs/14` 7.23); the rotation period field in all 17 bodies (`docs/15` 11); `assetprobe procmods`.
- Reader (`ProceduralTerrainReader`), model and noise (`ProceduralBodyTerrain`), sampler path and fingerprint, catalogue registration; `BodyRotationReader` and `StockBodyConfigGenerator.ResolveRotationPeriod`.
- `SurfaceQuery.ContactRadius` follows a procedural-only body's ground below the datum.
- Godot: terrain for any body with terrain (`HasTerrain`), terrain distance and globe size with the body's relief, `bodylook -look-heights`, `rover-terrain -rt-body <id>`, `terrain` sharpness-gain floor.
- Tests: `ProceduralTerrainTests` (Data; 6 without an install, 6 install-backed), `ProceduralBodies347Tests` (Sim; 1 without, 2 install-backed). Full `dotnet test Periapsis.sln` result in the merge report.

Not done: the original's noise function (not in the data); rotation of ids 6, 9, 12, 13, 14 is an assumption (known-bugs); local decals (id 15) and anomalies (plan 346); Unity (frozen).

Run: `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`; harness `-harness bodylook -look-body 7 -look-lat 40 -look-lon -60 -look-heights 2,5000,9000,150000`, `-harness rover-terrain -rt-body 7 -rt-lat 40 -rt-lon -60` with `-craft "<install>/Ships/SPH/Prospector Rover.craft"`, `-harness terrain`; temp `-saves`, `-content-settings`, `-game-settings`.
