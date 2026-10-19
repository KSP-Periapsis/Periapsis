# 372 task: relief shading on planets from orbit

Read `docs/plans/372-orbit-relief.md`. Context: `data/Geometry/ReliefMapRules.cs`, `godot/Scripts/GlobeShader.cs`, `godot/Scripts/ReliefLibrary.cs`, `godot/Scripts/BodyNodes.cs`, `godot/Scripts/TerrainShader.cs`, `godot/Scripts/BodyLookCheck.cs`, `godot/Scripts/Map/MapView.cs`.

Run (temp `-saves`, `-content-settings`, `-game-settings`; `PERIAPSIS_HUD=off`, one launch at a time):
- `-harness bodylook -look-body 6 -look-lat 10 -look-lon 100 -look-sun 10 -look-heights 100000,500000 -look-pitches 90,90` (Mun, low sun), `-look-body 7` (Minmus), `-look-body 5 -look-lat 27.33 -look-lon 238.45 -look-sun 12 -look-heights 200000,500000 -look-pitches 90,90` (home planet range), `-look-body 5 -look-lat -0.097 -look-lon 164.557 -look-sun 15 -look-heading 270 -look-heights 100000 -look-pitches 50` (terrain at 100 km).
- Each with `PERIAPSIS_RELIEF=off` for the before picture; `PERIAPSIS_LOOK_AB=1` for the GPU A/B; `-harness map -site orbit` (`PERIAPSIS_MAP_PERF=1`) and `-harness hub` for the map and the unchanged hub.
- Tests: `dotnet test tests/Periapsis.Data.Tests --filter ReliefMapRules372Tests`; build `sim/` and `data/` for netstandard2.1 and `godot/` before pushing.
