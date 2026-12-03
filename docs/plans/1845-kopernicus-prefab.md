# 1845: Kopernicus stand-in system prefab, and the next exception groups

**Status:** on branch `1845-kopernicus-prefab` (based on `1842-kopernicus-zoom`). Committed, not pushed, not merged.

## Problem

Plan 1842 left `Kopernicus.Templates`' static constructor throwing (10 per launch). It reads `Injector.StockSystemPrefab.rootBody` and
`Utility.FindBody(root, "Jool").scaledVersion`, and `Injector.StockSystemPrefab` is only set in `Injector.Awake`, which ran at the first game
scene's `PSystemSpawn`, after the main menu had already read it. The host also owned no prefab (`PSystemManager.systemPrefab` null).

## Fix

- `modhost/Runtime/StockSystemPrefab.cs` (new): builds the `PSystem` / `PSystemBody` tree from the install's body catalogue
  (`BodyCatalogue.BuildFromInstall`, parents resolved). Each body's `celestialBody` is the host's stand-in body (`NativeWorld.Body`),
  `scaledVersion` is an object with a `MeshFilter`. `pqsVersion` and `orbitDriver` stay null. `OrderForTree` puts the root first and
  each body after its parent; a body whose parent is not listed hangs under the root. `MakeStockCameras` makes plain cameras named
  `Camera 00`, `Camera 01`, `Camera ScaledSpace` and `Landscape Camera` (the names `ShadowMan.SetupMainCameras` looks up; nothing in the host
  reads `Camera.allCameras`).
- `NativeModuleProvider.SpawnPSystem(world)`: the `PSystemSpawn` block moved out of the first game scene into a method that runs during host
  loading, after the loading frames and before the main-menu addons start. It resets `PSystemManager`, sets `systemPrefab` first, makes the
  stock cameras, then starts the spawn addons as before. The game-scene path no longer spawns.
- `NativeModuleProvider.StockDataInstallRoot` (optional, default null): the install root the body catalogue is read from. Null means the
  install root given to the constructor (the game). The five tests whose fixture copies hold only `GameData` set it to `StockInstall.Root`
  and return early when no reference install is named.
- Stubs added so the next groups resolve their members: `QualitySettings.shadowProjection` / `shadowDistance` and `ShadowProjection`;
  `GraphicsSettings`, `BuiltinShaderType`, `BuiltinShaderMode`; `PQSMod_QuadMeshColliders`; `KSP.UI.Screens.Settings.Controls.SettingsTerrainDetail`.

## Tests

`modhost/Tests/StockSystemPrefabTests.cs` (7): `OrderForTree` root-first and parent-first; unknown parent under the root; the tree holds every
body and a `Utility.FindBody`-shaped walk finds `Jool` and its children; each body's `scaledVersion` has a `MeshFilter` and no planet surface;
the stand-in index follows `NativeWorld.Body`; `MakeStockCameras` names each camera once.

`modhost/Tests/ModScenesTests.cs`, `ModAutopilotTests.cs` (3 tests), `BodyNumberingTests.cs`: set `StockDataInstallRoot` and return early
when `StockInstall.Root` is null.

Modhost native suite with `PERIAPSIS_KSP_INSTALL` set: 171 passed, 0 failed, 128 skipped (install tier). Before this plan 175 total were
reported in the 1842 table for the harness, not the test suite.

## Harness: `-harness launch`, native host, `-mod-log info`, install `KSP-modtest`, the brief's mod list

Groups from the 1842 table (run 4) and from the run-3 log of this branch (the harness digest JSON was not written in the output folder, so the
mod-exception total was not re-read; the table counts are the log's exception headers).

| group (mod, method, exception) | 1842 run 4 | 1845 run 3 |
|---|---|---|
| Kopernicus `Templates` static constructor, TypeInitializationException (via `RuntimeUtility.LateUpdate` / `Force3DRendering`) | 10 | 0 |
| Kopernicus `RuntimeUtility.LateUpdate` / `UpdatePresetNames`, MissingFieldException (`SettingsTerrainDetail.displayStringValue`), muted after 10 frames | 0 | 10 |
| Kopernicus `ShadowMan.DelayedInit` / `SetShadows`, MissingMethodException | 1 | 0 |
| Kopernicus `ShadowMan.DelayedInit` / `SetupMainCameras`, NoMatchException | 2 | 0 |
| Kopernicus `ShadowMan.Init` / `TweakShadowCascades.Init`, MissingMethodException (`Vector3.ToString(string)`) | 0 | 2 |
| Kopernicus `RuntimeUtility.Awake`, InvalidProgramException | 1 | 1 |
| Kopernicus `RuntimeUtility.Start` / `RemoveUnselectableObjects` | 1 (TypeInit) | 1 (NullReference) |
| Kopernicus `MainMenuFixer.Awake` / `Start` | 2 (TypeInit) | not re-counted |
| EVE `GlobalEVEManager.Awake` / `Setup`, ArgumentNullException | 3 | 3 |
| FerramAerospaceResearch `FARVesselAero`, NullReferenceException | 1 | 7 log lines naming it (not re-counted as exceptions) |

Run 3 with the new `SettingsTerrainDetail` and `PQSMod_QuadMeshColliders` stubs: `Injector.Awake` now runs during loading and its
`StandardizePhysicsMaterial` no longer throws on the missing type.

The whole-launch total (`modExceptions.total`, 175 before) was not measured for run 3.

## Open, and why they stop here

1. `SettingsTerrainDetail.displayStringValue` (10): a missing field on the stand-in control. Adding the field is the next step; not verified.
2. `TweakShadowCascades.Init` (2): `UnityEngine.Vector3.ToString(string)` is missing from the stand-in `Vector3`. Not added.
3. `RuntimeUtility.Awake` InvalidProgramException (1): still open. Checked and matching the stubs: `GameEvents.onProtoVesselLoad` and
   `onProtoVesselSave` (`EventData<FromToAction<ProtoVessel, ConfigNode>>`), `onLevelWasLoaded`, `onGameSceneLoadRequested`,
   `OnMapEntered`, `SceneManager.sceneLoaded`, `Object.DontDestroyOnLoad`. Not checked: `KbApp_PlanetParameters.CallbackAfterActivate`
   (no stub class) and the `Logger` / `CompatibilityChecker` calls. A method-body IL comparison is needed.
4. `RemoveUnselectableObjects` NullReference (1): a null object in the stand-in scene; not traced.
5. EVE `GlobalEVEManager.Setup` (3) and FAR `FARVesselAero` (7 log lines): unchanged from plan 1842.

## Process notes

- The first harness launch failed before the harness started: the Godot C# assembly was not built. `dotnet build godot/Periapsis.Godot.csproj`
  fixed it; the relaunch is run 2.
- Runs 2 and 3 were launched in the background by the shell tool, which moved them after 180 s. Run 3 is the one the table reads.
- A third `-harness launch` run was not made after run 3 (the 10-minute cap).
- The `Godot` process `32260` on this machine was not started by this plan and was left running.
