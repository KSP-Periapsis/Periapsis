# Plan 2154: the stand-in gaps behind the Kopernicus window, the PQS wrapper exceptions and "ShadowMan instance already existed?"

Branch `2154-kopernicus-window` (from `origin/main` eb25afa6). Not pushed.

**Fixes:** the known-bugs entries "Kopernicus: ShadowMan instance already existed? at the space centre (plan 2016)" (deleted) and "Kopernicus warning window stays over the flight under the native host (found by plan 2094)" (deleted; see Findings for what could and could not be reproduced).

## Problem

1. A Kopernicus warning window stayed over the flight on a pad launch; the log showed `Kopernicus.Templates` throwing in its type initializer and `PQS.relativeTargetPosition` missing from the stand-ins (plan 2094).
2. `[ShadowMan][Error] ShadowMan instance already existed?` once per boot (plan 2016).
3. The owner's other runs showed PQSManager exceptions.

## Findings

- **`PQSManager.PQSWrapper.Update` is not Kopernicus.** `PQSManager.dll` belongs to the visual enhancements mod (EVE; IL read with `docs/analysis-tools/modil`). Its `PQSWrapper` is a `PQS` subclass: `Apply` stores a `Vector3d` in `PQS.relativeTargetPosition` and `Update` stores the same field and `PQS.target` (the flight camera's target). The stand-in `PQS` had neither field, so every `Update` threw `MissingFieldException` (10 times, then the host muted the type). That is item 3 and the `relativeTargetPosition` half of item 1. Standard list, pad-idle: 10 exceptions before, 0 after; hub: 11 log lines before, 0 after.
- **ShadowMan's second Awake.** `ShadowMan` is an every-scene addon whose `Awake` logs the error and destroys the old instance when its static `instance` is still alive, then sets it again when the scene is the menu, space centre, tracking station or flight. The staged load makes the main menu's addons (`menuAddons`, kept in `_sceneAddons`) before any scene is entered, but `EnterScene` ends the scene before only when `_scene` is set or a flight started, and the load never sets `_scene`. So the first scene entered (a pad launch goes straight to the flight; a new game goes to the space centre) made its own addons while the menu's were alive. The original destroys every non-kept addon of the scene before when a scene loads.
- **The `Kopernicus.Templates` type-initializer failure and the window did not reproduce.** Pad-idle and hub runs on the owner's modded install with the standard list log no `TypeInitializationException`, no `Kopernicus.Templates` line and no Kopernicus dialog (the harness JSON lists no open dialog; the picture shows none). The chain recorded in plan 2016 (the injector stops at `ApplyHarmonyPatches` before the stock system prefab is copied, so the `Templates` constructor reads no "Jool" node) was closed by plan 2016's `CreateClassProcessor`; this install's Kopernicus has `ApplyHarmonyPatches` and `Templates` is read through plan 1845's prefab. Which Kopernicus dialog it was is not known (the corpus has four spawn sites: the compatibility checker, the modular-scatter and city "Poof"/"DANGER" dialogs, and the solar-panel manual tracking), so the entry's remaining claim is not kept as an open bug: it names two failures, one fixed here and one that no longer happens.

## Change

- `modhost/Stubs/Assembly-CSharp/KopernicusBodyMembers.cs`: `PQS.relativeTargetPosition` (`Vector3d`) and `PQS.target` (`Transform`), kept, nothing reads them in the host.
- `modhost/Runtime/NativeModuleProvider.cs`, `EnterScene`: `EndLoadMenuAddons` destroys the main menu's addons that the staged load made (`_loadMenuAddons`, those no addon keeps with `DontDestroyOnLoad`) before the first scene makes its own. A first version ran the whole `EndScene` for them; that fixed ShadowMan but made MechJeb's `GuiUtils.CopyCompactSkin` throw a NullReferenceException in its first OnGUI (2 of 2 runs, 0 of 1 before), so only the addons go.
- Tests: `KopernicusStandInTests` (the two fields, by reflection and use), `ModScenesTests` (the staged load, then the space centre: the menu's every-scene addon is destroyed before the scene's own Awake; fixture addon `TestEverySceneAddon` in `Tests/TestMod`; `NativeRuntimeTests` picks the once-only fixture addon by name now). The scene test fails on the old code (no `EveryDestroy` in the trace) and passes now.

## Outcome

Harness, modded install with the standard list, `PERIAPSIS_MODHOST_NATIVE=1`, quality 0 (log line counts, one run each):

| Run | Before | After |
|---|---|---|
| pad-idle: `PQS.relativeTargetPosition` lines in the log | 12 | 0 |
| pad-idle: `ShadowMan instance already existed` | 1 | 0 |
| pad-idle: `modExceptions.total` | 12 | 2 (KSPBurst coroutine, Kopernicus settings button's OnDestroy; known-bugs) |
| pad-idle: `Templates`/`TypeInitialization` lines, open dialog in the JSON and picture | 0, none | 0, none |
| hub (space centre boot, new game): `relativeTargetPosition` / `ShadowMan instance` / `Templates` | 11 / 1 / 0 | 0 / 0 / 0 |
| hub: failed checks | 3 (pad click, runway click, Aeris 4A in the picker) | the same 3 |

Tests: quick tier 3 `Passed!` lines (Data 1395, Sim 6353 of 6354, modhost 665 passed, 8 skipped); the Kopernicus, planet-pack, EVE, scene, stock-prefab, runtime, changelog and Harmony classes with `PERIAPSIS_MOD_CORPUS` on the modded install: 232 passed. `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

Open: the `Kopernicus.Templates` failure and the window did not reproduce (see Findings); the settings button's OnDestroy line is in known-bugs.
