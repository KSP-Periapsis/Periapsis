# 339-body-terrain-look.md — non-repeating, believable ground on the other bodies (Godot head)

**Status:** DONE (2026-10-18).

## Problem (owner)

On the large airless moon the ground looked like one grey blotch texture repeated everywhere.

## Diagnosis

- Plan 326's ground noise is periodic over 4096 m. Its two coarsest octaves (1024 m and 512 m cells) are the big blotches, so the same blotch pattern came round every 4 km: obvious from 1 km and 20 km up.
- On a body other than the home one the colour was the body's colour map at mip 5 times that periodic noise: no slope tone, no height tone, no craters.
- Below datum the home body's sea-floor colours were also applied to other bodies (their low ground is not under water).
- The 16 m detail textures repeat at their tile size (visible at 2 m).

## Change

- `data/Geometry/TerrainShadingRules.cs`: `BodyLook(bodyId)` (macro strength, highland brightening, slope darkening, crater strength, elevation scale, palette jitter), `LookSlopeMask`, `HighlandFactor`, macro-noise cell sizes (40 km down to 240 m, 7 octaves) and persistence, crater lattice cell sizes and occupancy. Tests added in `TerrainShadingRulesTests`.
- `godot/Scripts/TerrainShader.cs`:
  - A non-repeating macro field: 3D value noise on the body-fixed position (from the map's longitude/latitude, times the radius), three independent fields, each octave on a turned copy of the position (rotating the lattice removed streaks along its axes).
  - The palette is the body's own colour map at low frequency, looked up at a position moved by the macro field (so the map's own colours recur in new places), with a mild warm/cool drift.
  - Slope tone from the per-vertex cosine of the slope (UV2.y): darker, greyer, in patches. High ground lighter, low ground darker. Flat low ground slightly brighter (dust).
  - Crater rings from four lattices (6 km to 100 m cells, rotated): dark floor, soft rim lit from a random side, faint ejecta halo, wobbly outline; faded out when under a few pixels. Strength per body (0 on Eve and the ocean moon, 1.0 on the large moon).
  - The periodic noise's two coarsest octaves are skipped on these bodies; no sea-floor tint off the home body.
  - Detail textures (all bodies): each is sampled twice, the second turned 37 degrees and 1.37 times finer with an offset, combined as `1 + (a + b - 2)/sqrt 2`: mean and contrast kept, the tile no longer lines up with itself.
- `godot/Scripts/BodyLookCheck.cs` + `Harness`/`Boot` wiring: harness scenario `bodylook` (`-look-body <id>`): a lit ground point about 35 degrees from the sub-solar point, the sun light pointed at the star from there (`SunLight.SetWorldDirectionToSun`), pictures at 2 m, 1 km and 20 km (`look-<id>-<h>.png`) with the mean and spread of the ground luminance.

## Measured

Pictures (scratchpad `a339/`): before `base-<id>/`, after `v5-<id>/`, ids 6 (large moon), 8 (desert), 14 (large rocky moon); home `home-terrain/`. The moon went from uniform grey streaks and blotches to varied maria/highland tone with craters at every scale and no repeat; the desert and rocky moon gained macro variation and slope/height tone but stay calmer (their terrain is gentle at the chosen point). Home body: `terrain` scenario exit 0 (sharpness gain, cracks, terraces all held), pictures unchanged to the eye.

Not usable: ids 10 and 17 in `bodylook` (the camera ends up looking off the small body; the point's drawn height disagrees with the sampler), so the small-body and ice cases are checked by tuning only.

## Findings: the flat small moon (id 7)

Id 7 has **no height map** in the install: `BodyElevationSampler.BodyMapNames` has no entry for it (nor for 4, 9, 15, 16 and the gas giant; documented in `BodyElevationSampler`), so `BodyNodes.UpdateTerrain` never builds terrain for it: it is the smooth scaled-space sphere with only its colour map. Its relief in the original comes from procedural surface modifiers whose fields are not decoded (`docs/14` section 7.7: PQS carries no height blob), so there is no number to match; the repo records none. A fix is not small: (1) a procedural-only elevation path in `BodyElevationSampler` (rolling, ridged and flat-floor/mesa terms like plan 256's `TerrainDetail`, scaled to the radius) for map-less bodies, with a cache-version bump; (2) `BodyNodes` building terrain for such bodies; (3) the sim's ground contact using the same sampler so landing agrees; (4) targets for height range (needs an owner-supplied expected relief). Follow-up plan recommended; also applies to ids 4, 9, 15, 16.
