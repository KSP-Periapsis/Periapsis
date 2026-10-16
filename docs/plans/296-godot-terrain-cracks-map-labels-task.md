# 296 task — Terrain cracks and map labels

Read `docs/plans/296-godot-terrain-cracks-map-labels.md`, `AGENTS.md`, plans 261 and 269 Outcomes. Branch `296-godot-terrain-cracks-map-labels`.

## Blocks

1. Crack probe in the `terrain` scenario; baseline numbers; find the cause with evidence (wall winding probe test).
2. Fix the wall winding in `data/Geometry/TerrainChunk`; remove the backing sphere; probe again.
3. `HudText.FormatDistance` rounding; `MapMarkers.Declutter`; `map` overlap check; before/after.
4. Full `dotnet test Periapsis.sln` once; sync plugins; docs, known-bugs.

## Acceptance criteria

- [x] Cause shown by measurement (74 of 256 wall triangles face outward)
- [x] Crack pixels 42 -> 0 and 17 -> 0 with the backing sphere gone; screenshots viewed
- [x] `map` reports 0 label overlaps in all four shots (before 1, 3, 0, 1); Ap and Pe share one unit rule (tests)
- [x] known-bugs entries removed; plan 261 note; README
