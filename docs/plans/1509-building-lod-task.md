# Task 1509: building LOD

Done: `godot/Scripts/MeshLod.cs`, `FacilityTreeBuild` option `generateLods`, `SpaceCentreNodes` sets it, tour row `buildingLod`. Env: `PERIAPSIS_BUILDING_LOD=1` (on), `PERIAPSIS_MESH_LOD_THRESHOLD=<px>`.
Verify: `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), quick tier, `-harness tour -tour-ab-only zzzz -tour-shadow-distance 5000` with and without `PERIAPSIS_BUILDING_LOD=1`.
