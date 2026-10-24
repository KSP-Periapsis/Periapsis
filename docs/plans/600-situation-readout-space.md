# 600 - The HUD situation line reads the science situation

**Request (owner, 2026-10-24):** the flight HUD line should say "In space high over <body>" / "In space low over ..." and "Flying low/high over ...", the way science classifies situations.

## Plan
- `FlightHudSnapshot` gains `ScienceSituationNow` (from `DemoFreePlaySession.CurrentScienceSituation()`, plan 404's classifier with its hysteresis) and `BodyName`.
- `HudText.SituationLine(in FlightHudSnapshot)`: Landed/Splashed + biome; Flying low/high over biome; In space low over biome (body when none); In space high over body (science files no biome there). With no body table it falls back to the plan 210 line.
- The Godot readout (`FlightReadouts`) calls the new overload. Unity is frozen; its call sites keep the old overload.

## Tests
`HudTextTests`: home body (70 km atmosphere, 18 km flying, 250 km space) at 5, 30, 100, 400 km, and an airless moon (60 km space) at 10 and 80 km; ground cases; fallback.

## Outcome
Sim tests pass (HudTextTests and Splash411Tests, 24 of 24). Sim builds for netstandard2.1, godot builds. No Godot harness launch was made; the line is checked by numbers in the unit tests.
