# 1643 task: modhost slice 29, outer planets pack science values and the facility-level mod

Plan: `1643-modhost-opm-terrain.md`. Branch `1643-modhost-opm-terrain` from `origin/experimental-native-modssupport`.

## Steps
- [x] `IBodySystemSource.ExtendScience` (default null), `BodySystemSources.ApplyScience`, applied in `BootstrapData.ReadDefinitions`.
- [x] `KopernicusBodies.ApplyScience`: `Properties { ScienceValues }` over the stock or template block.
- [x] Core hook `IFacilityLevelSource` / `FacilityLevelSources` (`sim/Career`); applied in `Boot.CreateFacilityLevels` over the default table.
- [x] `mods/CustomBarnKit/Sim` (`CustomBarnKitLevels`): prices and limits from `CUSTOMBARNKIT`; in `mods/Mods.props` and the solution.
- [x] Tests: `PlanetPackTests` (+1 fixture, +1 corpus), `FacilityLevelSourceTests` (2 fixture, 1 corpus).
- [ ] Terrain: UnityFS bundle reader for `opm_textures.unity3d`, PQS height function, contact floor (plan "Not done").
- [ ] Scaled-space textures, rings, localised body names, harness PNGs.
- [ ] Biome maps from the pack's PNGs.
- [ ] Flight into an outer body's sphere of influence.
- [ ] More than three levels per building.

## Test record
- Targeted, with `PERIAPSIS_MOD_CORPUS` and the install: `PlanetPackTests` 6 of 6, `FacilityLevelSourceTests` 3 of 3.
- Quick tier (`Tier!=Install&Tier!=Slow`): ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,073 of 6,074** (1 skipped).
- Builds `--no-incremental`: sln 0 warnings, 0 errors; Godot 0 warnings, 0 errors.
- Harness: not run (no head-visible change besides the facility figures, which match stock with the shipped default node).
