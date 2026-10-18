# 351 task: shoreline sand, no visible ground tiling, distance haze

Read `docs/plans/351-beach-tiling-haze.md`. Context: `data/Geometry/TerrainShadingRules.cs`, `godot/Scripts/TerrainShader.cs`, `godot/Scripts/WaterShader.cs`, `godot/Scripts/HazeShader.cs`, `godot/Scripts/AtmosphereNodes.cs`, `sim/Presentation/AerialPerspectiveRules.cs`, `sim/Presentation/AtmosphereRules.cs`, `godot/Scripts/BodyLookCheck.cs`.

Run: `-harness bodylook -look-body 5 -look-lat -0.097 -look-lon 164.557 -look-heights 30,2000,10000,40000 -look-pitches 0,3,8,12` (`PERIAPSIS_HUD=off`), `-harness hub`, `-harness tour -tour-ab-only haze`; temp `-saves`, `-content-settings`, `-game-settings`.
