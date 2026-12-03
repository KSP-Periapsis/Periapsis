# 1837: missing members in the `-harness launch` log (Kopernicus and stock engine members)

**Status:** on branch `1837-missing-members` (based on `1835-texloader-burst`). Committed, not pushed, not merged.

Continues plan 1835 (`docs/plans/1835-texloader-burst.md`), which left 82 missing-member and type-load lines from Kopernicus and stock engine
members outside KSPTextureLoader and KSPBurst.

## Method

- Run `-harness launch`, native host (`PERIAPSIS_MODHOST_NATIVE=1`), `-mod-log info`, `--max-fps 30 --audio-driver Dummy`, install `KSP-modtest`
  (not copied), `-mods` = every GameData entry except `Squad`, loose files included (`ModuleManager.4.2.3.dll`, `999_Scale_Redist.dll`).
- The members a mod binds to were read with the committed `docs/analysis-tools/modsigs` tool on `Kopernicus.dll` (metadata only). Call sites
  were checked by the stack in the log and, for `RuntimeUtility`, against Kopernicus's public source. Member signatures: an `M` line with
  `static` is static; `F` lines do not say.
- Each iteration: group the missing-member lines by member, add the stand-in in the file of its topic, rebuild the Godot head, run again.
  Stand-ins with behaviour the call sites need take the sim's value where one exists (`FlightGlobals.GetBodyByName` reads the sim's bodies);
  otherwise a plausible default marked `[H]` in its comment.

## Missing-member lines by member (run 1, before this plan)

| member | kind | lines in run 1 | stand-in (file) |
|---|---|---|---|
| `AtmosphereFromGround.planet` | field | 20 | `Assembly-CSharp/StockTypesLoadable.cs` (class now has the field) |
| `PQSCache.PresetList` | field | 16 | `Assembly-CSharp/CommunityFixes.cs` (nested preset-list types, static field) |
| `PlanetariumCamera.GetCameraTransform()` | method | 10 | `Assembly-CSharp/World.cs` |
| `PlanetariumCamera.minDistance` | field | 10 | `Assembly-CSharp/World.cs` |
| `GameSettings.TERRAIN_SHADER_QUALITY` | field | 10 | `Assembly-CSharp/GameMisc.cs` |
| `FlightGlobals.GetBodyByName(String)` | static method | 4 | `Assembly-CSharp/World.cs` (reads the sim's bodies) |
| `MainMenu` | type load | 2 | `Assembly-CSharp/StockTypesLoadable.cs` |
| `PSystemManager.systemPrefab` | field | 2 | `Assembly-CSharp/MissionControl.cs` |
| `GameEvents.onProtoVesselLoad` | field | 1 | `Assembly-CSharp/GameMisc.cs` |

The 82 lines that match the three exception names in run 1 are these member events and their echoes (the same exception printed with its
Kopernicus frame).

## Iterations (totals are `modExceptions.total` of the run's `harness-launch.json`)

| run | total exceptions | missing-member / type-load lines | what was added |
|---|---|---|---|
| 1 (baseline) | **256** | 82 | (the table above) |
| 2 | 221 | 68 | the nine members of run 1 (`PQSCache` preset list, `GetBodyByName`, `GetCameraTransform`, `minDistance`, `TERRAIN_SHADER_QUALITY`, `AtmosphereFromGround.planet`, `MainMenu`, `systemPrefab`, `onProtoVesselLoad`) |
| 3 | 202 | 32 | `Component.GetComponentsInChildren<T>(bool, List<T>)`, `GameSettings.SaveSettings()`, `PlanetariumCamera.targets`, `MapView.MapIsEnabled` setter, `PSystem.rootBody` (`PSystemBody`), `SpaceCenter`, `Rotato`, `ScenarioDiscoverableObjects`, `RenderSettings` type, `CelestialBody.hillSphere`, `GameEvents.onProtoVesselSave` |
| 4 | 177 | 4 | `SpaceCenter.Instance` as a static field, `RenderSettings.ambientLight`, `RDArchivesController`, `KbApp_PlanetParameters`, `GenericCascadingList`, `MaterialSetDirection`, `Game.RemoveProtoScenarioModule` (instance, not static) |
| 5 | 176 | 2 | `PQSMod_VertexHeightMap.heightMap`, `MapView.max3DlineDrawDist` (static), `CelestialBody.initialRotation` |
| 6 | **175** | **0** | `HarmonyLib.HarmonyTranspiler` attribute, `GameSettings.MAP_MAX_ORBIT_BEFORE_FORCE2D` |

The count stopped falling only because the list is empty; iteration 6 is the last run.

## What the stand-ins do (behaviour the call sites need)

- `FlightGlobals.GetBodyByName(name)`: the body whose `bodyName` is the name from the sim's bodies, else null (stock).
- `PlanetariumCamera.GetCameraTransform()`: one identity transform on a hidden object, made on first use. Kopernicus reads its position.
- `PQSCache.PresetList`: the selected preset is `"Default"` and the preset list is empty `[H]`. Kopernicus compares the name every frame.
- `SpaceCenter.Instance`: a hidden object made when the type is first used.
- `RenderSettings.ambientLight`: stored as set, so a mod reads back what it wrote.
- `Component.GetComponentsInChildren<T>(includeInactive, list)`: clears the list and fills it with the array overload's result.
- `Game.RemoveProtoScenarioModule(Type)`: the host keeps no scenario module list, so nothing is removed and it returns false `[H]`.
- `MapView.MapIsEnabled` setter, `GameSettings.SaveSettings()`: accepted and do nothing `[H]` (the head owns the map state and the settings file).
- Plain fields with a default (`minDistance` 10, `TERRAIN_SHADER_QUALITY` 1, `MAP_MAX_ORBIT_BEFORE_FORCE2D` 10, `max3DlineDrawDist` 1000,
  `hillSphere` infinite, `initialRotation` 0, `planet` null, `heightMap` null): marked `[H]` at the point they are declared.
- Types with no member modelled yet (`MainMenu`, `MainMenuEnvLogic`, `ScenarioDiscoverableObjects`, `MaterialSetDirection`, `RDArchivesController`,
  `KbApp_PlanetParameters`, `GenericCascadingList`, `RenderSettings`, `HarmonyTranspiler`): the type loads, nothing more.

## Tests

`modhost/Tests/KopernicusStandInTests.cs` (collection `NativeWorld`): the body lookup (a body added to the sim's list is found by name, an
unknown name gives null), the camera transform is one instance, the PQS preset list's defaults, the event names of `onProtoVesselLoad` and
`onProtoVesselSave`, the list overload of `GetComponentsInChildren`, `SpaceCenter.Instance` is made once, `PSystem.rootBody` is a body node with
no children, `RenderSettings.ambientLight` reads back, and `Game.RemoveProtoScenarioModule` removes nothing. Plain fields with defaults have no
behaviour and are not tested.

Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install:
ModHost.Native `Passed! 147` (138 before, 9 new), Data `Passed! 1335`, Sim `Passed! 6188` (1 skipped, as in plan 1835). Three `Passed!` lines,
no failing test, 0 warnings. `dotnet build
godot/Periapsis.Godot.csproj` and the native test project: 0 warnings, 0 errors.

## Open (new or left)

- **New, not fixed:** `Kopernicus.RuntimeUtility.FixZooming` now runs past its first line (the field exists) and throws
  `DivideByZeroException` in about 9 frames per run (`RuntimeUtility.LateUpdate`). The value it divides by is the `minDistance` it writes from
  the body's `maxZoom`, which is 0 here. Listed in `docs/plans/known-bugs.md`.
- The remaining 175 exceptions are not missing members. The largest are TweakScale and ReStock null references (`TweakScale.UpdateFirst`,
  `ModuleRestockLaunchClamp.LateUpdate`), then the TweakScale part-prefab checks. They belong to other plans.
- The fields that take a body or a map (`AtmosphereFromGround.planet`, `PSystem.rootBody`, `PQSMod_VertexHeightMap.heightMap`) are null or empty
  by design; their call sites run without the body the stock game would bind.
