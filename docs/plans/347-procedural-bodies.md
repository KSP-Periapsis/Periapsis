# 347-procedural-bodies.md: terrain for the bodies with no height map, and the stored rotation period (shared `data/`, Godot head)

**Status:** DONE (2026-10-18). Branch `347-procedural-bodies`. Godot head and shared `data/`, `sim/` (the Unity head is frozen, ADR-017).
**Fixes:** `known-bugs.md` entry "Other bodies do not rotate: owner measurement needed, one sidereal day per body" (plan 341; replaced by the narrower "Five bodies turn with an assumed day").

## Goal (owner)

Bodies with no stored height map (ids 4, 7, 9, 15, 16: no terrain was built, they were smooth globes) get terrain from the procedural modifiers the install attaches to them: decode what is needed, write the spec with evidence, build a procedural-only elevation path used by the mesh and by ground contact alike, and show it (orbit, 5 km, ground). Also: one sidereal day per body, and the `terrain` harness failure plan 343 reported.

## Findings (all from the install's bytes; `docs/14` section 7.23, `docs/15` section 11)

**Terrain modifiers `[C]` layouts, `[P]` roles, `[H]` the noise.** The 18 terrain roots carry 360 components; 27 noise components of three families (19 "rolling" terms of 64 bytes, 8 "octave" terms of 60), one 36-byte constant offset, five 36-byte identity terms and one 700-byte planet term sit under the five map-less bodies and the ten mapped ones. Each noise term stores a seed, an amplitude in metres, an octave count, a persistence, a frequency and (octave family) a lacunarity, plus the shared 24-byte header's order key. Read at exact byte consumption on 27 of 27 (all enabled). Ids 4, 9, 15, 16 are a short sum of such terms (2, 3, 2 and 4 terms; the table is in `docs/14` 7.23.3); id 7 is one planet term (seed, 5,000 m amplitude, noise parameters and four altitude bands whose first is 0.001 wide, i.e. a level floor). **The noise function itself is not in the data**: the bytes hold only parameters. It is code (lattice, hash, fade); nothing decodes it, so every shape claim below is `[H]`.

**One convention is checked `[P]`.** The home body (id 5, map-backed) has one rolling term of 485 m. Plan 256's recorded positive rolling layer has mean 241.6 m and sd 52.9 m (reconstruction readings, `[P]`): mean/amplitude 0.498, so a term spans 0 to its amplitude, not plus or minus. With the one fitted constant `ProceduralBodyTerrain.NoiseSpread = 1.10` this project's noise gives mean 243.9 m and sd 53.8 m (test `Install_HomeBodyNoiseTerm_ReproducesTheRecordedRollingLayer`).

**Rotation period `[C]` position, `[P]` meaning.** Plan 341 found none because it scanned the first 400 bytes; the double sits 600 to 2,400 bytes into every `CelestialBody` object (17 of 17 found by one rule). Home body 21,600 s equals the project's value. 13 of 17 are plausible periods; 4 (ids 6, 9, 13, 14) hold a 100 s placeholder; id 12 holds the home body's 21,600 s. The data does not say what a placeholder means: `[H]` the generator turns those four once per orbit about their parent. No boolean-like field of the object separates the four from the bodies that store a period, and the three sibling components (orbit, two small constant ones) differ between bodies only in float values.

**The `terrain` harness failure.** The `before` picture (colour map only, no detail) is a perfectly uniform plane at 2 m and 50 m (`terrain-shading-2m-before.png`: one dark green, sharpness 0.000), since plan 326 made the ground colour flat and the mesh is smooth at those scales. The held sharpness gain was lit over before, so its denominator was 0 and the gain read null, failing the scenario (cracks, terraces, site and hill points all held: `allWithinTolerance true`, `noCracks true`, terraces 0 steps over 0.75 m). Not a rendering fault. The gain is now lit over the larger of before and a floor of 0.25 display units.

## Change

**Shared data (`data/`)**

- `Scene/ProceduralBodyTerrain.cs`: the model: `RollingNoiseTerm`, `OctaveNoiseTerm`, `OffsetTerm`, `PlanetNoiseTerm`, summed in ascending stored order; this project's seeded value-noise fBm over the unit-sphere direction (no seam, no pole pinch; each octave on a turned copy of the point); each noise term spans 0 to its amplitude with `NoiseSpread`; `MeanMetres()`, `MaximumPossibleMetres()`, `WriteFingerprint`. The planet term of id 7 (`[H]`): a broad field pinned to the datum over its low 38 %, a ruggedness field scaling the high ground, fine detail, a soft top at 1.15 of the amplitude; stored frequencies (broad at 0.7 of the stored 4 so the hills are wide) and persistences.
- `Scene/ProceduralTerrainReader.cs`: reads the terms by scriptId under each terrain root (the Transform walk of `docs/14` 7.14, body from the root's GameObject name); `ReadMaplessBodies` returns ids 4, 7, 9, 15, 16 (5 of 5).
- `Scene/BodyElevationSampler.cs`: `SetProceduralTerrain`, `HasTerrain`, `MaximumProceduralElevationMetres`, `FloorsContactAtDatum`; `TryGetElevationMetres` and plan 346's `TryGetNaturalElevationMetres` answer for a map-less body from its terrain (decals and site flattens still apply, so the surface objects of plan 346 stand on it); the render-inputs fingerprint includes it, so terrain caches rebuild. `Scene/BodyElevationCatalog.cs` reads and registers the terrains in the one sampler.
- `Scene/BodyRotationReader.cs`, `StockBodyConfigGenerator.ResolveRotationPeriod`: every body with an orbit gets `rotPeriod` (the table row wins; else the stored value; else the orbit's period for the placeholder).
- `sim/Bodies/SurfaceQuery.cs`: `ContactRadius` kept its "ground below the datum is not what a craft rests on" floor for every body; a procedural-only body has no water at the datum, so it follows the ground there.

**Godot head**

- `BodyNodes`: terrain for any body where `HasTerrain`; terrain is wanted out to 1.17 of the radius plus the body's largest relief (a 8 km relief on a 13 km body would otherwise put the camera inside the ground before the terrain appeared); the far globe is sized to the body's mean ground (a few km larger on the small bodies) so it neither sinks into nor leaves a gap under the terrain. `TourCheck` lists such bodies.
- Harness: `bodylook` works on these bodies (pictures held to 15 % of the radius by default; `-look-heights a,b,c` replaces them, a height past the terrain distance shows the far globe looking at the body), `rover-terrain -rt-body <id>`, `terrain` gain floor.

**Docs and tools:** `docs/14` section 7.23 and `docs/15` section 11 (evidence, denominators, labels); `assetprobe procmods` (`census`, `bodylist`, `table`, `cbdoubles`, `goscripts`, field `words`); `godot/README.md`; `known-bugs.md`; `00-project-plan.md` item 51.

## Measured

The gap check (plan 341's `rover-terrain`, the sim's contact radius against a ray cast straight down through the triangles the head uploaded, five points per frame under the Prospector Rover, at rest and driving):

| id | point (lat, lon) | points | misses | gap median / 95th / largest (m) | shallowest level | held (0.3 m) |
|---|---|---|---|---|---|---|
| 7 | 20, -120 (flat, 0 m) | 585 + 5,250 | 0 | 0.0000 / 0.0000 / 0.0001 | 12 | yes |
| 7 | 40, -60 (hill, 5,709 m) | 585 + 5,250 | 0 | 0.0000 / 0.0001 / 0.0001 | 12 | yes |
| 4 | 10, 20 | 585 + 5,250 | 0 | 0.0004 / 0.0007 / 0.0024 | 9 | yes |
| 9 | 10, 20 | 585 + 5,250 | 0 | 0.0002 / 0.0006 / 0.0011 | 12 | yes |
| 15 | 10, 20 | 585 + 5,250 | 0 | 0.0005 / 0.0023 / 0.0033 | 12 | yes |
| 16 | 10, 20 | 585 + 5,250 | 0 | 0.0001 / 0.0002 / 0.0005 | 11 | yes |

Ground over the 2,520-point 5-degree grid, sampler mean and bound (`ProceduralBodies347Tests`): id 4: 0 to 5,336 m, mean 3,403 m on a 13 km radius (bound 8,150); id 7: 0 to 5,709 m, mean 1,312 m on 60 km (bound 5,750); id 9: 0 to 11,356 m, mean 7,362 m on 130 km (bound 13,700); id 15: 0 to 20,154 m, mean 12,368 m on 65 km (bound 24,600); id 16: 0 to 3,915 m, mean 2,365 m on 44 km (bound 5,700). Contact equals the drawn ground at every point of every body (0 of 2,520 differ, largest gap 0.000 m).

Pictures (scratchpad `a347/`, 1152 x 648, normal quality, the harness's flight HUD over them): id 7 `m7c/look-7-hill-{2,5000,9000,150000}m.png` (2 m on a 5.7 km hill, 5 km and 9 km above it, the far globe at 150 km), `m7b/look-7-flat-{2,1000}m.png` (the level floor), `m7/` (the default 35-degree point, a steep hillside). Terrain in the 2 m picture is the colour map shaded by plan 339's body look; the 150 km picture is the far globe with the colour map.

## Not done and honest limits

- The shapes are `[H]`: amplitudes, octaves, persistences, frequencies, seeds and order are the stored ones, the field is this project's. A peak is where the stored amplitude allows one, not where the original has it. The planet term of id 7 (floor fraction, top fraction, exponent, frequency scale) is tuned by eye; its bands' colours and the six other stored doubles are not used.
- Height above the datum: a noise term spans 0 to its amplitude (`[P]`, one body checked), so the mean ground of a small body is well above its nominal radius (id 4: 3.4 km on 13 km). Radar altitude and orbits read against the nominal radius; a low orbit around id 4 or 15 can be under the ground.
- Rotation of ids 6, 9, 12, 13, 14 is assumed (known-bugs).
- Local decals on id 15 (two enabled crater decals) and the anomaly objects are not read (`docs/14` 7.14.6, plan 346). The ids 4, 9, 15, 16 colour maps and biome maps are unchanged.
- Cache: terrain caches rebuild once (the fingerprint of the five bodies changed); home and mapped bodies are unchanged.
