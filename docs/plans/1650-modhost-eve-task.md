# 1650 task: the visual enhancements mod's clouds and night lights

Plan: `1650-modhost-eve.md`. Branch `1650-modhost-eve` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Census of the 11 DLLs (`ModLoadCensusTests` with `PERIAPSIS_CENSUS_OUT`); decision recorded (read natively, option b).
- [x] Core hook `data/Scene/BodyOverlays.cs`: `BodyCloudLayer`, `BodyCityLights`, `IBodyOverlaySource`, `BodyOverlays` (worker read, `TryGet`); started
      from `BodyElevationCatalog.Load`.
- [x] Mod project `mods/EVE/Sim` (`Periapsis.Mod.EVE`, in `mods/Mods.props` and the solution): `EveOverlays` (config nodes, DDS and PNG textures, cube
      bake, orientation), `PngImage` (the stand-in PNG reader, copied).
- [x] Godot: `BodyOverlayNodes` (cloud and light shells, shaders), attached in `BodyNodes` (flight) and `MapView` (map); `SunLight.Latest` gives the
      night side's light.
- [x] Tests `tests/Periapsis.Sim.Tests/EveOverlayTests.cs`: cube bake and colour rule (fixture); every layer, cube orientation measured, two-half layout
      measured (corpus, `Tier=Install`).
- [x] Compatibility notes for `EnvironmentalVisualEnhancements` and `BoulderCo` (replacing plan 1648's placeholders), `docs/43` regenerated,
      `modhost/README.md` note.
- [x] Harness PNGs (atmosphere day/night, map, tracking).

## Runs
- Quick tier (corpus set, after the rebase on plan 1648): ModHost **36 of 36**, Sim **6,076 of 6,076**, Data **1,326 of 1,329** (the 3 failures
  are `PatchOracle669Tests` against the copy's rewritten patch cache, which this plan does not read; backlog `patch-oracle-corpus-cache.md`).
- Targeted: `EveOverlayTests` + `ModCompatibilityDocTests` 11 of 11 with the corpus; `ModLoadCensusTests` 2 of 2.
- Builds `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings.
