# 382-moon-orbit-visibility-task.md

Read `docs/plans/382-moon-orbit-visibility.md`. Done in one session.

| Part | Files | Check |
|---|---|---|
| Orbit strength rule, pick rule | `sim/Presentation/OrbitLines.cs` | `OrbitLines269Tests` |
| Map and station: query fields, picking, labels, line alpha | `godot/Scripts/Map/MapView.cs`, `MapView.Station.cs`, `OrbitLineNodes.cs` | `-harness map` (`orbits*` shots), `tracking` |
| Starfield | `godot/Scripts/AtmosphereShaders.cs`, `AtmosphereNodes.cs` | `-harness atmosphere` |
| Harness phase | `godot/Scripts/Map/MapCheck.cs`, `MapCheck.Orbits.cs` | `-harness map` |
