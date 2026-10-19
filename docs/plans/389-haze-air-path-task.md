# 389 task: haze from the air along the view ray

Read `docs/plans/389-haze-air-path.md`. Context: `sim/Presentation/AerialPerspectiveRules.cs`, `godot/Scripts/HazeShader.cs`, `GlobeShader.cs`, `TerrainShader.cs`, `WaterShader.cs`, `AtmosphereNodes.cs`.

Measure: `-harness bodylook -look-body 5 -look-lat -0.097 -look-lon 164.557 -look-heights ... -look-pitches ...` (`PERIAPSIS_HUD=off`, temp `-saves`, `-content-settings`, `-game-settings`). Rebuild `godot/` before every run: the harness does not compile.
Tests: `dotnet test tests/Periapsis.Sim.Tests --filter AerialPerspectiveRules`; build `sim/` for net8.0 and netstandard2.1, and `godot/`.
