# 1641 task: modhost slice 27, planet packs

Plan: `1641-modhost-planets.md`. Branch `1641-modhost-planets` from `origin/experimental-native-modssupport`.

## Steps
- [x] Census before (47 DLLs; the new ones: Kopernicus x3, ModularFlightIntegrator, KSPTextureLoader x2, CustomBarnKit).
- [x] Decision (b), recorded with the census numbers: the body-config mod's system node read natively.
- [x] Core hook `IBodySystemSource` / `BodySystemSources` (`data/Scene`), run by `BootstrapData.ReadBodies` after the config database.
- [x] `mods/Kopernicus/Sim` (`KopernicusBodies`): properties, orbit, atmosphere, template, identifiers, tidal lock, sphere of influence, map colour.
- [x] `BODY mapColour` to `BodyRecord.MapColour`, `RenderBodySnapshot.MapColour`, the Godot globe's fallback colour.
- [x] `PlanetPackTests` (3 fixture tests, 1 corpus test against the pack's configs).
- [x] Harness `tracking` on a copy with the pack: `wholeSystem` step (every body has a button, the system framed from above), `tracking-system` shot;
      the same scenario on the stock install for the one failing step (backlog `tracking-pad-click-timeout.md`).
- [x] Stand-ins: flight integrator, pre-step module, vessel module manager, `onVesselPrecalcAssign`; `AsyncOperation`, bundle async and in-memory
      loads; canvas layout names. Census after.
- [x] CustomBarnKit and the tech-tree mod: recorded (tech tree read since plan 1392; CustomBarnKit not read, what is missing listed).
- [ ] Terrain, textures, rings, biomes and science of the new bodies; CustomBarnKit into the career (plan's "Not done").

## Test record
- `PlanetPackTests` 4 of 4 (with `PERIAPSIS_MOD_CORPUS` and the install); `ModLoadCensusTests` 2 of 2.
- Quick tier (`Tier!=Install&Tier!=Slow`): ModHost 35 of 35, Data 1,329 of 1,329, Sim 6,070 of 6,071 (1 skipped).
- Builds `--no-incremental`: sln and Godot 0 warnings, 0 errors.
