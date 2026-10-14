# 238-terrain-height-scale-fit.md — Terrain heights fitted to the reference grid

**Status:** IMPLEMENTED, uncommitted (2026-10-14)
**Branch:** `238-terrain-scale-and-body-lift-data`
**Fixes:** known-bugs "Terrain elevation scale is short by roughly 2×" (entry deleted).

## Goal

The home body's terrain heights match the reference at regular grid points: mountains reach their real heights, and
the sea floor its real depth.

## Data

`docs/observations/OBS-2026-10-14-terrain-grid-and-body-lift-reconstruction.md`, with data in
`data/OBS-2026-10-14-terrain-grid.csv` and `-mods.csv`. `[P]`: measured in the reconstruction.
- 2,121 points: a 5° grid (lat −60…60) and the 0° meridian (lat −80…80, 0.5° steps).
- Columns: `altitude_m` (total), `heightmap_m` (elevation-map layer), `detail_m` (all other layers; their sum
  reproduces the altitude to 0.000 m).
- The map layer ranges from −1,461 to +2,953 m. Procedural detail adds up to +1,925 m and grows where the map is high.

## Solution

1. **Map scale.** Fit `heightmap_m = A × texel/255 + B` against our own sampling of the elevation map at the same
   coordinates (`BodyElevationSampler`; the same filtering the renderer uses). Report A, B, R² and the residual
   distribution. If the fit is poor (R² < 0.99), check the sampling convention first: longitude origin, direction,
   latitude flip, texel centres, bicubic against bilinear. Report what fixed it. Replace the placeholder A, B
   (`docs/00-project-plan.md` §4.1) with the fitted values. `[P]`, with the provenance line.
2. **Detail.** Approximate the procedural detail as a function the renderer can apply. The obvious candidate is a
   deterministic fit of `detail_m` against `heightmap_m` (e.g. piecewise-linear or a low-order polynomial), with our
   own noise for the remainder if it is cheap. Report how much of the detail variance the deterministic part explains.
   Apply it only if it explains ≥ 50 %; otherwise record the finding and leave detail for later.
3. **Tests.** A corpus-gated data test that fits against the CSV and asserts R², and that the fitted constants in code
   equal the test's.
4. **Docs.** `docs/14-planetary-scene-data.md` §8 item 12, and the known-bugs entry removed with the fit numbers.

## Verification

| Case | Expected |
|---|---|
| Data test: map fit | R² ≥ 0.99; residual p95 reported |
| Total altitude against the CSV, after any detail model | RMS and max error reported, with and without detail |
| Live: runway site still at its current height; a capture of the highest range from altitude | site unchanged (it is pinned) |
| `dotnet test`, Unity console | green, 0 errors |

## Outcome

- Map fit `[P]`, through `BodyElevationSampler` (4x4 filter, elevation longitude = 90° − geodetic longitude, no sea-level
  correction), 2,121 points: A = 5,000.7, B = −1,499.4, R² = 0.9986. With the stored 5000/−1500: residual rms 33.6 m,
  p95 66.2 m, max 318 m. Bilinear and nearest give the same fit (R² 0.9986 / 0.9983); every other longitude convention
  gives R² < 0.015. No sampling convention was wrong. The stored values were correct; they are now pinned as
  `HomeMapScaleMetres` / `HomeMapOffsetMetres`.
- The "short by 2×" is procedural detail: mean +278 m (sd 143 m) over the map. Height-only fits explain 14 % (linear),
  37 % (cubic), 42 % (100 m bins), below the 50 % bar, so **no detail model is applied** and the renderer is unchanged.
  Total altitude error against the CSV: rms 313.0 m (map only), 143.2 m with a constant +278 m (max 1,925 m without).
- The existing sea-level correction (11.5 bytes, 225.5 m) stands in for that detail offset at the coast; leave it.
- Tests: `TerrainHeightFitTests` (2). Left open: a procedural-detail model, which depends on position.
