# Task 1558: a deep pass of a small moon has an encounter

Do not re-delegate. Work in the worktree only. Plan: `1558-missed-soi-encounter.md`.

1. `sim/Orbit/ForwardOrbitPath.cs`: crossing search between samples (`TryFindMissedCrossing`, `TryFindSoiEntry`), turning-spaced `TimesByTrueAnomaly`, resample of the arc up to the crossing.
2. `sim/World/World.cs`: `AdvanceRailsCore` cuts a long jump at the earliest sphere entry (`EarliestSoiEntry`).
3. `sim/Presentation/OrbitLines.cs`: `GhostSamplesPerSegment` 1024.
4. Tests `tests/Periapsis.Sim.Tests/SoiEncounterSearchTests.cs` (58 km above a 200 km moon, 45 degrees out of plane, 16/40/1024 samples and twelve start phases; a miss; the larger moon; a long clock jump is deflected; spacing at e 0.95), `ForwardOrbitPathTests` (two expectations that encoded the old spacing and the old count).
5. Run the quick tier and the tests above; `dotnet build godot/Periapsis.Godot.csproj`; no new warnings.
