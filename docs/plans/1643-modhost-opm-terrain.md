# 1643: modhost slice 29, outer planets pack science values and the facility-level mod in the career

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`), partly: goals 3 (science values) and 5
(facility levels) are done; goals 1, 2 and 4 (terrain, looks, the flight into an outer body's sphere) are not, see "Not done".
**Branch:** `1643-modhost-opm-terrain`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-019 (mod support per mod), ADR-020 (branch scope). **Task doc:** `1643-modhost-opm-terrain-task.md`. **Builds on:** plan 1641.
Runs beside plans 1640 (scenes, absent models, persistence) and 1642 (flight-info mods, census tests); touches neither area.

## Goal
1. Terrain of the outer planets pack's bodies (height maps from its bundle, the PQS modifiers), a contact floor at that height.
2. Looks: scaled-space textures, rings, localised names, harness pictures.
3. Biomes and per-body science values from the configs.
4. A flight into an outer body's sphere of influence.
5. The facility-level mod (`CustomBarnKit`) into the career, through a core hook; stock unchanged without it.

## Provenance
The mods' own config files read as text (the patched system node, `CustomBarnKit/default.cfg`). No original or engine-vendor assembly was opened,
no decompiled source read, neither mod's DLL run.

## Design
- **Science values [P: the keys and the "a key left out keeps the template's" rule are the body-config mod's documented conventions; not checked
  against its code].** `IBodySystemSource` gets a default method `ExtendScience(stock, database, warnings)`; `BodySystemSources.ApplyScience` runs
  the installed sources and `BootstrapData.ReadDefinitions` applies it to the blocks read from the install. `KopernicusBodies.ApplyScience`: each
  `Body` starts from its own stock block, else its `Template`'s, and takes the keys of `Properties { ScienceValues { } }` (`landedDataValue`,
  `splashedDataValue`, `flyingLowDataValue`, `flyingHighDataValue`, `inSpaceLowDataValue`, `inSpaceHighDataValue`, `recoveryValue`,
  `flyingAltitudeThreshold`, `spaceAltitudeThreshold`). A partial block with nothing to start from is left out, with a warning.
- **Facility levels (goal 5).** Core hook `IFacilityLevelSource` / `FacilityLevelSources` (`sim/Career`, found in the mod assemblies like
  `IBodySystemSource`; the core never names the mod): given the stock `FacilityLimitsTable` and `FacilityPrices`, a source returns its own.
  The head (`Boot.CreateFacilityLevels`) applies the installed sources over `FacilityLimitsTable.Default` and the roster's prices, unless a harness
  limits file is given. The reader is `mods/CustomBarnKit/Sim` (`CustomBarnKitLevels`, new project in `mods/Mods.props` and the solution). Mapping
  onto our keys [P: the mod's key names read as their names say; the size vector's order x = width, y = height, z = length is not checked]:
  `upgrades` = the price of each level (level 1's never charged, as the roster's); `partCountLimit` = parts; `actionGroups{Stock,Custom}Unlock` =
  the first level with the flag; `craftMassLimit`, `craftSizeLimit` = mass, width, height (and length on the runway); `activeCrewLimit`,
  `unlockedEVA`, `unlockedEVAFlags`; `activeContractsLimit`, `unlockedFlightPlanning`; `patchesAheadLimit` (> 0 = patched conics), `DSNRange`,
  `unlockedSpaceObjectDiscovery`; `activeStrategyLimit`, `strategyCommitRange` (x 100 = percent); `scienceCostLimit`, `unlockedFuelTransfer`.
  `-1` is no limit. Keys with no counterpart in our career (recruit costs, recovery factors, contract factors, DSN curves, orbit display mode) are
  not read. A key the node leaves out keeps the stock row.
- **Level count [H].** Our career has three levels per building (`FacilityBuildings.MaxLevel`, a constant used across the career, the hub and the
  head). A node with `levels` other than 3 is read for its first three, with a warning. Making the level range per building is the remaining work
  for a pack that adds levels; the shipped `default.cfg` has 3 for all nine buildings.

## Outcome (2026-11-13)
- **Science values, corpus [C].** `PlanetPackTests.The_outer_planets_pack_science_values_from_the_corpus`: stock **17** blocks, with the pack
  **32 of 32** bodies have one (all 15 new bodies by name, 0 warnings). Sarnus against `OPM/KopernicusConfigs/OuterPlanets/Sarnus.cfg`: landed 30,
  flying low 13, in space high 7, flying threshold 275,000 m, space threshold 3,500,000 m, all equal within 1e-9. 16 of 16 pack body files carry a
  `ScienceValues` block (15 new bodies and the moved stock dwarf planet).
- **Facility levels [C for the reading, P for the mapping].** `FacilityLevelSourceTests` 3 of 3: a fixture node (prices, part limit, flags,
  runway size, commitment percent, a four-level building read for three and warned once); without the node the stock table and prices are returned
  unchanged (same objects); the corpus's shipped `default.cfg` restates the stock table's figures for 6 limits x 3 levels (18 of 18 equal) and its
  prices (VAB level 2 225,000, R&D level 3 1,690,000). Stock behaviour without the mod: the source returns null when the database has no
  `CUSTOMBARNKIT` node, so `FacilityLimitsTable.Current` stays the default.
- **Tests.** Targeted: `PlanetPackTests` 6 of 6, `FacilityLevelSourceTests` 3 of 3 (with the corpus and the install). Quick tier: ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,073 of 6,074** (1 skipped). No harness run (below).
  Builds `--no-incremental`: sln **0 warnings, 0 errors**; Godot **0 warnings, 0 errors**.
- **Per-DLL table (plan 1641's), rows changed by this slice:**

| DLL | runs |
|---|---|
| Kopernicus | not run (option b); system node read natively: bodies (1641) and **science values (1643)** |
| CustomBarnKit | not run; **its `CUSTOMBARNKIT` node read natively into the career's level prices and limits (1643)**, 3 levels only |

  The census numbers are unchanged (no stand-in members were added).

## Not done (next slice)
- **Terrain (goal 1) [C: diagnosed, not built].** The height maps (`map = OPM/OPM_Textures/PluginData/<Body>_height.dds` in each body's
  `PQS { Mods { VertexHeightMap } }`) are not files: they are inside `OPM/OPM_Textures/opm_textures.unity3d`, a UnityFS bundle the texture loader
  serves by that virtual path. We have no UnityFS block reader in the data layer (the `.ksp` reader reads only the bundle directory). The work:
  a UnityFS reader (header, block table, LZ4/LZMA blocks) handing the `Texture2D` objects to the existing DDS/texture decoder; then a terrain source
  hook beside `IBodySystemSource` giving a body its height function (VertexHeightMap offset + deformity x map, plus the simplex/noise and crater mods
  OPM uses), checked at a few points; then the contact floor. Until then an outer body's surface is the config-radius sphere (plan 1641).
- **Looks (goal 2).** Scaled-space colour/normal maps are in the same bundle (same blocker); rings (`Sarnus`, `Urlum`: `Rings { Ring { ... } }`)
  need a ring mesh in the Godot head; localised display names need a body display-name field (the catalogue shows the body name; no body carries a
  display key today). No harness PNGs were taken.
- **Biomes (goal 3, half).** The biome maps are PNG files outside the bundle (`OPM/OPM_Textures/PluginData/<Body>_biome.png`) with
  `Biomes { Biome { name, displayName, value, color } }`; reading them needs a `BiomeMapData` from a PNG and colour list (the stock catalogue builds
  it from the install's assets only). Not done.
- **Flight test (goal 4).** Not exercised.
