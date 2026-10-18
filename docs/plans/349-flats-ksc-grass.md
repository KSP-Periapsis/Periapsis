# 349-flats-ksc-grass.md: level small-moon flats, grass at the space centre, quieter shader craters, an aligned globe colour map, debug from the pause menu (Godot head, shared `data/`)

**Status:** DONE (2026-10-18). Branch `349-flats-ksc-grass`. Godot head and shared `data/` (the Unity head is frozen, ADR-017).

## Goal (owner, five items)

1. The small moon's (id 7) flats must be truly flat, with a short smooth transition into the slopes.
2. The space centre sat on sand; it is grassland.
3. Opening the debug window from the Esc pause menu closes the menu and unpauses.
4. Plan 339's shader craters looked like a disease (dense, evenly spread, bright rings): far fewer, many small and very few large, subtle, faded out by distance.
5. The home planet's colour map did not line up with the terrain (coasts) on the far globe in map view.

## Findings and changes

**1. Flats (`data/Scene/ProceduralBodyTerrain.cs`, `PlanetNoiseTerm`).** The term already returned exactly 0 where the broad field is under its floor fraction, but the rise out of the floor was `above^1.5` with no ease-in: a floor's edge crept up over tens of kilometres, so a "flat" near an edge showed relief (point 20 N, -120: 1.8 m over a 300 m disc, 52 m over a 1 km disc). Now the stored lowest band (altitude range [0, 0.001] of the amplitude, `docs/14` 7.23.4) is the clamp (`FloorBandFraction`: ground that would rise under 5 m is the datum), and the rise is eased in over `SlopeEaseWidth` (0.12 of the broad field's rise, smoothstep), so a flat meets its slopes within about 2 km. `Version` 2 rebuilds terrain caches. `[H]` constants (the shape is this project's; only the band width is stored).
Measured (`ProceduralFlats349Tests`, the stored values of id 7, 1-degree grid, 61,560 points): 12,460 points (20 %) are on the level floor; the deviation over a 300 m disc round them has median 0.0000 m and 90th percentile 0.0000 m (largest 101 m, at a floor's very edge); at the 20 N, -120 point: 0.0000 m over 300 m (was 1.81 m) and 11.6 m over 1 km (was 52.0 m). The widest flats are level out to 12 km from their centre (e.g. -22, -98). No cliff at the foot: the largest change over 100 m where either end is under 30 m is 35.8 m (a 20 degree slope); the top is unchanged (5,729 m). Mesh and collision: `rover-terrain -rt-body 7 -rt-lat -22 -rt-lon -98` (the sim's contact radius against a ray through the uploaded triangles, 5,250 driving points): 0 misses, gap median 0.0000 m, 95th 0.0001 m, largest 0.0002 m, held.

**2. Grass at the space centre (`BiomeSurfaceRules.SpaceCentreGrass`, `BiomeSurfaceImages.Bake(..., overrides)`).** The stored biome map calls the whole peninsula "Shores" (100 % within 1.5 km of the pad, 74 % within 6 km with 21 % sea; `SpaceCentreBiomes349Tests`), and plan 343's table dresses Shores as sand (0.85 sand). A site override: within 4 km of the pad (elevation-map longitude 90 degrees minus the geodetic -74.557674), Shores texels take Grasslands' surface, easing back to Shores by 9 km. The sea and every beach beyond the disc are untouched (100,195 sand texels further than 15 km out, 0 differ from the plain bake). Pad texel: grass 0.13 to 0.81, sand 0.76 to 0.00. The overrides live in the shared rules (`OverridesFor`); the Godot bake passes them.

**3. Debug from the pause menu (`Boot.Hub.cs`, `OpenDebugFromPause`).** Closes the menu first (the session unpauses; in the hub the hub's input comes back) and then opens the window. Settings from the menu is unchanged (the menu stays behind the settings window). `deploy-debug` checks both (`pauseSettings349`, `pauseDebug349`: menu closed, debug open, not paused); it passes.

**4. Shader craters (`TerrainShadingRules`, `TerrainShader.cs`).** Occupancy per lattice 0.03 / 0.07 / 0.12 / 0.18 for the 6 km / 1.5 km / 400 m / 100 m cells (was 0.55 on all four); radius `mix(0.06, 0.25, size^3)` (many small, very few large); floor -0.10, rim 0.10 with a broad profile, halo 0.03 (were -0.20, 0.30, 0.10), all times `CraterStrengthScale` 0.6; faded out between 3 and 30 m per pixel (`CraterFadeStartFootprint`, `CraterFadeEndFootprint`) so that from the map view or orbit the body's own colour map (which has its real craters) dominates.

**5. Globe colour map (`BodyNodes.Create`).** `BodyLookCheck.GlobeAlignment` (new, in every `bodylook` report as `globeAlignment`) scores the colour map's sea and land (blue-dominant pixels) against the elevation sampler's sea level at every vertex of the drawn sphere (6,450 vertices within 70 degrees of the equator), for 16 readings of the picture (u as drawn or mirrored, v as drawn or flipped, u moved 0, a quarter, a half, three quarters of a turn), UVs taken straight from the engine's sphere mesh. The engine's sphere runs u from -Z toward +X with v = 0 at the north pole; the map is laid out like the elevation map (`EquirectMap`: u = elevation longitude / 2 pi, first stored row south). Before: the sphere as drawn 0.3995 (worse than chance; the best of the 16 readings was only 0.597, so it was a combination, not one flip). After the transform `u' = 0.5 - u`, `v' = 1 - v` (material `Uv1Scale (-1, -1, 1)`, `Uv1Offset (0.5, 1, 0)`): 0.985, equal to the terrain chunks' own mapping (0.985, the control). The biome images use the sampler's (u, v) and were already aligned (plan 343's oracle); nothing there changed. The rotation phase is not the cause: the sphere sits under the same spin root as the terrain.

## Pictures (scratchpad `s349/`)

`before-flat`, `after-flat` (id 7 at -22, -98: 2 m and 5 km); `before-minmus`, `after-minmus` (20, -120); `before-moon`, `after-moon` (large moon: 1 km, 20 km, 900 km); `before-home`, `after-home` (the home globe at 700 km at the space centre's coast, 5 km); `hub-before`, `hub-after` (`hub-overview.png`, `hub-pad-flight.png`).

## Not done and honest limits

- The sea and land mask is a colour rule, so the agreement ceiling is 0.985, not 1.
- The large moon has no sea, so its colour map cannot be scored the same way; it shares the sphere's UV transform with every body.
- Site override sizes (4 km, 9 km) are by eye; the map's texel is 1.8 km.
