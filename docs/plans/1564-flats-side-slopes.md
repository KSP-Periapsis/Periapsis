# 1564-flats-side-slopes.md: the sides of the small moon's flats vary in steepness (shared `data/`)

**Status:** DONE (2026-11-08). Branch `1564-flats-side-slopes`. Shared `data/Scene`; no head code changed.
**Fixes:** known-bugs entry "The flats on the home body's minor moon have sides of one uniform slope" (deleted from `known-bugs.md`).

## Problem (owner, 2026-11-07)

The sides of the flats on the home body's small moon (id 7) are the same angle everywhere. Most should be less steep and some steeper, as in the original.

## Diagnosis

The flat is a biome (plan 1411: `BodyElevationCatalog.RegisterSmallMoonFlats`): the biome weight of the "flats" biomes, blurred on a 0.5 degree raster (box of 3 cells, three passes, then the sampler's smoothstep), blends the height to the datum. One blur width everywhere means one ramp width (about 4 km) everywhere, so the slope is the neighbouring ground's height over that one width. Plan 349's easing of the noise term's own floor is not the cause (the biome level is applied after it).

What the install holds: `docs/14` 7.23.4 gives the planet term's four altitude bands (a 0.001-wide lowest band = a level floor; no side profile) and the biome map says where the flats are, nothing about their sides. There is no stored slope data to take. The one varying quantity the stored term has is its own ruggedness field (stored seed, frequency 10, persistence 0.4); it is used to vary the ramp width (`[H]`: that the original's sides vary with it, and the mapping).

## Change

- `data/Scene/FlatsEdgeProfile.cs` (new): a signed distance field (chamfer, real metres per cell, on the 0.5 degree raster, border midway between an inside and an outside cell) of the flats mask, so a ramp's width no longer depends on the flat's size; `WidthMetres(ruggedness)` (9 km up to ruggedness 0.40, plan 1411's 4.5 km at 0.55, 2 km from 0.70; eased in log width); `Weight(distance, width)` (foot 0.8 widths outside the border, top 0.2 inside: the floor keeps the biome's full extent, the slope lies mostly outside).
- `PlanetNoiseTerm.RuggednessUnit` exposes the stored ruggedness field. `BodyElevationCatalog.RegisterSmallMoonFlats` builds the weight from the two. The terrain cache tag is `FlatsEdgeProfile.Tag` (`surface-level-1564-v2`) so caches rebuild.
- Rejected on the way: blurring the weight to three widths and mixing them. A blur wide enough for a gentle side never reaches 1 inside a flat a few kilometres across (Great Flats level share fell to 0.43 from a 0.55 floor), and the remap that fixes that narrows the ramp again (median only 19.6 to 17.4 degrees).

## Measured (`SmallMoonFlatsTests`, the install, the sampler)

Slope of each side: from every level coarse cell touching higher ground, 8 compass rays of 50 m steps; a ray that leaves the floor and reaches 800 m of rise within 10 km gives atan(800 / run from its last floor point).

| | before | after |
|---|---|---|
| rays | 8,303 | 7,112 |
| p05 / p25 / p50 / p75 / p90 / p95 (degrees) | 7.7 / 14.7 / 19.6 / 24.0 / 25.9 / 27.3 | 5.7 / 8.2 / 12.4 / 19.6 / 26.6 / 30.7 |
| max (degrees) | 32.6 | 45.0 |
| share over 30 degrees | 0.006 | 0.052 |
| share under 10 degrees | 0.108 | 0.367 |

The edge zone (every point within 3 km of a level cell, 105 m slope): median 14.1 to 10.5 degrees, share over 30 degrees 0.236 to 0.133 (that zone also holds the mesa sides of the topography, plan 1419, which this plan does not touch). Ramp widths at the 5/25/50/75/95th percentile of ruggedness: 9.0 / 9.0 / 5.4 / 3.5 / 2.0 km. Levels held: Great Flats 0.70 level (was at least 0.55 asserted), Greater Flats 0.69, Lesser Flats 0.61, Flats 0.39.

Tests: `SmallMoonFlatsTests.Flats_edge_sides_have_a_range_of_slopes` (asserts median under 15, p25 to p75 spread over 8, over 2 % above 30 degrees, over 25 % under 10 degrees), `FlatsEdgeProfileTests` (width monotone, weight ends, the distance field against a disc), the existing `Flats_biomes_are_level_in_the_sampler`, `ProceduralFlats349Tests`, `SmallMoonTopographyTests`, `TerrainGroundBake501Tests` pass.

## Picture

`bodylook` at lat 9.25, lon -97.75 (elevation-map degrees, a median side), sun 80 degrees, normal quality, 7 km up, pitch 22, looking south-west: `<scratchpad>/1564/look-7-flats1564-7000m.png`.

## Not done

- The widths and the ruggedness mapping are `[H]`; the original's sides were not measured. The owner judges the picture and the shares.
- The mask is the biome weight lightly blurred (one pass), so a flat narrower than about 1 km has no floor of its own.

## Follow-up, plan 1592 (2026-11-09)

The owner saw a checkerboard of light and shade on the flats' sloped edges. Cause: the chamfer signed distance of a raster mask follows the mask's staircase of whole 0.5 degree cells, so the field's gradient length swung from cell to cell (0.46 off 1 on a disc; the height's second difference per 25 m step reached 0.60 around the flat at lat 9.25 lon -97.75). Fix: four 3x3 box blurs of the distance field (`FlatsEdgeProfile.BlurPasses`); cache tag `surface-level-1592-v3`. After: gradient within 0.25 of 1, second difference 0.106; slope shares unchanged within noise (median 11.7 deg, over 30 deg 0.058, under 10 deg 0.40). The blur flattens the tip of the distance cone deep inside a flat (no effect on the ramp, which lies within 1.8 km of the border). Tests: `FlatsEdgeProfileTests` (no steps, gradient does not swing), `SmallMoonFlatsTests.Flats_edge_height_is_continuous_across_the_raster_cells`. Pictures: `<scratchpad>/1592/look-7-before-*.png`, `look-7-after-*.png`.
