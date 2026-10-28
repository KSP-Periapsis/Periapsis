# 709 - Ocean over low land, and the camera under the sea

**Status:** DONE (2026-10-28).
**Fixes:** known-bugs entries "Terrain: the ocean shows through low desert ground as blue crosses and blobs" and "Flight camera: cannot go below the water surface" (deleted from the list).

## Cause
- Terrain. Plan 256's procedural relief (mean +240 m, signed ridged layer) was added to the elevation map everywhere, sea included. Measured on the home body (install, `BodyElevationSampler`, 0.01 degree grid around a map lake at lat -5.4, lon 68.25 in the elevation-map convention): a map sea 0.15 degrees wide was turned into land, and only where the noise dipped under the shore was water left, as a pond with an irregular land ring (the blue blobs). Near the shore the map's own ground sits at 0 to a few metres, where the signed relief and the water plane decide pixel by pixel which shows. The owner's coordinates (lat 1.405, lon -137.417) are not in the elevation-map convention at any longitude with low land there (the map there is 115 to 1,500 m); the cause was found from the data around the coast, not at that point.
- Camera. `CameraCollision` measured the camera's height over `SurfaceQuery.ContactRadius`, which floors the ground at sea level on the home body, so the camera was lifted to 1 m above the sea. Under the sea there was nothing drawn either: the water surface was back-face culled and no tint existed.

## Change
- `BodyElevationSampler.AddDetail`: the relief belongs to dry land. Map height at or under 0 m keeps its map height; the relief fades in over `CoastReliefFadeMetres` (150 m) above the shore; dry land is never taken under its own map height. `TerrainDetail.Version` 2 (terrain caches rebuild).
- `CameraCollision`: height over the drawn ground (`DrawnGroundRadius`), so only the terrain stops the camera; `HeightAboveSea` for the head.
- `UnderwaterView` (new, a child of the flight camera): below sea level a full-screen quad blends the water colour by each pixel's distance (visibility 40 m at the surface to 12 m at 120 m depth, darker with depth; sky and far world are the water's colour). `WaterShader` is now double sided; seen from below the surface is a lit ceiling in the water's colour.
- Tests: `TerrainDetailTests` (sea keeps its map height, land never under its map height, the shore fade), `OceanTerrain709Tests` (home body, 7.5 million map samples: land never under the sea, sea unchanged; the clearance rule leaves a camera under the sea alone).
- Pictures: `-harness bodylook -look-body 5 -look-lat -5.4 -look-lon 68.25` before (pond in a plain) and after (the lake), and under the sea (`-look-heights 6`, lat -5.3 lon 68.26).
