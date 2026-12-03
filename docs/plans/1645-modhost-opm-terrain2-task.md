# 1645 task: modhost slice 31, outer planets pack terrain, biomes, rings and names

Plan: `1645-modhost-opm-terrain2.md`. Branch `1645-modhost-opm-terrain2` from `origin/experimental-native-modssupport`.

## Steps
- [x] Move the pure bundle reader (`BundleFile`, `Lzma`, `BundleTextures`) from `modhost/Runtime` to `data/Bundles` (namespace `Periapsis.Data.Bundles`), so `mods/<Mod>/Sim` can read bundles without engine stand-ins; modhost takes it by a global using.
- [x] `BundleTextures`: R8 (format 63), the pack's height maps.
- [x] Core hook `IBodySystemSource.ExtendSurfaces` (default null), `BodySurface`/`BodyRing`/`BodyImage`, `BodySurfaces` (once per config database).
- [x] `BodyElevationCatalog.Load`: a pack body's terrain joins the procedural terrains, its biome map joins the biome catalogue (`BiomeCatalogue.With`).
- [x] `mods/Kopernicus/Sim`: `KopernicusSurfaces` (texture-loader bundle paths, height map, noise and crater terms, biomes, colour maps, rings), `KopernicusTerrainTerms`.
- [x] Display names: `KopernicusBodies.ApplyDisplayNames` writes `displayName` into the body text; `BodyRecord.DisplayName`, `RenderBodySnapshot.DisplayName`; the map's focus label.
- [x] Godot head: a pack body's colour map on its far globe; ring meshes (`BodyNodes.RingNode`).
- [x] Harness: `tracking` frames every ringed body (`tracking-rings-<name>`); `bodylook` on a pack moon.
- [x] Tests: `PlanetPackTests` +3 (surfaces from the corpus; ground and biomes through the elevation catalogue; flights into a giant's and a moon's sphere).
- [ ] The template's own PQS modifiers (left out, plan "Not done").
- [ ] Exact noise fields and crater shapes (our own noise; the sizes are the pack's).
- [ ] A powered landing on a pack moon in the harness (bodylook shows the ground; contact follows it by the core's procedural-terrain rule).

## Test record
See the plan's Outcome.
