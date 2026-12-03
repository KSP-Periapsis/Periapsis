# 1629 task: modhost slice 17

Plan: `1629-modhost-slice17.md`. Branch `1629-modhost-slice17` from `origin/experimental-native-modssupport`.

## Steps
- [x] A flight started with no scene before enters the flight scene whole (scenario modules too: SCANsat's controller) (`NativeModuleProvider.MirrorFlight`).
- [x] Bodies and terrain given before the first part is made (`DemoFreePlaySession.EnsureExternalHosts` → `SupplySceneBodies`, `SupplyTerrain`); a claimed vessel
      starts with the current or home body.
- [x] Vessel orbit from the sim's state (`ExternalVesselState.BodyRelativeVelocity`, `Orbit.UpdateFromStateVectors` angles by atan2 in the orbit's plane).
- [x] Body turn told by the mirror (`CelestialBody.PeriapsisSetSpin`); `GetLatitude`/`GetLongitude`/`GetWorldSurfacePosition` read a point's own place.
- [x] Terrain: `IExternalModuleProvider.SupplyTerrain`, `GameHooks.TerrainHeight`, `PQS.GetSurfaceHeight`, range, `Vessel.radarAltitude`/`terrainAltitude`/
      `heightFromTerrain`, `CelestialUtilities.TerrainAltitude`.
- [x] Prefab events' serialized listeners (`m_PersistentCalls`) wired and copied by `Instantiate`; no event fires while a prefab's fields are read;
      a toggle group turns others off only while active; `AbundanceRequest` a value type.
- [x] `Time.PeriapsisRealtime` (a test's clock).
- [x] `TimingManager` callbacks run each physics tick around `FixedUpdate`; `LoadingScreen` carries a disabled canvas; a `.dll` name in the mod folders
      list is one file in GameData.
- [x] Census: `Stubs/Assembly-CSharp/FlightState.cs`, `PartVesselState.cs`, `StockModules.cs`, `DifficultyParameters.cs`, members in `World.cs`,
      `Internal.cs`, `Contracts.cs`, `PartModule.cs`, `Deployable.cs`, `Science.cs`, `Engines.cs`; core module members; new stand-in assembly
      `UnityEngine.Physics2DModule`.
- [x] Sixth mod: B9 Animation Modules (`ModuleEngines` is an `IEngineStatus`).
- [x] Tests: `ScansatFlightTests` (coverage, place, windows, painted map against our terrain, SCANsat's elevation equals ours), `ModuleManagerLoaderTests`
      (timing stages, ModuleManager started in a temp install), `B9AnimationFromDllTests`.
- [x] Harness: `-harness science -science-script scansat` (`mods/SCANsat/Head`, new mod head project).

## Runs
See the plan's Outcome for the numbers.

| Run | Result |
|---|---|
| Census, 27 corpus DLLs | game refs 8,707 to **9,219 of 10,397**; types 3,289 to **3,304 of 3,348**; methods 19,127 of 20,906 to **19,721 of 21,125**; missing 1,562 to **1,175** |
| Modhost tests with the corpus | see Outcome |
| Quick tier | see Outcome |
| Harness `science -science-script scansat` (SCANsat only, modded copy as install) | passed, 7 of 7 checks, 0 exceptions in the log; `science-scansat-flight.png`, `science-scansat-part-window.png` |
| Harness `editor-part-mods -mods-scene-toolbar` (slice 16's, regression) | see Outcome |
| Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, `--no-incremental` | see Outcome |

Harness: background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, install `KSP-modtest`, temporary saves and settings under
`C:/tmp/w1629h` (removed afterwards); no owner game touched.
