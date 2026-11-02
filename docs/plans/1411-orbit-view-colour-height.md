# 1411-orbit-view-colour-height: the small moon's flats are level where the biome map says (Godot head, shared `data/`)

**Status:** DONE (2026-11-02). Branch `1411-orbit-view-colour-height`.

## Report (owner)

First: from orbit the small moon's dark areas (flats) do not match the height map. Corrected the same day: orbit and ground roughly agree; the owner lands in the Greater Flats and they are not flat. The colour map and the biome map agree with each other (owner).

## Diagnosis (by numbers)

- The globe's colour map and the terrain chunks read the same texel at the same place (`-harness bodylook` log `globe alignment body 7`: drawn mapping equal to the chunk mapping on all 6,450 vertices). Registration of colour against the ground is not the fault.
- This moon has no height map: its ground is `PlanetNoiseTerm` (plan 347, 349), the project's own noise with the install's parameters (`docs/14` 7.23). Its level floor is where that noise is low; the biome map's flats are elsewhere. 0.5 degree grid, per biome of the moon, noise alone: Greater Flats 6.4 % within 0.5 m of the datum, mean 2,386 m, up to 5,630 m; Great Flats 21 %, mean 802 m; Lesser Flats 39 %; Highlands mean 1,142 m, Midlands 1,094 m, Lowlands 1,369 m.
- Highland ordering: the highlands are **not** higher than the lowlands in our height function, because the noise has no relation to the biome map. This is not an offset, mirror or rotation of a height map (there is none): the noise cannot be registered against anything. Not changed here (open: the original's highland biome altitude cannot be derived from the data).

## Change

- `BodyElevationSampler.SetSurfaceLevel` (blends the ground toward a level by a 0..1 weight, from above and below; the plan 763 ice floor only raised).
- `BodyElevationCatalog.RegisterSmallMoonFlats`: the weight is the sum of the biome map's weights of every biome of the moon whose name has "flats", read onto a 0.5 degree raster and blurred (box of 3 cells, 3 passes) so the edge is a slope of about 1.5 degrees, not one biome texel. Level 0 m. `PERIAPSIS_FLATS=old` draws the ground without it (before pictures). The terrain cache fingerprint carries the change.
- The procedural branch of `SampleNatural` now applies the floor/level too (it skipped it).
- `bodylook` logs the height/colour correlation (64 readings per mapping) and the floor versus luminance means.

## Numbers after

`SmallMoonFlatsTests` (install-backed): Greater Flats mean 130 m (was 2,386), level share 60 % (was 6 %); Great Flats mean 45 m (802), 69 % (21 %); Lesser Flats mean 68 m (943), 72 % (39 %); the narrow "Flats" biome 166 m (584), 53 % (the blur is wider than its patches); other biomes unchanged. Pictures: landed in the Greater Flats (lat -30, lon 66), sun 75 degrees, `-look-heights 300`: before `scratchpad/o2/look-7-before-300m.png`, after `scratchpad/o4/look-7-after2-300m.png`.

Limits: the flats' edge to the surrounding hills is steep where the noise is high; the narrow flats stay partly rough.
