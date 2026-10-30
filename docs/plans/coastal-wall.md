# Coastal wall (plan 776)

**Fixes:** known-bugs "Terrain: a steep wall down to the beach near the home body's equator" (entry deleted).

## Problem

Owner report: near latitude -0.054, longitude 176.588 the ground drops to the beach as a steep wall while the mountain above is less steep.

## Cause (measured)

Not the install's data: the stored height map there climbs from the sea at a slope of 0.33 (18 degrees) east-west. The wall is this project's own procedural relief (`TerrainDetail`, plan 256, mean +240 m), faded in over only 150 m of map height above the shore (plan 709, `BodyElevationSampler.CoastReliefFadeMetres`). Where the map is steep, 150 m of height is about 500 m of ground, so the relief adds 240 m over that run: the drawn slope there was 1.26 (51 degrees), the mountain further up (relief fully in, gradient settled) less. Profile at the spot, east-west, drawn against map: shore at -1,300 m (both -3 m), 54 m against 27 m at -1,400 m, 287 m against 86 m at -1,600 m, 479 m against 144 m at -1,800 m.

The ice-shelf floor (plan 763) and the sea-level correction are not involved (the shelf weight is 0 there; the correction shifts map and drawing alike). Nothing in the install's modifier list is a coast blend we miss: the relief is not a decoded formula (docs/16), so there is no original to match, only a statistic to keep.

## Fix

`CoastReliefFadeMetres` 150 -> 600: the relief fades in over 600 m of height, which adds less than half the map's own slope at the shore. `TerrainDetail.Version` 3 so terrain caches rebuild.

## Check

`CoastalWallTests` (install-backed): steepest slope over 100 m steps along three lines through the reported spot, and the same along an east-west line through every coast point of a half-degree grid (604 of them; the bound is 1.7 x the map's slope + 0.1). Before: spot 1.26 against the map's 0.33, 132 of 604 coasts over the bound (worst 1.25 over, at -58.5, 59.5). After: spot 0.61, 1 of 604 over (by 0.01). A low-altitude harness picture of the spot is in the plan's report.
