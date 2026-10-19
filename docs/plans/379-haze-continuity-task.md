# 379 task: smooth haze from ground to orbit, thinner haze

Read `docs/plans/379-haze-continuity.md`. Context: `sim/Presentation/AerialPerspectiveRules.cs`, `godot/Scripts/HazeShader.cs`, `godot/Scripts/GlobeShader.cs`, `godot/Scripts/AtmosphereNodes.cs`, `godot/Scripts/BodyNodes.cs`, `godot/Scripts/BodyLookCheck.cs`.

Measure: `-harness bodylook -look-body 5 -look-lat -0.097 -look-lon 164.557 -look-heights 10,2000,...,300000 -look-pitches atan(h / 40 km)` (`PERIAPSIS_HUD=off`, temp `-saves`, `-content-settings`, `-game-settings`); terrain against globe at one pose with `PERIAPSIS_FORCE_GLOBE=1`.
Tests: `dotnet test tests/Periapsis.Sim.Tests --filter AerialPerspectiveRules`; build `sim/` for net8.0 and netstandard2.1, and `godot/`.
