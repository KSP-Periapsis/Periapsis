# 066-launch-site-decal.md — Place and decode the launch-site elevation decals

**Status:** PLANNED (split out of plan 064). Blocked on a workshop decode (step 1). Not started.

## Problem

Three known-bugs entries are one problem:

- **Decals placed near the south pole.** `LaunchSiteDecalBinding.SurfaceDistanceMetres` dots the corpus
  centre vector (y-polar, docs/17 §3.3) against `ElevationLatLonToUnit` (sim, Z-polar). The space-centre
  decal lands at elevation-lat −74.6°, so its terrain has never been drawn.
- **Space centre floats over the sea.** After plan 059's longitude fix the natural ground under the site is
  ≈ −708 m; the site is pinned at 115 m (`InterimSpaceCentreElevationMetres`). The decal very likely
  supplies that land: its unread `+64 float64` holds 70 for the space centre and 200 for the island airfield
  (docs/17 §3.3).
- **The decal's height is not decoded.** `SampleDecal` reads the bpp=2 map as a *whole-planet*
  equirectangular texture (`EquirectMap.U(lon)`, `v = 0.5 + lat/π`) and scales by `MetresKnob`
  (seeded from `+48`, 220 on the space centre). Both the projection and the combine rule are designs, not
  decodes (the code says so).

Plan 064 did not fix the axis alone: that would switch on the guessed sampler round the pad.

## Steps

### 1. Workshop decode (Activity A, `format-docs/`, not this repo)
From the bytes of the shipped decal component and its map, settle:
- the decal's **local projection**: how a point's offset from the centre maps to a texel (disc radius
  `+28` against the map's width/height; candidates: planar tangent-plane, or angular about the centre);
- the **height combine**: which of `+48` (float32), `+64` and `+84` (float64) are scale, offset and blend,
  using the two corpus instances (space centre 70 / island 200 at `+64`) and the map's texel range;
- whether the decal **replaces** or **adds to** the global height in its disc, and the blend edge.
Confidence labels per docs/04. Refresh `docs/17` §3.3 and `docs/14` §7.14.6 here when done.

### 2. Position fix
Convert the corpus centre through `CorpusFrame.ToBodyFixed` order `(x, z, y)` before the dot product in
`SurfaceDistanceMetres` (`data/` cannot reference `sim/`: inline the swap with a comment naming
`CorpusFrame.ToBodyFixed`). Existing `BodyElevationSamplerTests` decal fixtures put the centre at `cy = r`
assuming the sim convention; move them to `cz = r`.

### 3. Sampler
Replace `SampleDecal`'s global equirect lookup with the step-1 projection and combine. Keep it allocation
free (plan 058: it runs on the terrain worker threads; `stackalloc` taps as today).

### 4. Drop the interim pin
Remove `InterimSpaceCentreElevationMetres` / `SiteFlatten.CentreElevationMetres` once the natural ground
plus decal puts the site on land. Bump `TerrainChunkCache.GeneratorVersion` (elevations change).

## Acceptance
- Data test: the space-centre decal's `CoverageWeight` is 1 at the pad's lat/lon and 0 at the antipode.
- Data test: elevation at the pad with decals ≈ the site's flatten height within a few metres, without the
  interim pin.
- Editor (`PeriapsisHarness.DescribeGeography`): land under the whole site footprint, the coast where the
  published map has it, no cliff at the decal edge. Screenshot the site from the hub camera.
- Pad launch, runway launch and `PlaceOverFacility` rows from plan 042b still rest at the same heights.

## Not in scope
Launchpad asphalt-as-grass (splat mask) — separate entry.
