# 1620 task: modhost native DLL layer, slice 9

Plan: `1620-modhost-slice9.md`. Done by one delegated agent on the experimental branch.

## Steps
- [x] `NativeLoadCensus` (runtime) and `ModLoadCensusTests` (corpus): every DLL's types, compiled methods and stand-in references with denominators; the missing members ranked by DLL count.
- [x] Stand-ins picked from the census: `AssemblyLoader` (field `loadedAssemblies`, `LoadedAssembyList`, `LoadedAssembly`), `UrlDir.UrlConfig` and `GameDatabase.GetConfigs`/`GetConfigNodes`/`ExistsConfigNode`, `KSPUtil.ApplicationRootPath`, `Vector3d` maths, `Vector2d`, `Vector2` to `Vector3` on `Vector2`, `Color32`, `Vector4`, `Sprite`, `Screen`, `Random`, `Debug` context overloads, `KSPAssembly` with revision, 20 `GameEvents`, `EditorLogic`/`ShipConstruct`, `IPersistenceLoad`/`Save`, `UniLinq`, `DictionaryValueList` members.
- [x] Fourth mod against the port: Near Future Spacecraft's `ModuleAdvancedColorChanger` from NearFutureUtils.dll (`NearFutureColorChangerFromDllTests`); materials of model objects declare the part shaders' colour properties.
- [x] Scenes: `IExternalModuleProvider.EnterScene`/`SceneStep`/`ToolbarHover`/`SaveScenarios`/`LoadScenarios`, `ExternalScene`; provider ends and starts scenes (addons, toolbar, scenario modules); the flight's first step enters the flight scene; composite startup values -4/-5 from the corpus.
- [x] Scenario modules: `[KSPScenario]` classes registered, made per scene, `OnLoad`/`OnSave`; `GameFolder.Read/WriteExternalScenarios` (`modscenarios.cfg`); DMagic's `DMScienceScenario` round trip (`ModScenarioTests`).
- [x] Godot: `ExternalSceneHost` (hub and editor), `Boot.ModScenes.cs`; tool rail hover callbacks; harness `editor-part-mods -mods-scene-toolbar`.
- [x] Tests `ModScenesTests` (2, fixture mod), `ModScenarioTests` (3), `ModLoadCensusTests`, `NearFutureColorChangerFromDllTests`.

## Runs
(Filled in by plan 1621: this section and the plan's Outcome pointed at each other, and neither held the test-run numbers.)

| Run | Result |
|---|---|
| Census (`ModLoadCensusTests`, corpus) before the new stand-ins | DLLs 27 of 27; types 3,156 of 3,348; methods compiled 14,556 of 18,475; stand-in references 5,545 of 9,906; 2,853 distinct missing |
| Census after | types 3,183 of 3,348; methods 15,331 of 18,885; stand-in references 6,031 of 9,906; 2,709 distinct missing (re-measured by plan 1621 on the 1620 commit: the same) |
| Fourth mod (`NearFutureColorChangerFromDllTests`) | DLL equals the port to 4 decimals at 8 of 8 samples (0.2 s apart over 1.6 s); 0 exceptions |
| Scenes and scenarios (`ModScenesTests` 2, `ModScenarioTests` 3) | 5 of 5 pass; DMagic's scenario round trip: count 1, base 5, subject value 1, science 4, cap 10 |
| Modhost tests with the corpus | 34 of 34 (27 before) |
| Harness `science -science-script dmagic` (both mods, layer on) | 24 of 24 checks |
| Harness `editor-part-mods -mods-scene-toolbar` (Dynamic Battery Storage) | 0 failures; editor 3 addons, 1 button |
| Quick tier, warnings | not recorded by plan 1620; plan 1621 records them for the branch that contains 1620 (`1621-modhost-slice10.md`) |
