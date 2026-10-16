# 322 task - Plume width from the bell, length from thrust

Read `docs/plans/322-plume-shape.md` first. Branch `322-plume-shape`. Done in one pass, no delegation.

- [x] `ExhaustRules`: `LengthFromThrust`, `SpreadAt`, `EvaluateFromThrust`; bell rule without the 0.9 factor, 40 % sanity floor; hand-value tests
- [x] Godot `PlumeNodes`: width = bell exit (visible meshes, no shroud, nearest nozzle), length from thrust x throttle, fallback counted
- [x] Shader cell bulge 0.4 -> 0.08
- [x] Harness `plumes`: census of every stock engine at throttle 0.3 / 0.6 / 1.0, swivel close-up
- [x] `plumes`, `glow`, `launch`, `dotnet test` pass
