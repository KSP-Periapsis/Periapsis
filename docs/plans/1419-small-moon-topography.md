# 1419-small-moon-topography: the small moon's height follows its biomes (shared `data/`)

**Status:** DONE (2026-11-02). Branch `1419-small-moon-topography`. Follows plan 1411.

## Request

Make the small moon's (body 7) topography match the public description (label `[P]` wiki): flats almost perfectly level at the datum; plateaus about 5 km high with flat tops and steep sides, the highest over 5.7 km, one near the north pole; lowlands < midlands < highlands, slopes between; typical ground away from flats and plateaus 2,000 to 2,500 m. Owner: this is not a decode of the original's terrain code, "we just need to find something that works".

## Own design (not derived from the original's code)

`data/Scene/SmallMoonTopography.cs`, applied by `BodyElevationSampler.SetProceduralShaper` (between the project's noise and the 1411 flats level):

- Biome names to groups in one place (`GroupOf`): lowland, midland, highland, slope, pole; "flats" stays with 1411's level.
- Weights: each group's biome-map weight on a 0.5 degree raster, blurred (box 3, three passes) as in 1411 (`BodyElevationCatalog.BlurredWeight`, shared), so a biome edge is a slope.
- Height per group = group base + a soft-limited detail of the noise (`0.5 * 2000 * tanh((noise - 1200) / 2000)`): lowlands 1,500, midlands 2,200, slopes 2,500, poles 1,800, highlands 2,800.
- Plateaus: where the noise passes a start height (highlands 700 m, midlands 2,300 m, 300 m ramp) the height goes to a flat top at 5,000 m (rising 0.25 per metre of noise above 2,000 m, capped at 5,800 m); the ramp over a short noise range is the steep side.
- One north-pole mesa: a disc, radius 5 degrees centred lat 85 lon 0, flat top 5,000 m, 1 degree edge.
- `PERIAPSIS_TOPO=old` draws the ground without it. Terrain cache fingerprint carries the tag `small-moon-topography-1419-v2` and the mesh height bound includes the 5,800 m cap.

## Community map check (validation only; the image is not in the repo)

The owner's community topography map (equirectangular, rainbow) was read from a local path by `SmallMoonTopographyTests.Correlation_with_the_community_map` (env `PERIAPSIS_TOPO_RGB`, a raw RGB dump; skipped without it).
- Registration: the best alignment of the map's dark blobs with our biome map's flats is longitude shifted +90 degrees and mirrored in longitude (image lon = 90 - our lon), latitude not mirrored: overlap (IoU) 0.868; all other of 96 variants at most 0.175 (0 or 180 degrees without mirror 0.056 and 0.137).
- The biome map's Highlands coincide with the map's red masses (84 % of Highlands points high), Midlands partly (29 %), Lowlands 0 %, Slopes 7 %, Poles 0 %. So shaping by biome is largely enough; the map's highs inside Midlands are why Midlands get a plateau threshold too.
- Rank correlation (our height against hue-to-height rank, 2 degree grid): before (noise) -0.09, after 0.48.
- Of the map's red/white points 23 % reach above 4,500 m in ours; of our points above 4,500 m 38 % are red/white in the map. The remainder cannot be matched from biomes alone; the image may only be a validation target (it cannot ship).

## Numbers (0.5 degree grid, `SmallMoonTopographyTests`)

See the Outcome section below.

### Outcome (0.5 degree grid, 259,200 points; before = the noise alone, after = the sampler)

| Biome | before mean (max) m | after mean (min / max) m | level (0.5 m) | above 4,500 m |
|---|---|---|---|---|
| Highlands | 1,142 (5,054) | 3,624 (1,872 / 5,763) | 0 | 43 % |
| Midlands | 1,094 (5,590) | 2,446 (1,153 / 5,800) | 0 | 13 % |
| Lowlands | 1,369 (5,731) | 1,553 (251 / 4,531) | 0 | 0 |
| Slopes | 1,448 (5,529) | 2,264 (1,108 / 5,385) | 0 | 3 % |
| Poles | 1,560 (3,600) | 2,463 (1,137 / 5,012) | 0 | 15 % (the pole mesa disc; the grid is dense at the poles) |
| Greater Flats | 2,386 (5,630) | 113 (0 / 1,612) | 58 % | 0 |
| Great Flats | 802 (3,564) | 77 (0 / 1,223) | 57 % | 0 |
| Lesser Flats | 943 (5,452) | 88 (0 / 2,034) | 54 % | 0 |
| Flats | 584 (5,712) | 230 (0 / 2,094) | 27 % | 0 |

Global maximum 5,800 m (was 5,731 m); level share of the whole surface 2.6 %, above 4,500 m 7.8 %. Midlands (typical touchdown) mean 2,446 m. `SmallMoonFlatsTests` level threshold lowered from 0.6 to 0.55 (the flats' edge now blends toward higher hills).
Pictures (`-harness bodylook -look-body 7 -look-sun 80 -look-heights 400`, before with `PERIAPSIS_FLATS=old PERIAPSIS_TOPO=old`): flats lat -30 lon 66; highland mesa lat -51 lon -33.5 (5,381 m); midland lat -53 lon -56.5 (2,300 m).
Limits: the mesas' positions follow the biome map and the noise, not the community map's individual plateaus; the narrow Flats biome stays partly rough.

## Follow-up 1419b: smoother ground (owner, 2026-11-02: "needs a little more smoothing")

- The shaping now reads the noise through a low-pass raster (0.25 degree, about 260 m cells, box of 3 three times, `BodyElevationCatalog.LowPassNoise`) and adds back only 0.15 of what the noise has finer (`SmallMoonTopography.ResidualScale`); the group weights are blurred wider (radius 4 cells, six passes, about 3 km sigma, was one cell and three passes); the plateau ramp is 700 noise-metres (was 300); plateau starts 400 m (Highlands) and 1,900 m (Midlands); Lowlands base 1,300 m (was 1,500, it also lifts the community-map correlation). Heights are capped at 5,800 m. Flats unchanged (0 m). Fingerprint tag `small-moon-topography-1419-v3`.
- Slope (degrees, 0.1 degree = about 105 m apart, points 0.5 degree apart, latitudes -80..80), p50 / p90 / p99, before then after:

| Group | before | after |
|---|---|---|
| Lowlands | 5.4 / 18.3 / 53.0 | 4.8 / 14.6 / 43.9 |
| Midlands | 6.5 / 27.1 / 74.1 | 5.8 / 21.9 / 61.9 |
| Highlands | 6.3 / 44.3 / 66.1 (v1 shaping) | 6.0 / 29.9 / 51.4 |
| Slopes | 13.2 / 31.3 / 56.5 | 6.1 / 17.4 / 52.0 |
| Poles | 6.8 / 16.8 / 65.2 | 4.6 / 16.6 / 39.5 |
| Flats biomes | 0.1 / 38.6 / 57.5 | 0.1 / 39.2 / 58.1 (unchanged: the steep part is the edge of the narrow flats) |

(The before column is the 1419 shaping as merged, measured by `Slope_distribution_per_group` before the change; the ground without the shaping was not measured per group.)
- Per-biome means after: Highlands 3,402, Midlands 2,356, Lowlands 1,474, Slopes 1,906, Poles 2,493, Greater Flats 113 or less; global maximum 5,744 m; level share 2.6 %. Community-map correlation (2 degree grid): Pearson 0.510, Spearman 0.527 (was 0.478 / 0.483); the test asserts rank correlation at least 0.48.
