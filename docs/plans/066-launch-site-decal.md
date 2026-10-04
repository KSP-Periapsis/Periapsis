# 066-launch-site-decal.md — Place and decode the launch-site elevation decals

**Status:** DONE for the space centre; island not determined. Data suite **646/646**, sim suite **1322/1322**.

**How it was unblocked.** Terrain heights at the 51 listed points plus anchors were recorded in the workshop as
`format-docs/observations/OBS-2026-10-03-launch-site-terrain-heights.md`. **Provenance exception, granted by
the project owner (2026-10-03):** the values come from the decompiled reconstruction, so everything derived
from them is `[P]` at most (see that record's §0). The fit is `format-docs/14` §7.14.6.4.

**What was implemented** (`data/Scene/LaunchSiteDecalCatalog.cs`, `BodyElevationSampler.ApplyDecals`):
- **Texel:** two 8-bit channels, not a 16-bit height (`[C]`, §7.14.6.1). The old `UnpackU16` / `MetresKnob` /
  `LittleEndian` path and the Inspector knobs in `BodyRenderer` are gone.
- **Placement (step 2):** the corpus centre is read y-polar; `+28` is the disc radius (14.65 m/px).
- **Combine (step 3):** `terrain = natural + α·(P − natural)`, α = `(255 − byte 0)/19` bilinear, image
  oriented 330° mirrored against local east/north, P = 64.785 m. `[P]`; RMS 37.7 m over 29 points, at the
  level of the global map's own error (47.7 m). Applied per map name (`DecalCombine`); the island has none.
- **Interim pin dropped (step 4):** `InterimSpaceCentreElevationMetres` removed; the site flatten takes the
  natural height at its centre. `TerrainChunkCache.GeneratorVersion` 3 → 4.

**Acceptance:**

| Check | Result |
|---|---|
| Space-centre decal coverage at the pad / antipode (install test) | 1 / 0 |
| Ground at pad, End09, space-centre origin, 2 km N, without the pin (install test) | 64.785 m at all four |
| Runway launch, `DescribeGeography` | 65 m to 2 km in every direction; at 4 km N −170, E −452, S +19, W +69 m (was 115-117 m to 2 km, then a 300-600 m drop) |
| Render captures | site on land shaped by the decal, coast where the global map has it; no disc |
| Pad launch | holds on the deck, no drift; bell 0.15 m inside the flame-trench receiver, as before |
| Runway launch | craft rests on `End09` 0.48 m clear (the sphere overstatement from plan 065, unchanged) |

**Not done:** the island airfield's combine (fit did not converge); the coastline stair-steps from byte 0's 8
levels; `PlaceOverFacility` rows from plan 042b were not re-run.

**History (kept for the record):**

Earlier status: BLOCKED on step 1 (attempted 2026-10-02). Workshop result, `format-docs/14` §7.14.6.1: the
`bpp = 2` texel is **two 8-bit channels, not a 16-bit height** `[C]` (so `SampleDecal`'s uint16 read is wrong
as well as its projection); byte 1 looks like a local heightfield with a flat plateau (KSC 363 × 411 px, island
runway strip 48 × 189 px) `[P]`; byte 0's role is `[H]`. The projection and the height combine could not be
decoded from the files: the global map is too coarse to register against, and only one absolute height exists
(island, 43.6 m) for three unknown scalars. **Unblocks with a behavioural observation:** surface altitude at the
pad, both runway ends, and a few points 2-5 km out from each site. Steps 2-4 not started (step 2 alone would
switch on the guessed sampler round the pad).

**2026-10-03, `format-docs/14` §7.14.6.2:** the island decal was registered against the airfield's `_ground`
mesh (`docs/analysis-tools/decalfit`, `fit` / `fit noskirt` / `extent`). Rotation **282-288°, unmirrored** `[P]`;
scale **7-9 m/px**, undecided (neither reading of `+28` fits cleanly); **height combine not determined** - the
two fitted lines contradict each other, do not use either. Still blocked on the behavioural observation above.
Untried: the same fit at the space centre (`17` §5.3 positions plus the tier prefabs' ground-collider meshes),
which may pin scale and rotation but probably not the combine.

**2026-10-03, `format-docs/14` §7.14.6.3 — the space-centre fit, done:** no help. Ten top-tier facility prefabs
composed at their `17` §5.3 positions (14,914 ground vertices, almost all on the 24.8 m plateau where byte 1 is
saturated). The height fit is noise (r = 0.285, rotations scattered). Footprint containment only gives a lower
bound of ~7.0-7.25 m/px. Hypothesis `[H]`, untestable here: decal rotation = 360° − site longitude (island 288.1°
vs fitted 283.75-287.75°). **Still blocked on the behavioural observation.**

**2026-10-03, Periapsis today (runway launch, `PeriapsisHarness.DescribeGeography` + render captures):** terrain is
pinned flat at 115-117 m out to ~2-3 km in every direction, then drops to the global map: at 4 km N −327 m,
E −532 m, S −230 m, W +93 m; at 8 km N −575, E −941, S −456, W +185 m. In the captures the site sits on a round
~6 km disc pushed out into the sea, joined to land only on its west side, with a smooth rim (no cliff). That is
the interim pin (`SiteFlatten`), and it is what step 4 replaces. Not an observation of the original game.
**Original-game samples already in the install** (`docs/analysis-tools/sfsterrain.py`: `alt − hgt` of surface
vessels in the user's saves): only 4 near the space centre (pad 72.5 m, multiplayer save; three debris pieces
2-4 km E/N of the pad at 61.9, 63.4, 64.8 m) and none near the island. Too few to fit, but they place the real
ground ~50 m below the interim 115 m pin.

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
