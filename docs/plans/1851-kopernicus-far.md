# 1851: Kopernicus and FAR leftovers on the local integration

**Status:** on branch `1851-kopernicus-far` (worktree `C:/tmp/p1851-int`, removed after the run). Committed locally, not pushed, not merged.
Base: `1847-mod-integration` (`707cea72`), with `1848-kopernicus-leftovers` merged `--no-ff` (it carries `1845-kopernicus-prefab`).

## Merge

- `1848-kopernicus-leftovers` merged clean (no textual conflicts; 13 files). Its stand-ins were not duplicated by the merge, so no copy was dropped.
- Build after the merge: `dotnet build Periapsis.sln --no-incremental` 2 warnings (`KopernicusStandInTests.cs(49)` CS8600 and `StockSystemPrefabTests.cs(124)` xUnit2013, both from 1848). Fixed: the test passes `""` for "no install root" and uses `Assert.Single`. Result: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Digest, measured with `-harness launch`

Command: the brief's (modtest install, the 60-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy --log-file`, fresh `-saves`, temporary `-content-settings`, TEMP and TMP in the run folder). Runs in `C:/tmp/p1851-run1` to `run6`.

| run | state | `modExceptions.total` |
|---|---|---|
| 1 | merged (1847 + 1848), before this plan's stand-in fixes | **24** (1847 alone was 27) |
| 6 | final | **21** |

Altitude at 30 s of simulated flight: **4,029.3 m** (`altitudeEndMetres` 4029.31; stage 6), the same in every run.

Final digest (run 6), by count:

| n | group |
|---|---|
| 10 | Kopernicus `RuntimeUtility.LateUpdate` / `ApplyOrbitIconCustomization`, MissingFieldException `MapObject.uiNode` |
| 2 | engine coroutine `ShadowMan.DelayedInit` / `Utils.FixSunsCoronaRenderQueue`, NullReferenceException |
| 1 | Kopernicus `RuntimeUtility.Start` / `ApplyOrbitPatches`, MissingMethodException `Orbit.Init()` |
| 1 | KSPTextureLoader `DebugMenuScreen.Start`, TypeLoadException `DebugScreenSpawner` |
| 1 | engine tick / `RuntimeUtility.PatchStarReferences`, MissingFieldException `PQSMod_MaterialSetDirection.target` (and `PSystem.systemName`, log only) |
| 1 | `RuntimeUtility.FixFlags` (coroutine), NullReferenceException (no `KSC` PQSCity child on the home body's stand-in terrain) |
| 1 | FAR `FARVesselAero.FixedUpdate` to `VesselUpdate`, NullReferenceException in `KSPCommunityFixes` `HasModuleImplementingFast` (see Open) |
| 4 | TweakScale and TweakScaleCompanion sanity-check coroutines, NullReferenceException (not in this plan) |

## What was fixed, and why each failure was what it was

The 1848 plan named five causes; the run showed what sat behind them.

- **Templates NRE masked the UnityException item.** Kopernicus's `Templates` constructor read `Injector.StockSystemPrefab`, which the Injector's Awake sets only after its pre-patch pass; that pass threw MissingFieldException on `PQSMod_VertexHeightMap.heightMap`, so the Templates read null (10 exceptions a run through `Force3DRendering`). Added the four fields (`heightMap` is a `MapSO`). Templates now builds.
- **`UnityEngine.UnityException`:** the type load failure named in 1848 was `ApplyMapTargetPatches` reaching past the masked Templates error. Added the type (same three constructors). The `UnityException` TypeLoad count went from 6 log lines (the EVE manager's `GetManagers`) to 0. The map patch now fails later, on `MapContextMenu`, then `OrbitDriver.Targetable`; both are added (the menu's option types are a namespace, `KSP.UI.Screens.Mapview.MapContextMenuOptions`, as the IL names them). The patch now gets past its first map-target step and fails on `MapObject.uiNode` in the next patch.
- **`PQS.meshCastShadows`:** added with `meshRecieveShadows`. `ShadowMan.SetShadows` is no longer in the digest.
- **`PSystemSetup.RemoveLaunchSite`:** the mod's IL says `Boolean RemoveLaunchSite(String)`, not void (the first version of this fix, void, was refuted by run 2's MissingMethodException). Now a Boolean (true when the site was listed); the stock array is not edited, `LaunchSites` excludes removed sites. Gone from the digest.
- **`RuntimeUtility.OnLevelLoaded` TypeLoad:** it was `CallbackUtil` (Assembly-CSharp, `DelayedCallback(int, Callback)`), missing. Added (yields a frame per count, then calls back). The TypeLoad is gone.
- **`ShadowMan.OnDestroy` / `UnityExtensions.DestroyComponent<T>`:** the method was `GameObject.TryGetComponent<T>(out T)`, missing. Added. Gone from the digest.
- **FAR `HasModuleImplementingFast`:** not fixed (see Open).

Further members named by the runs, all added as stand-ins: `Vessel.orbitTargeter`, `Vector3d.SqrMagnitude`, `MusicLogic.fetch`, `SentinelMission.SentinelContract`, `Light.shadowBias`/`shadowNormalBias`/`shadowCustomResolution`, `PhysicMaterial.dynamicFriction`/`staticFriction`/`bounciness`/`frictionCombine`/`bounceCombine` (with the `PhysicMaterialCombine` enum), `Sun.sun`, `OrbitCastHit` (driver, renderer, `IScreenCaster`), `IScreenCaster`, `MapContextMenu.Create`, `MapContextMenuOptions.SetAsTarget`, `TimeOfDayAnimation`, `ScaledMovement`, `PQSMod_MaterialSetDirection`, `OrbitDriver.Targetable`, `PlanetariumCamera.initialTarget`, `CelestialBody.afg`. Each is a shape: values kept, nothing simulated.

## Tests

`modhost/Tests/KopernicusStandInTests.cs` gains twelve (class now 29, 17 of them from 1845 and 1848): UnityException keeps its message and inner exception; `CallbackUtil` calls back after the frames; `GameObject.TryGetComponent` reports and returns an added component; PQS shadow flags settable; `RemoveLaunchSite` removes from `LaunchSites` and keeps the stock array, and answers false for unknown or empty names; the Injector's `heightMap` field is a `MapSO`; `MapContextMenu.Create` keeps its options; `OrbitCastHit` is an `IScreenCaster` with `driver` and `or`; `Light.shadowBias`, `shadowNormalBias` and `PhysicMaterial.dynamicFriction`/`staticFriction` are settable; `Vector3d.SqrMagnitude` sums squares; `Vessel.orbitTargeter` and `MusicLogic.fetch` start empty.

Quick tier (`PERIAPSIS_KSP_INSTALL="<install>" dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`), final build: three `Passed!` lines: Native 212, Data 1,335, Sim 6,192 (1 skipped, `ModCompatibilityDocTests`). 0 failed. One earlier run had one Data failure (`ModSetTests.The_list_round_trips_through_text_argument_and_file`) that passed on rerun in isolation and in the next full run; not investigated further.

## Open (not fixed here)

1. **Kopernicus `RuntimeUtility.ApplyOrbitIconCustomization` (10 a run):** `MapObject.uiNode` is missing. The map patch now reaches it; the next iteration is that field and whatever the patch reads from it.
2. **FAR `HasModuleImplementingFast` NRE (1 a launch):** the mod's IL reads `part.cachedModules` and `part.modules`; the NRE is on a null `part`, which FAR passes as `vessel.rootPart`. The stand-in sets `loaded = true` in `NativeWorld.VesselFor` (line ~376) before the vessel's first part is added, and FAR's FixedUpdate runs in that window. A fix would be to set `loaded` only once the vessel has a root, which changes what other code sees before the first part; not done without a test pass on that change.
3. **`RuntimeUtility.FixFlags` NRE (1 a launch):** the stand-in home body has a terrain controller with no child named `KSC` of type `PQSCity`; Kopernicus then dereferences it. Needs a stand-in child (a stock PQSCity named `KSC`) under the home body's terrain.
4. **`ShadowMan.Utils.FixSunsCoronaRenderQueue` NRE (2 a launch):** the stand-in's `Sun` (`Sun.Instance`) is null here.
5. Other names in the log (not counted in the digest): `PlanetariumCamera.initialTarget` (added, not re-measured), `PhysicMaterialCombine` (added), `UniLinq.Enumerable.Reverse` (KSPBurst), `PSystem.systemName`, `Orbit.Init()`, `DebugScreenSpawner` (KSPTextureLoader's debug menu), `Kopernicus.log` in use by another process (one run, a shared logs folder).
6. TweakScale and TweakScaleCompanion sanity coroutines: NRE, not in this plan.

## Process notes

- Stand-in names came from the IL of the mods (the missing member's text in the log, checked against `Kopernicus.dll` member references with `docs/analysis-tools/modsigs`), and the public Kopernicus source for call sites only. The FAR source in the public repository does not contain `HasModuleImplementingFast`; its IL was read with a throwaway dumper in a scratch folder (not in the repo).
- One stale harness launch from a chain that failed to build was stopped (its two Godot processes killed by command line, not by name); it was not counted.
