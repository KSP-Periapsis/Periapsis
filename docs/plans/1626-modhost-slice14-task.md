# 1626 task: modhost slice 14

Plan: `1626-modhost-slice14.md`. Branch `1626-modhost-slice14` from `origin/experimental-native-modssupport`.

## Steps
- [x] `EditorLogic.ship`: `ExternalEditorCraft`/`ExternalEditorCraftPart` (`FromDraft`), `IExternalModuleProvider.SupplyEditorCraft`, `NativeModuleProvider.SupplyEditorCraft`
      (`EditorShipParts`), `ExternalSceneHost.CraftSource` (rebuild at most every 0.5 s on a draft change), `Boot.EditorCraftVersion`/`EditorCraftForMods`.
- [x] Scenes: tracking station (`Boot.Tracking` enter/leave, `ModSceneStation`), main menu (`BootFlow.ModMenu.cs`, after a return from a game).
- [x] Census items: `Stubs/UnityEngine.CoreModule/Curves.cs` (AnimationCurve, Keyframe, Gradient, Matrix4x4, SystemInfo), `UnityEvent<T0,T1>`, `Stubs/Assembly-CSharp/StockParts.cs`
      (ModuleActiveRadiator, ModuleDeployableSolarPanel, ModuleGenerator, ModuleResourceIntake, KerbalEVA, ActionGroupList, QuaternionD, PartResourceDefinitionList,
      StringBuilderCache, LoadingSystem, FlightDriver, PatchedConicSolver, ExpansionsLoader, MapObject, ...), `PartResource` (flowState property, info field,
      FlowMode), `BaseConverter.lastTimeFactor`, field shapes (`GeeASL`, `partTransform`, `currentCameraMode`), Orbit/Vessel/CelestialBody/FlightCtrlState members.
- [x] `PartLoader` filled from the database's PART nodes; facility levels (`SupplyFacilityLevels`, `Boot.SupplyModFacilityLevels`).
- [x] Unloaded vessels' saved parts carry resources (`ExternalUnloadedPart.Resources`, session, provider; amounts follow without a rebuild).
- [x] DBS window height: the root's vertical size fitter over its layout group sets the window height (`CanvasUiRecorder.Window`).
- [x] Tests: `EditorShipTests` (4, install), `StandInCurveTests` (4, quick), `ModBundleTests` content check; harness `-mods-scene-toolbar` extended.
- [x] Census before/after; plan Outcome; `modhost/README.md`; `docs/00-project-plan.md`.

## Runs
| Run | Result |
|---|---|
| Census, 27 corpus DLLs | game refs 7,851 to **8,211 of 10,397**; types 3,275 to **3,282 of 3,348**; methods 18,370 of 20,778 to **18,703 of 20,831**; missing 2,145 to **1,937** |
| Modhost tests with the corpus (`PERIAPSIS_MOD_CORPUS=KSP-modtest`) | **69 of 69 passed**, 0 failed |
| Quick tier (`Tier!=Install&Tier!=Slow`, install set) | ModHost **27 of 27**, Data **1,329 of 1,329**, Sim **6,067 of 6,068** (1 skipped), 0 failed |
| Harness `editor-part-mods -mods-scene-toolbar` (DBS) | passed, 0 failures; images 14 of 14; DBS window lowest control 396 in 401; station scene TrackingStation, back SpaceCentre; craft given 1 time (empty draft, 0 of 0) |
| Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, `--no-incremental` | 0 warnings, 0 errors |

Harness: background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, install `KSP-modtest`, temporary saves and settings
under `C:/tmp/w1626h` (removed afterwards); no owner game touched. Not verified: the main menu layer in the head (no harness drives a return to the menu with
the layer on; the provider side is tested), the editor ship from a non-empty draft in the head (the unit test covers 3 parts).
