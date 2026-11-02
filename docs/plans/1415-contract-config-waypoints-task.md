# Task 1415: Contract Configurator waypoints

Done: branch `1415-cc-waypoints` from `origin/main`; `ConfigWaypoints.cs`; `VisitWaypoint` rule; row place for the map; `CityLocation` hook and `includeFacilities`; `SCANsatLocationCoverage` with `pqsCity`; registry flags; tests `ConfigContractWaypointTests` (5), an install-tier check in `ConfigContractCorpusTests` (pqsCity names and longitude convention), existing config tests updated (the "no body yet" examples now use `ReachSpecificOrbit`).

Run:
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (quick tier).
- Corpus: `PERIAPSIS_KSP_INSTALL=<modded copy> dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~ConfigContract" --logger "console;verbosity=detailed"` (69 of 105 playable).
- `dotnet build godot/Periapsis.Godot.csproj` (0 warnings).

Not done: see the plan, section 4.
