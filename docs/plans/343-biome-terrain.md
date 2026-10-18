# 343-biome-terrain.md: biome-based terrain and a biome readout (Godot head)

**Status:** DONE (2026-10-18). Godot head and shared `data/`, `sim/` (the Unity head is frozen, ADR-017).

## Goal (owner)

The ground should follow the biome map: on the home planet grassland, highlands, mountains, deserts, tundra, ice caps, shores and water each look like themselves, on the large moon midlands, highlands, lowlands, crater regions and poles each look different, with smooth borders (no pixel edges), the plan 339 slope, height and crater layers kept, and the cost inside the Medium preset. The biome shows in the HUD coordinates row and in the tracking station info.

## What already existed (so what this plan did not do)

Plan 210 (docs/14 section 7.22) already had the reader (`BiomeMapAsset`, `BiomeCatalogue`: the 15 maps bound to their bodies by the PPtr in the body component, 145 attributes with name, colour and display key), the shared texel mapping (`EquirectMap.NearestTexel`: the biome map is sampled with exactly the elevation map's (u, v); the research recorded that the maps share the elevation pixel grid, row 0 = south, longitude offset 0, `Duna` +11 columns residual unexplained), `BiomeLookup.At...` and the HUD situation line ("Landed, Grasslands"); plan 334 added the tracking station's `Biome` info line. The research's absolute orientation oracle (waypoints, `biomewaypoints.py`) did not discriminate (7 of 12, flat histogram) and the saves have no splashed vessel (`biomeorient.py`), so this plan tests orientation another way (below).

## Change

**Shared data (`data/`)**

- `Scene/BiomeBlend.cs`, `BiomeCatalogue.LookupBlend(body, lat, lon)`: the biome at a point and its blend: the four texels around the point vote, weighted bilinearly (texel centres at half integers, longitude wraps, latitude clamps), each texel for its attribute, never interpolating colours (docs/14 section 7.22.3). Up to four `(attribute, weight)` entries, heaviest first, summing to 1; `Dominant` is the nearest texel, the same biome `Lookup` and the HUD give.
- `Geometry/BiomeSurfaceRules.cs`: the one table, chosen by biome name. The home body has exact entries (grassland, highlands, shores, mountains, deserts, badlands, tundra, ice caps, the two ice shelves, water neutral); every other body is matched by the words of the name (water words stay neutral; poles, glaciers and ice; dunes; ejecta; canyons and sinkholes; craters; peaks, ridges, mountains, slopes; shelf; highlands; lowlands, basins, flats, valleys; midlands), first match wins, an unknown name is neutral (the slope, height and body rules alone, so nothing changes where nobody wrote a rule). Per biome: target family shares (grass, rock, sand, snow), a strength, a soil colour (the home body's ground colour, a palette multiplier on other bodies), a tone, a crater multiplier and a slope-darkening multiplier. Poles are ice on the bodies that have ice there (ids 8, 12, 13, 17) and dust on the others. 54 rules (11 for the home body); 13 of the 145 stored names stay neutral (the seas, lakes, bays and shallows, which draw as water, and the home body's `Water`).
- `Scene/BiomeSurfaceImages.cs`: bakes a body's map into three RGBA8 images (soil colour and strength; family shares premultiplied by the strength; tone, crater and slope multipliers). The map is averaged down to at most 2048 wide (the 4096 maps: about 1.8 km a texel on the home body), then blurred with a separable Gaussian of 0.7 texels (longitude wraps, latitude clamps). Blurring the surface numbers is the same as blurring each biome's weight and never makes a colour that is no biome's. 8 MB per image.

**Godot head**

- `TerrainShader`: three bilinear biome textures sampled at the map's UV moved by a low-frequency noise (about a texel and a quarter), so a border meanders instead of following the image's grid and, with the blur, never shows a pixel edge. The family shares move toward the biome's by its strength (the slope rule's rock is kept, so cliffs stay rock on grassland); the soil colour replaces the grass and sand colour (home body) or tints the body's own palette (others); tone, crater and slope multipliers feed plan 339's `body_look` (crater strength, slope darkening, tone) and scale the home ground. The plan 339 macro noise, height tone, slope patches and crater rings are untouched; `biome_on` switches the whole dressing for before pictures. Three texture taps and one noise lookup per ground pixel, only inside the procedural-ground distance (150 km).
- `BodyNodes` bakes a body's images once per run when its terrain is first built (about 0.6 to 1.2 s on the main thread for a 2048 or 4096 map in a debug build, logged) and keeps them across the plan 345 free-and-rebuild of terrain. `BodyNodes.BiomeDressing` switches the dressing.
- HUD: a `BIOME` row under `ABOVE TERRAIN` in the orbit/thrust panel (`HudText.BiomeValue`: the localized biome name, "Launch Pad" and the other facilities as in plan 213, a dash over a body with no map), hidden with the coordinates by the same setting. The tracking station info keeps its `Biome` line (plan 334).

**Harness**

- `bodylook`: `-look-lat`, `-look-lon` (elevation-map degrees), `-look-sun` (elevation, from the east), `-look-biomes 0`, `-look-tag`. `-look-biomes 0` also works for any other scenario.
- `tour`: a `biome dressing off` switch, `-tour-ab-only <text>` (alternating on/off for the switches whose name holds the text, on the fresh hub), `-tour-quality <0|1|2>`.

## Tests

- `BiomeBlend343Tests` (Data, 7): texel centre is one biome; a border splits by distance (0.5/0.5, 0.75/0.25) and sums to 1; longitude wraps, latitude clamps; `Dominant` equals the catalogue's nearest-texel lookup over 4000 points; the table by name (home exact names, word rules, ice versus dust poles, case, neutral); the baked ramp has no step over 0.6 of the jump and is at least three texels wide, also over the wrap seam; a neutral map bakes uniform and a wide map averages down.
- `BiomeOrientation343Tests` (Sim, on the install, 4): **orientation**, the strongest check available: over 40,000 random points of the home body the biome `Water` is at or below 5 m in **18,833 of 18,833** points and the other biomes above 0 m in 18,347 of 21,167 (agreement 0.930); the same lookup a half turn of longitude away agrees 0.439. On the large moon the mean elevation of `Highlands` is 4,667 m (11,653 points) against 2,288 m for `Lowlands` (9,180), a gap of 2,379 m; a half turn away the gap is 109 m. All 15 maps: weights sum to 1 and `Dominant` equals `Lookup` at 3,000 points each; every one of the 145 names has a surface rule except the 13 neutral water names; the home images bake to 2048 x 1024 with strong land surfaces.
- `HudBiome343Tests` (Sim, 1).

## Measured

Pictures (scratchpad `a343/`, 1600 x 900, normal quality, `bodylook` with `-look-lat/-look-lon`; the `-on` folders are after, `-off` before): home body border of grassland and desert at lat 3.5, lon -107.139 (`home-desert-off`, `home-desert-on`, 1 km and 20 km: a green flat plain with patchy forest-green and white-capped hills becomes tan desert west of the border, green east, bare grey rock on the hills; a second pair at the coast, `home-border-on/off`); large moon highlands and midlands at lat -37.0, lon 136.41 (`moon-hl-off`, `moon-hl-on2`) and lowlands and midlands at lat -32.78, lon 30.23 (`moon-low-off`, `moon-low-on`): bright, craggy highlands against flatter midlands, dark smooth lowlands with few craters, the border a gradient several kilometres wide. HUD: `hud/out/harness-hud-layout.png` shows `BIOME Launch Pad`.

Cost (`tour` at 1920 x 1200, Medium preset, fresh hub, alternating biome dressing on and off four times, `perf-medium2`): frame 16.7 ms (60 fps, the cap, as plan 345 found Medium CPU-bound) with and without; GPU 7.19 ms on against 6.25 ms off (the four pair ratios 0.80, 0.81, 0.74 and 1.20 of on over off, mean about 0.89, other Godot processes on the GPU), so about +0.9 ms of GPU, +15 %, inside the 18.4 ms Medium frame plan 345 measured on a heavier saved hub. The bake is 0.6 to 1.2 s once per body per run.

Full `dotnet test Periapsis.sln` with the install: Data 1117 of 1117, Sim 3079 of 3079. Harness `hud-layout` passes. Harness `terrain` exits 1 with or without this change: the `before` picture's sharpness is 0 at 2 m and 50 m, so the sharpness gain is null there (the held gain needs a nonzero denominator); with `-look-biomes 0` the numbers are the same (gain null, null, 318), cracks 0, terraces held, so it is not from this plan. Not investigated here.

## Not done

- No per-biome scatter, water colour or sea-floor change; the biomes do not touch the sim.
- Tuned by eye on the home body and the large moon; other bodies get the word rules only and were not looked at.
- A 4096 map is averaged to 2048, so a one-texel biome (a thin shore) is a faint ramp, not a band.
- The bake runs on the main thread (a short hitch the first time a body's terrain is built).
- The `terrain` harness failure above.
