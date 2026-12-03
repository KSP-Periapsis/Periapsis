# 1645: modhost slice 31, outer planets pack terrain, biomes, rings and names

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`). Goals 1 to 4 built; the limits are in
"Not done".
**Branch:** `1645-modhost-opm-terrain2`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-019 (mod support per mod), ADR-020 (branch scope), ADR-002 (no engine in `sim/`/`data/`). **Task doc:** `1645-modhost-opm-terrain2-task.md`.
**Builds on:** plans 1641 and 1643 (bodies, science values), 1622 and 1625 (the bundle reader). Runs beside plans 1642 and 1644; touches neither area.

## Goal
1. Terrain of the outer planets pack's bodies from the height maps in its bundle, the noise and crater modifiers, a contact floor at that height.
2. Biome maps, so science per biome works on the pack's bodies.
3. Looks: the far-away colour map, the rings, localised body names, harness pictures.
4. A flight into a pack body's sphere of influence, with the handoff checked.

## Provenance
The pack's configs read as text, its texture bundle read by our own bundle reader (plan 1622/1625). No original or engine-vendor assembly opened, no
decompiled source read, no mod DLL run. The modifier meanings (`offset + deformity x map`, the noise kinds' ranges) are the modifiers' documented
config keys read as their names say; each is labelled below.

## Diagnosis (corrects plan 1643)
- Plan 1643 said there is no UnityFS block reader with LZ4/LZMA. There was one: `modhost/Runtime/BundleFile.cs` (plan 1622, LZMA by plan 1625), but in the
  modhost project, which references the engine stand-ins, so `mods/Kopernicus/Sim` (data only) could not use it. It is pure (no reference outside the
  BCL and `Periapsis.Data.Scene.CrunchDecoder`), so it moved.
- Plan 1643 said the biome maps are PNG files outside the bundle. They are not files in the corpus (there is no `OPM/OPM_Textures/PluginData` folder):
  every `PluginData/<Body>_<kind>.<ext>` path the configs name is a container entry of `opm_textures.unity3d`, lower-cased **[C: 66 of 66 entries
  are `opm/opm_textures/plugindata/<file>`; 15 biome maps RGB24 4096 x 2048, 11 height maps R8 (format 63), 15 colour maps DXT1/DXT5, 15 normal maps,
  2 ring strips 1024 x 4, 8 water textures]**. The texture-loader mod's patch (`KSPTextureLoader { AssetBundle { prefix = OPM/OPM_Textures, bundle =
  ... } }`) is the mapping.

## Design
- **Bundle reader in the data layer.** `BundleFile`, `Lzma`, `BundleTextures` moved from `modhost/Runtime` to `data/Bundles` (namespace
  `Periapsis.Data.Bundles`); modhost and its tests take it through a global using; `BundlePrefabs` (engine stand-ins) stays. `BundleTextures` reads R8
  (format 63) as grey [P: the engine's single-channel format number; the decoded maps have the relief the configs' deformity implies, below].
- **Core hook.** `IBodySystemSource.ExtendSurfaces(database, infos, warnings)` (default null) returns `BodySurface`s: body id, a
  `ProceduralBodyTerrain`, a `BiomeMapData`, a colour map (`BodyImage`, rows bottom first like the stock maps) and `BodyRing`s. `BodySurfaces` reads
  them once per config database. `BodyElevationCatalog.Load` adds each terrain to the procedural terrains (so contact, altitude and the terrain mesh
  follow it through the existing plan 347 path: `FloorsContactAtDatum` is false for a procedural body, so a craft rests on the ground, not the datum
  sphere) and each biome map to the biome catalogue (`BiomeCatalogue.With`). Chose the procedural-terrain path over a new elevation-map binding because
  that path is already body-id generic in the sampler, the terrain mesh and the contact; a height map is one more `ProceduralHeightTerm`.
- **Terrain terms** (`mods/Kopernicus/Sim/KopernicusTerrainTerms.cs`), from `PQS { Mods { } }`, in their `order`:
  `VertexHeightMap` = `offset + deformity x grey` bilinear on the map, laid out by `EquirectMap` [P: the modifier's documented keys; the layout is the
  stock maps' (bundle rows bottom first)]; `VertexSimplexHeightAbsolute` = `deformity x unit(noise)` in 0..deformity; `VertexSimplexHeight`,
  `VertexHeightNoise`, `VertexHeightNoiseVertHeightCurve2` = signed noise of the stated size [H: the project's own `ProceduralNoise` with the pack's
  seed, octaves, persistence and frequency; the field is not the original's]; `VoronoiCraters` = a crater on each jittered lattice point at
  `voronoiFrequency`, `deformation x CraterCurve(t)` read linearly [H: our own lattice and distance mapping]. Colour, scatter and drawing modifiers are
  skipped as heightless; any other kind is counted in the log (0 in the corpus). The template's own stock modifiers are not added [H].
- **Biomes.** `Properties { biomeMap, Biomes { Biome { name, displayName, color } } }`; the map is kept at 1,024 x 512 and every texel snapped to the
  nearest listed colour [P: the body-config mod matches a map colour to the nearest biome], so the core's exact-colour lookup finds one everywhere.
- **Looks.** `ScaledVersion { OnDemand { texture } }` (or `Material { texture }`) is the colour map, kept at most 2,048 wide; the Godot head draws a pack
  body's far globe with it (plain material: the globe shader's relief is keyed by stock body). `Rings { Ring { innerRadius, outerRadius, angle, color,
  texture } }`: radii in body radii x 1/1000 [P: the scaled sphere is 1,000 units across its radius; Sarnus gives 1.25 to 2.25 radii], drawn by
  `BodyNodes.RingNode` as an unshaded two-sided annulus in the equatorial plane, tilted about X, textured along the radius by the strip's middle row.
- **Display names.** `KopernicusBodies.ApplyDisplayNames` writes `displayName` (the `#LOC` key looked up in the active language, else `en-us`, the
  `^N` grammar suffix dropped) into the body text; `BodyRecord.DisplayName`, `RenderBodySnapshot.DisplayName`; the map's focus label shows it. Other
  labels still show `Name` (the same text for this pack in English).
- **Ids.** `KopernicusSurfaces.BodyIds` repeats `KopernicusBodies.Apply`'s rule (stock id, else the next free id in config order); the corpus test
  checks 15 of 15 equal.

## Outcome (2026-11-13)
- **Surfaces, corpus [C for the reading].** `PlanetPackTests.The_outer_planets_pack_surfaces_from_the_corpus`: **15 of 15** new bodies get a surface
  (read in about 3 s, bundle included), 0 warnings; ids equal the body catalogue's for 15 of 15; **12 of 15** have terrain (11 height maps plus Hale's
  noise; Sarnus, Urlum and Neidon are gas giants with no PQS); **15 of 15** biome maps, every sampled texel (1 in 49) names a listed biome; **15 of 15**
  colour maps; **2 rings** (Sarnus 1.25 to 2.25 radii, Urlum). Terrain modifier kinds not modelled: **0**. Display names: 15 of 15 new bodies.
- **Heights against the config [C for the formula as read, P for its meaning].** 11 height-map bodies x 117 points (**1,188 of 1,188**): the term equals
  `offset + deformity x grey` within 1e-6 m and lies in `[offset, offset + deformity]`; every map spans more than 5 % of its deformity at the points
  (Ovok 0 to 13,959 m of 14,000; Wal 0 to 17,953 of 18,000; Slate 20 to 10,547 of 13,000).
- **Contact and biomes through the core [C].** `An_outer_moon_has_ground_and_biomes_through_the_elevation_catalogue` (the source found as an installed mod,
  the catalogue loaded from the corpus install): Ovok `HasTerrain`, `FloorsContactAtDatum` false (a craft rests on the ground), the sampler's height equals
  the terrain at 30 of 30 points, the biome lookup names one of Ovok's three config biomes at 30 of 30.
- **Flights into the spheres [C].** `Flights_into_an_outer_planet_and_its_moon_are_handed_over` (the world's rails warp, moving ephemerides): a star-centred
  path is handed to Sarnus (closest 814,076 km, asked 822,038 km, sphere 2,740,127 km); a Sarnus orbit is handed to Tekto (closest 438.8 km, asked 380 km,
  sphere 8,637 km).
- **Harness.** `bodylook -look-body 27` (Slate) on `C:/tmp/modcorpus-copy-1641`: terrain from the pack's map (heights max 14,852 m), colour map on the
  ground, globe alignment 0.908 [P]; `look-27-2m.png`. `tracking` at 1600x900: `tracking-rings-sarnus`, `tracking-rings-urlum` show the colour maps and rings
  in the map (`rings-22`: 1, `rings-23`: 1). The run's one failure is the known pad-click timeout (backlog `tracking-pad-click-timeout.md`, same on stock).
  `bodylook` on Hale (6 km radius) drew no usable view.
- **Tests.** Targeted with corpus and install: `PlanetPackTests` **9 of 9**. Quick tier: ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,073 of 6,074**,
  1 failure: `ModCompatibilityDocTests.The_committed_table_matches_the_census_of_the_mod_copy` ("docs/43 is stale"): the census of the mod corpus against the
  committed table; this slice changes neither (the corpus gains mods); left to plan 1644's full green check. Builds `--no-incremental`: sln **0 warnings,
  0 errors**; Godot **0 warnings, 0 errors**.
- **Per-DLL table (plan 1641's), rows changed by this slice:**

| DLL | runs |
|---|---|
| Kopernicus | not run (option b); system node read natively: bodies (1641), science values (1643), **terrain, biomes, colour maps, rings, display names (1645)** |
| KSPTextureLoader | not run; **its `AssetBundle { prefix, bundle }` config read natively; texture paths served from the bundle (1645)** |

## Not done
- The template's own PQS modifiers are left out [H]; noise and crater fields are our own (sizes from the pack).
- Normal maps, Tekto's ocean (its sea is drawn as ground), ring shading (`unlit`, penumbra), atmosphere looks.
- Display names reach the map's focus label only.
- A powered harness landing on a pack moon (contact follows the ground by the core rule tested above; no touchdown run).
