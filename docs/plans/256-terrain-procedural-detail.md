# Plan 256 — Terrain procedural detail

**Status:** DONE (2026-10-15) — home-body procedural relief; visual capture of the new mountains deferred.
**Branch:** `256-terrain-procedural-detail`
**From backlog:** `terrain-procedural-detail`

## Problem

The home body's terrain was the elevation map alone, which tops out near 3.3 km; the reference's summits pass
6.7 km. `OBS-2026-10-14` §1 shows the other terrain layers add a mean +278 m and up to +1.9 km on the grid, rising
with map height (`[P]`, reconstruction readings).

## Design

- `data/Scene/TerrainDetail.cs`: this project's own relief, three value-noise fBm terms over the unit-sphere
  direction (no seams): a positive rolling layer (mean 241.6, sd 52.9), a signed ridged layer (sd 36.6), and a
  height-scaled layer whose envelope follows the record's binned means up to 2,375 m and this project's
  extrapolation above (tuned live, see Outcome).
- `BodyElevationSampler.SetTerrainDetail(bodyId, detail)`: added after the maps, before decals and site
  flattening, in every query (contact and drawing alike). Zero inside levelled sites, fading in over 20 km beyond
  a site's outer radius, so the launch site does not move. Included in `RenderInputsFingerprint`
  (`TerrainDetail.Version`, seed), so terrain caches rebuild.
- `DemoFreePlayHost` registers it for the home body together with the space-centre flatten.
- Harness: `PeriapsisHarness.TerrainRelief()` (documented in `docs/TESTING.md`).

## Outcome

- Data tests: 821 passed (4 new in `TerrainDetailTests`).
- Live (Kerbal X on the pad), `TerrainRelief()` over 231,120 points at 0.5°: first envelope (top knot 2.9 km,
  noise ×1.5) gave max 8,488 m and 33 points over 6.7 km, too high. Retuned (top knots 1.7/2.2 km, noise ×1.0):
  **max 6,768 m at (27.5°, −121.5°)**, 228 points over 5 km, 1 over 6.7 km. KSC slab 64.79 m in both runs
  (unchanged). `BiomeCensus()`: water vs below-sea-level agree 15,012 of 16,200.
- Not done: no visual capture of the new mountains; per-point rms against the reference grid not recomputed.
