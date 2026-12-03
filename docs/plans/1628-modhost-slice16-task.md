# 1628 task: modhost slice 16

Plan: `1628-modhost-slice16.md`. Branch `1628-modhost-slice16` from `origin/experimental-native-modssupport`.

## Steps
- [x] SCANsat map painted: `PQSSurfaceObject.SurfaceObjectName` a property, `ResourceGameSettings.Seed`, `Texture2D.GetPixelBilinear`; bundle scripts looked up in
      the latest load context first (`BundlePrefabs.CurrentModAssemblies`, set by `NativeModLoader.Load`).
- [x] SCANsat window width: measured widths of layout groups without text (`CanvasUiRecorder.MeasuredWidth`), a root's horizontal fitter applied.
- [x] Flight band: two placeholder fields before `SurveyWaypointParameter.flightBand` (SCANsat takes the third non-public field).
- [x] Scene-owned windows: toolbar torn down right after the scene load request; mod-made roots not kept are destroyed (`NativeModuleProvider.DestroySceneObjects`).
- [x] Test NullReferenceException: bodies supplied in `ModScenarioTests` (`ModBundleTests.SupplyBodies`), exceptions asserted.
- [x] SystemHeat height: the box around a fitter root without a group and its children (`CanvasUiRecorder.ChildBox`); a group's min height a floor.
- [x] Census items: celestial body, orbit timing, GL and drawing, ModuleManager loader (`Stubs/Assembly-CSharp/GameLoading.cs`, `Stubs/UnityEngine.CoreModule/Drawing.cs`),
      SCANsat's remaining members.
- [x] Tests: `StandInOrbitTests` (timing, true anomaly, state vectors, repeating invoke), `ModBundleTests` (map picture, window width, DBS window closes, flight band
      field index, SystemHeat holds its rows), `ModScenarioTests` (no exceptions).
- [x] Harness: `editor-part-mods -mods-scene-toolbar` checks the DBS window closed with the editor and SCANsat's map painted and fitted.

## Runs
| Run | Result |
|---|---|
| Census, 27 corpus DLLs | game refs 8,533 to **8,707 of 10,397**; types **3,289 of 3,348**; methods **19,127 of 20,906**; missing 1,702 to **1,562** |
| Modhost tests with the corpus (`PERIAPSIS_MOD_CORPUS=KSP-modtest`) | **76 of 76 passed**, 0 failed |
| Quick tier (`Tier!=Install&Tier!=Slow`, install set) | ModHost **31 of 31**, Data **1,329 of 1,329**, Sim **6,067 of 6,068** (1 skipped), 0 failed (Sim took 34 min on the shared machine) |
| Harness `editor-part-mods -mods-scene-toolbar` (DBS + SCANsat, Kerbal X loaded) | passed, 0 failures; ship 73 of 73 parts; DBS window lowest control 396 in 401, closed in the space centre (0 windows); SCANsat 2 map pictures, 258 colours, content 838 in 842; only exceptions: the binary formatter's (7 lines) |
| Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, `--no-incremental` | 0 warnings, 0 errors |

Harness: background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, install `KSP-modtest`, temporary saves and settings under
`C:/tmp/w1628h` (removed afterwards); no owner game touched. Not verified: SCANsat's map colours over real terrain (no height data through the layer); a flight with
SCANsat; ModuleManager's loader run through the layer.
