# 1428-small-body-terrain: ground of the four other bodies without a height map follows their biomes (shared `data/`)

**Status:** DONE (2026-11-03). Branch `1428-small-body-terrain`. Follows plans 1419 and 1419b.

## Request

Give the four bodies that have only procedural noise (docs/14 section 7.23, ids 4, 9, 15, 16) topography that matches their public descriptions (label `[P]` wiki), using the biome map for where, as plan 1419 did for the small moon. Owner rule: no decompiled source; this is a stand-in that "works", not a decode.

## Own design

`data/Scene/SmallBodyTopography.cs`, applied through `BodyElevationSampler.SetProceduralShaper` (registered by `BodyElevationCatalog.RegisterSmallBodyTopographies`; the biome weight rasters and the low-pass noise raster are built on the first height query of a body, not at start-up). A group's height is `Base + Amp * tanh(Sharp * (lowPass - NoiseMean) / NoiseRange) + Residual * (noise - lowPass)`, blended by the group's blurred biome weight (`BodyElevationCatalog.BlurredWeight`, radius 4, six passes) and clamped to the body's limits. `Sharp` above 1 makes two levels with cliffs between; a small `Residual` gives smooth ground. `PERIAPSIS_TOPO=old` draws the ground without it (also for plan 1419).

| Id | Public description used | Groups (base / amp / residual, m) |
|---|---|---|
| 4 (veiled world's captured moon, 13 km) | very uneven; steep slopes and smooth areas | lowlands 3,000 / 600 / 0.10 (smooth), midlands 3,800 / 1,000 / 0.40, highlands 4,700 / 1,500 / 0.90 (rough) |
| 9 (rust world's moon, 130 km) | very rocky, no craters; highest point 12.75 km above the lowest; valley bottoms flattest | lowlands (also polar) 1,950 / 1,800 / 0.04, midlands 6,200, ridges 9,800, ranges 10,300, south pole 4,800; limits 300 to 13,050 m |
| 15 (tumbling moon, 65 km) | mostly mountains, few flats; huge northern impact crater west of the prime meridian (about 1/6 of the surface); highest point 21,758 m at 64.57 N 23.87 W | peaks 16,500, ridges 14,500, slopes 11,500, poles 10,500, valley 7,500; crater: cap of radius 48.2 degrees (a sixth of the sphere) centred 25 N 70 W, floor about 6,800 m, rim raised 3,200 m; one summit bump, every other height capped 400 m below it |
| 16 (polar moon, 44 km) | wrinkled, spiky peaks, cliffs up to 4 km, circular ranges forming bowl valleys; a low orbit meets terrain; less irregular than the tumbling moon | `Sharp` 2.4 (cliffs between bowl floors near 1,300 m and ranges near 3,500 m), lowlands 1,300 / 600 / 0.45, midlands 2,400, highlands 3,500 / 1,100 / 0.90, poles 2,200; limits 700 to 4,600 m |

Labels: the heights of each group, the datum of body 9's lowest point (`[H]`, only the span is public), and the crater's centre and radius (`[H]`; the wiki gives hemisphere, side and area) are the project's choices. The highest point of body 15 is the public value at the public place. No reference map exists for bodies 15 and 16; the community maps of bodies 4 and 9 were looked at but not registered numerically (low resolution; validation only, never committed).

## Outcome (0.5 degree grid, `SmallBodyTopographyTests`; slope from heights 0.1 degree apart, latitudes -80..80)

| Body | range m (before) | range m (after) | height p10/p50/p90 after | slope p50/p90/p99 deg, before | after |
|---|---|---|---|---|---|
| 4 | 1,787 to 5,337 | 2,577 to 5,959 | 3,052 / 3,683 / 4,638 | 8.9 / 16.3 / 21.7 | 9.4 / 26.3 / 44.1 |
| 9 | 2,565 to 11,441 | 300 to 13,050 (span 12,750) | 3,646 / 6,827 / 11,596 | 3.5 / 6.3 / 8.9 | 6.7 / 15.6 / 23.8 |
| 15 | 6,473 to 20,192 | 5,267 to 21,633 grid, 21,758 at the summit | 7,849 / 12,585 / 18,557 | 8.0 / 14.6 / 20.4 | 11.9 / 32.6 / 61.8 |
| 16 | 860 to 4,086 | 709 to 4,600 | 1,219 / 2,375 / 3,722 | 7.3 / 13.3 / 18.7 | 10.8 / 26.5 / 41.0 |

Per-biome means keep the order lowlands < midlands < highlands (body 4, 16), valley < slopes < peaks (15), lowlands < midlands < central range (9). Pol's p90 and p99 slopes are below those of body 15 ("less irregular"). The mesh height bound of every body covers the new maximum.
Pictures (`-harness bodylook -look-body <id> -look-sun 80`, `PERIAPSIS_HUD=off`, not committed): body 4 at lat -40 lon 70, body 9 at -36.75 -57.25, body 15 at the summit, body 16 at 6.75 77.75, each near and from far. The ground of these bodies is one flat colour in the harness, so the relief shows mostly in the limb.
Limits: not matched to individual features of the community maps; Pol's circular ranges come from the noise and the soft limit, not placed rings.
