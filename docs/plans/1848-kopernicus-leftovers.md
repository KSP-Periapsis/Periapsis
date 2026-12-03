# 1848: Kopernicus and EVE leftovers from plan 1845

**Status:** on branch `1848-kopernicus-leftovers` (based on `1845-kopernicus-prefab`). Committed, not pushed, not merged.

## Problem

Plan 1845 left five exception groups open (`docs/plans/1845-kopernicus-prefab.md`, "Open"): the terrain-detail control's
`displayStringValue` field, `Vector3.ToString(string)` (Kopernicus `TweakShadowCascades.Init`), `RuntimeUtility.Awake`
(InvalidProgramException), `RuntimeUtility.Start` / `RemoveUnselectableObjects` (NullReference), and EVE `GlobalEVEManager`
(ArgumentNull).

## Cause and fix

Method bodies were decoded from the mod DLLs (`C:\tmp\p1848-il`, a throwaway reader over `System.Reflection.Metadata`; no game
assembly loaded) and each member reference compared with the stand-in.

- **`SettingsTerrainDetail.displayStringValue` (10):** `UpdatePresetNames` stores the flag and the captions as instance fields
  (`stfld`), and the stand-in had neither. Added `displayStringValue` (bool) and `stringValues` (string[]).
- **`Vector3.ToString(string)` (2) and `QualitySettings.shadowCascade4Split` (missing in the same method):** added the format overload
  (invariant culture, per component) and the split property (kept, not applied, default split [H]).
- **`RuntimeUtility.Awake` InvalidProgramException (1):** the IL reads `KbApp_PlanetParameters.CallbackAfterActivate` with `ldsfld` (a
  static field) and builds it with `ldftn` from a two-argument instance method. The stand-in had an instance field and a
  no-argument delegate. Now a static field of `bool (KbApp_PlanetParameters, MapObject)`.
- **`RuntimeUtility.Start` / `RemoveUnselectableObjects` NullReference (1):** `PlanetariumCamera.fetch` was null until a map
  was opened, and the method reads its `targets`. The host now makes the map camera (`MapView.MapCamera`) when the planetary system
  spawns, as the stock game has it from loading.
- **EVE `GlobalEVEManager.Awake` / `Setup` ArgumentNull (3):** the IL gathers the managers only when `HighLogic.LoadedScene` is
  `LOADING` (value 0) and the list is empty. The host ran the instantly-started addons with the scene read as the main menu (plan
  1627), so the list stayed null. The scene now reads `LOADING` while those addons are made (their Awake runs inside
  `AddComponent`); the menu scene is restored before their Start and coroutines run, as before.

## Tests

`modhost/Tests/KopernicusStandInTests.cs` gains four (17 in the class):
`Vector3_ToString_with_a_format_*` (invariant culture), `KbApp_PlanetParameters_callback_is_a_static_field_*` (static field,
delegate `Invoke` shape), `SettingsTerrainDetail_has_the_instance_fields_*` (field kinds and round trip),
`QualitySettings_shadowCascade4Split_*`, and `MapView_MapCamera_is_the_planetarium_camera_fetch_*`.

Targeted run (`--filter FullyQualifiedName~KopernicusStandInTests|FullyQualifiedName~StockSystemPrefabTests`, with
`PERIAPSIS_KSP_INSTALL`): 24 passed, 0 failed. The one xUnit2013 warning there (`StockSystemPrefabTests.cs(124)`) predates this plan.

Solution quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): three
`Passed!` lines, 0 failed: Native 162, Data 1,335, Sim 6,188 (1 skipped: `ModCompatibilityDocTests`, not from this plan). 0 compiler
warnings in that build.

Build: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors, before and after.

## Harness: `-harness launch`, native host, `-mod-log info`, install `KSP-modtest`, the brief's mod list

Run 1 (`C:\tmp\p1848-run-b1`, unchanged branch) and run 2 (`C:\tmp\p1848-run-b2`, this branch). Counts are the log's exception
headers and `modExceptions.top`.

| group (mod, method, exception) | run 1 (before) | run 2 (after) |
|---|---|---|
| Kopernicus `RuntimeUtility.LateUpdate` / `UpdatePresetNames`, MissingFieldException (`displayStringValue`) | 10 | 0 |
| Kopernicus `RuntimeUtility.LateUpdate` / `ApplyMapTargetPatches`, TypeLoadException (`UnityEngine.UnityException` is not in the stand-in) | 0 (masked) | 10 |
| Kopernicus `ShadowMan.DelayedInit` / `TweakShadowCascades.Init`, MissingMethodException (`Vector3.ToString(string)`) | 2 | 0 |
| Kopernicus `ShadowMan.DelayedInit` / `SetShadows`, MissingFieldException (`PQS.meshCastShadows`) | 0 (masked) | 2 |
| Kopernicus `RuntimeUtility.Awake`, InvalidProgramException | 1 | 0 |
| Kopernicus `RuntimeUtility.Start` / `RemoveUnselectableObjects`, NullReferenceException | 1 | 0 |
| Kopernicus `RuntimeUtility.Start` / `ApplyLaunchSitePatches`, MissingMethodException (`PSystemSetup.RemoveLaunchSite`) | 0 (masked) | 1 |
| Kopernicus `RuntimeUtility.OnLevelLoaded`, TypeLoadException | 0 (masked) | 1 |
| EVE `GlobalEVEManager.Awake` / `Setup`, ArgumentNullException | 3 | 0 |
| EVE `GetManagers`, logged TypeLoad of `UnityEngine.UnityException` (a logged line from the mod, not a counted exception) | 0 | many (log only) |

**modExceptions total:** 174 before, 170 after (the Kopernicus and EVE counts above net to -6 in the total; the remaining
differences are the TweakScale/Restock groups, which this plan does not touch and which vary with what the earlier groups let run).

## Open, and why they stop here

1. Kopernicus `ApplyMapTargetPatches` (10 per launch): `UnityEngine.UnityException` is not in the stand-in, and it was masked by
   the field fix. Next step: add the type (the map-target patch reads it) and re-run.
2. Kopernicus `ShadowMan.SetShadows` (2): `PQS.meshCastShadows` field missing on the stand-in terrain type.
3. Kopernicus `ApplyLaunchSitePatches` (1): `PSystemSetup.RemoveLaunchSite(string)` missing.
4. Kopernicus `OnLevelLoaded` (1): TypeLoadException on a scene-load path, not traced.
5. Kopernicus `ShadowMan.OnDestroy` (1): `UnityExtensions.DestroyComponent<T>` MissingMethodException, not traced.
6. EVE: `UnityEngine.UnityException` again, logged by `GetManagers` for each assembly it cannot load (log only).
7. FAR `FARVesselAero.FixedUpdate` (1) and the TweakScale/Restock groups: untouched by this plan.

## Process notes

- Run 1 used `--headless` by mistake in a first attempt; it was stopped before reporting and not counted.
- Other agents' Godot processes (`p1849-ts`) shared the machine; they were left alone.
- The first run was moved to the background by the shell tool after 180 s; its completion was awaited, not polled.
