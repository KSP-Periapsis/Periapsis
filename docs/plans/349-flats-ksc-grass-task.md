# 349 task: level flats, grass at the space centre, quieter shader craters, aligned globe, debug from pause

Read `docs/plans/349-flats-ksc-grass.md`. Context files: `data/Scene/ProceduralBodyTerrain.cs` (`PlanetNoiseTerm`), `data/Geometry/BiomeSurfaceRules.cs`, `data/Scene/BiomeSurfaceImages.cs`, `data/Geometry/TerrainShadingRules.cs`, `godot/Scripts/TerrainShader.cs`, `godot/Scripts/BodyNodes.cs`, `godot/Scripts/BodyLookCheck.cs`, `godot/Scripts/Hub/Boot.Hub.cs`, `godot/Scripts/Hub/DeployDebugCheck.cs`, `data/Geometry/EquirectMap.cs`.

Done (2026-10-18): the planet term's floor band and slope ease; the space-centre grass override in the biome bake; `OpenDebugFromPause`; the crater constants and fade; the globe's UV transform and `globeAlignment` in `bodylook`.

Tests: `ProceduralFlats349Tests` (Data, 3, no install), `SpaceCentreBiomes349Tests` (Sim, 1, install-backed), the harness `deploy-debug` checks. Full `dotnet test Periapsis.sln` result in the merge report.

Run: `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln`; `dotnet build godot/Periapsis.Godot.csproj`; `-harness bodylook -look-body 5 -look-lat -0.097 -look-lon 164.557 -look-heights 5000,700000` (read `globeAlignment`), `-harness bodylook -look-body 7 -look-lat -22 -look-lon -98 -look-heights 2,5000`, `-harness rover-terrain -rt-body 7 -rt-lat -22 -rt-lon -98`, `-harness hub`, `-harness deploy-debug`; temp `-saves`, `-content-settings`.
