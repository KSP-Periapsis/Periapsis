# 296-godot-terrain-cracks-map-labels.md — Terrain cracks and map label clutter in the Godot head

**Status:** DONE (2026-10-16).

## Goal

Two known bugs from plans 261 and 269: pixel-wide cracks where terrain chunks of different levels meet (hidden by a body sphere shrunk to
R - 5 km), and map labels that overlap each other with Ap and Pe in different units.

## Problem

- **Cracks.** Candidates were skirt depth against the level jump, T-junction mismatch, float precision in chunk placement. None of them: a chunk's
  skirt is already about one edge length deep (`TerrainChunkScheduler.SkirtDepthMetres`), and the quadtree is 2:1 balanced. The skirt wall of
  a chunk is a plane through the radial, so its normal is perpendicular to the radial, and `EmitTriangle`'s "wound away from the body" test
  (a dot with the radial) is zero up to rounding for it. The wind of each wall triangle in the shared index buffer was decided by noise:
  measured on a level-5 chunk, 74 of 256 wall triangles face away from the chunk and 182 face into it, on every face. Under back-face culling
  a wall that faces into its own chunk is invisible from the neighbour's side, which is the side a crack is seen from.
- **Labels.** `MapMarkers` placed every label to the right of its dot with no check against the others. The unit rule is one function
  (`HudText.FormatDistance`) for both markers, but it tested the threshold on the unrounded value, so 99,999.6 m read "100,000 m" next to
  "100.0 km".

## Solution

- `data/Geometry/TerrainChunk`: skirt wall triangles are wound by an explicit test (front face away from the chunk's centre, along the ground)
  in `EmitWallTriangle`; grid winding is unchanged. Shared by both heads (the index buffer is shared).
- `BodyNodes` hides the body sphere while terrain is drawn (as Unity does) instead of keeping it as R - 5 km backing.
- `HudText.FormatDistance` tests the rounded value against 100 km.
- `MapMarkers.Declutter`: labels settle in placement order (apsides, vessel, bodies, nodes); one that overlaps a settled label tries left of its
  dot, above, below, then rows down and up, first free spot wins. Godot only.
- Harness: `terrain` takes a crack probe (magenta background via `AtmosphereNodes.SetProbe`, no HUD) from the 20 km view and from a grazing
  view over the western hills; `map` records every label rectangle per shot and fails on any overlap.

## Verification

Crack pixels (magenta pixels below each column's first non-magenta pixel, backing sphere hidden): before 42 of 1,428,318 (20 km view) and
17 of 775,863 (ridge view); after 0 and 0. Label overlaps in the four `map` shots: before 1, 3, 0, 1; after 0 in all. Unit tests for the wall winding
(three chunks on all six faces) and for the unit rule.

## Risk / Trade-offs

Unity draws the same index buffer; walls now face outward there too, which can only close gaps (its terrain material is not looked at in the Editor:
no Unity run). Labels that find no free spot among 30 candidates keep the first (they can still overlap on a crowded screen).

## Future Enhancements

Dots are not avoided by labels, only labels by labels.

## Outcome

`dotnet test Periapsis.sln` once at the end: Data 998, Sim 2755, all pass (11 new: wall winding, unit rule). Plugins synced in the worktree. Godot `launch` altitude 3895.4963 m and vertical 264.8435 m/s at 30 s (plan 269 read 3895.4942 / 264.8431; physics is frame-timed, not looked into); `pad-idle` runs. Screenshots `terrain-high.png`, `terrain-ridge.png`, `map-transfer.png` viewed. Not run: Unity (no Editor run, offline compile not needed as no Unity C# changed; the shared index buffer changes Unity's terrain wall facing only), `navball`, a bigger-than-1600x900 resolution, other bodies' terrain.
