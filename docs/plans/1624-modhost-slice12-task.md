# 1624 task: modhost slice 12

Plan: `1624-modhost-slice12.md`. Branch `1624-modhost-slice12` from `origin/experimental-native-modssupport`.

## Steps
- [x] Curves: stand-in vs `HermiteCurve` on the same keys (`StandInApiTests`); the mod's curve construction read from its published source; port fixes written
      to `backlog/near-future-isp-curve-tangents.md` for `main` (no sim curve change here).
- [x] Vessel modules: `NativeModLoader.VesselModules`, `NativeWorld.AttachVesselModules`; `BaseFieldList.GetValue(string)`, `PartResourceList.Get(string)`;
      `VesselModuleTests`.
- [x] Scene bodies and air: `IExternalModuleProvider.SupplySceneBodies`/`SupplyAtmosphere`, `sim/World/ExternalSceneBodies.cs`, session and Godot
      `Boot.SupplyModSceneBodies`; harness `-mods-scene-toolbar` checks the bodies and a sea-level pressure.
- [x] Canvas: images, bundle sprites with texture and rect, fitters, masks/scroll rects, wheel scrolling, destroy detaches; `CanvasLayoutTests`.
- [x] Census items: `ConfigNodeText.cs`, `Texture2D`, `HighLogic.UISkin`/`SaveFolder`, `MapView`, `PlanetariumCamera`, `PostScreenMessage(ScreenMessage)`.
- [x] Census before/after; plan Outcome; `modhost/README.md`; `docs/00-project-plan.md`.

## Runs
| Run | Result |
|---|---|
| Census, 27 corpus DLLs | game refs 7,192 to **7,343 of 10,397**; types 3,220 of 3,348 (unchanged); methods 17,357 to **17,466 of 19,988**; missing 2,444 to 2,383 |
| Modhost tests with the corpus (`PERIAPSIS_MOD_CORPUS`) | **51 of 51** (42 before + 9 new: `VesselModuleTests` 2, `CanvasLayoutTests` 3, `StandInApiTests` 4). A first run failed `ModBundleTests.Dynamic_battery_storage_window_opens_from_its_bundle` (labels at x 216 in a 200-wide window): fitting the window itself stopped the small-window enlargement; the window is now not fitted, a fitter only grows, and a group's preferred size is used for heights only [H] |
| Quick tier (`Tier!=Install&Tier!=Slow`) | ModHost 17 of 17, Data 1,325 of 1,329 (4 skipped); Sim: the solution run's test host crashed after 3,301 tests (13 min, machine shared with other runs, no failing test named); rerun of Sim alone with `PERIAPSIS_KSP_INSTALL` set: **6,067 of 6,068** (1 skipped), 0 failed |
| Harness `editor-part-mods -mods-scene-toolbar` (Dynamic Battery Storage) | 0 failures; new checks pass: the editor scene's provider has the system's 17 bodies (e.g. `Kerbin:101.32`, `Eve:506.62` kPa) and a body with air reads a sea-level pressure; `DBSToolbar` window drawn (`editor-mod-window.png`) |
| Harness `science -science-script dmagic` (DMagic + Near Future Electrical) | **24 of 24** checks |
| Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, `--no-incremental` | 0 warnings, 0 errors |

All harness runs background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, install `KSP-modtest`, temporary saves and
settings under `C:/tmp/w1624h*` (removed afterwards); no owner game was touched.
