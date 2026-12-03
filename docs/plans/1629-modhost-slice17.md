# 1629: modhost native DLL layer, slice 17 (SCANsat in a flight over our terrain, timing stages, ModuleManager's loader, census items, B9 Animation Modules)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1629-modhost-slice17`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1629-modhost-slice17-task.md`. **Builds on:** plan 1628 ("Not done (next slice)").

## Goal
1. SCANsat in a flight: a vessel with a SCANsat scanner scans in orbit and the coverage grows in memory; its flight windows (small map, instruments) open and
   draw; a harness check with a picture.
2. SCANsat's height data: our terrain answers the stand-in body's terrain queries (PQS), so its altitude map paints our terrain; measured against our heights.
3. The timing manager's stored callbacks run at their stages; ModuleManager's loader through the layer, or exactly what stops it.
4. Census items (each referenced by at most 2 DLLs): `AttachNode`, `NavWaypoint`, `Funding`, `FlightCamera`, `GameParameters.CustomParameterNode`,
   `ModuleDockingNode`, `CommNetVessel`, a `UnityEngine.Physics2DModule` stand-in, then further down the list.
5. One more corpus mod with a DLL and no working path: loaded and run with 0 exceptions in its natural scene.

The coverage save through the runtime's binary formatter stays off (owner decision pending, plan 1627); its exception is unchanged.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the mods' own bundles and data files, and the engine vendor's public script reference. Several measurements read the
mods' compiled code as data, names and constants only (throwaway diagnostic code, not committed): which members SCANsat's part module, scan pass, controller and
colour picker call (`getAltString`, `scanFromAllVessels`, `doScanPass`, `registerSensor`, `ColorImage`), the constant `1` of its real-time scan limit, which
members ModuleManager's `Start`, `CreateTextObject`, `MMPatchRunner.Run`, `MMPatchLoader.Run` and `ModListGenerator.GenerateModList` call, and which members B9's
`ModuleB9AnimateThrottle` calls. No original or engine-vendor assembly was opened; no decompiled source was read.

## Design
- **A flight with no scene before (goal 1).** A flight started directly (a resumed flight, a test) started only the flight addons on its first step, so no
  scenario module lived: SCANsat's controller (a scenario module, which keeps the coverage) was missing [C: `SCANcontroller.controller` null]. The first step now
  enters the flight scene whole (`EnterScene(Flight, tick: false)`).
- **The body before the parts (goal 1).** A part's modules start (`OnStart`) before its vessel's first mirror; SCANsat's `getAltString` reads
  `vessel.mainBody.sphereOfInfluence` there and threw. The session now gives the provider the bodies and the terrain before it makes the first part
  (`DemoFreePlaySession.EnsureExternalHosts`: `SupplySceneBodies`, `SupplyTerrain`, once per provider), and a claimed stand-in vessel starts with the current or home
  body (`NativeWorld.VesselFor`) [H: the original's vessel has its body before its parts start].
- **The vessel's orbit (goal 1).** The stand-in vessel's orbit was never set (SCANsat propagates it between its passes). The view carries the body-relative
  velocity (`ExternalVesselState.BodyRelativeVelocity`, null when landed) and the provider sets the orbit from the state each step. Measured: a 100 km equatorial
  orbit made from its state solved **8.4 km (0.69 degrees)** away from that state at the same instant: `UpdateFromStateVectors` (slice 16) took unsigned angles and
  signed the argument of periapsis by the eccentricity vector's height, which is noise in a near-equatorial orbit. The angles are now atan2 in the orbit's plane
  against the node and its in-plane normal; the orbit lands on the state (gap below 0.0001 degree) [C: test].
- **A point's place (goal 1).** `CelestialBody.GetLatitude`/`GetLongitude` gave the nearest vessel's place (slice 12), so every point of SCANsat's scan pass
  read the vessel's own place. The mirror now tells the body's turn from the active vessel (its inertial direction about the spin axis less its longitude:
  `PeriapsisSetSpin`), and the stand-in reads a point's own latitude and longitude (spin axis the inertial Z, longitude from body-fixed +X towards +Y, as the
  host's vessel mirror measures them [P]); `GetWorldSurfacePosition` places a point the same way. Checked: the vessel's orbit point reads its mirrored latitude and
  longitude within 0.05 degree, and a surface point round-trips exactly [C: test].
- **SCANsat's clock (goal 1).** SCANsat scans at most once a real second (`Time.realtimeSinceStartup`, the constant 1 in its scan pass). The layer keeps the wall
  clock; a test that runs faster than real time sets `Time.PeriapsisRealtime` (frames at 50 a second).
- **Radar altitude (goal 1).** `Vessel.radarAltitude` was never set (0), and SCANsat's pass took the craft as below its sensor's range. The mirror now sets
  `radarAltitude` (altitude less the terrain above sea level), `terrainAltitude` and `heightFromTerrain` (-1 above 10 km [H: the range]) from our terrain.
- **Flight windows (goal 1).** SCANsat's tool strip opens its windows only through the toggles' serialized listeners in its prefab (`m_OnValueChanged.m_PersistentCalls`),
  which the bundle reader did not read [C: six toggles, no window]. They are read now (`BundlePrefabs.AddPersistentCalls`: target, method, mode and argument by the
  type tree's names [P]), kept on the event (`UnityEventBase.PeriapsisPersistent`), run before code-added listeners, kept by `RemoveAllListeners`, and copied
  (targets pointed at the copies) by `Instantiate`. Two consequences fixed: no event fires while a prefab's fields are read (a prefab toggle set on during the read
  called the colour picker before any object had woken: `UnityEventBase.PeriapsisMuted`), and a toggle group turns the others off only while the toggle and the
  group are active [P: the UI package's toggle]. SCANsat's zoom map failed on `AbundanceRequest` as a class ("value type mismatch"): a struct now.
- **Terrain (goal 2).** `IExternalModuleProvider.SupplyTerrain(Func<body, lat, lon, height?>)` (default ignored); the session gives our elevation sampler, turning
  the mirror's longitude into the elevation maps' (a quarter turn less: the two `BodyFixedFrame` conventions). A body the terrain covers gets a `PQS`
  (`NativeWorld.EnsureTerrain`): `GetSurfaceHeight` reads the radial vector in the stand-in's body frame (`GetSurfaceNVector`'s: latitude from Y, longitude from X
  towards Z [H: matched to the stand-in's own]) and adds our height; `radiusMin`/`radiusMax` are a 1-degree grid's extremes. `CelestialUtilities.TerrainAltitude`
  reads it too. A body without terrain keeps no `PQS`, as the original's gas giants have none [P]. Not done: the hub and editor do not supply terrain (the hub's
  big map still paints SCANsat's filler there).
- **Timing stages (goal 3).** `TimingManager` registers with the runtime (`EngineRuntime.PeriapsisFixedStages`) when first used; each physics tick runs the
  stages up to `Earlyish` before the behaviours' `FixedUpdate` and the rest after [H: where the game's own FixedUpdate falls among them], each callback guarded.
- **ModuleManager (goal 3).** A folder name ending in `.dll` in the mod list is that one file in GameData (ModuleManager sits there). `LoadingScreen` carries a
  disabled canvas (ModuleManager puts its status lines on the first canvas under it; slice 16's threw in `CreateTextObject`). In a small install of its own
  (it writes its log, cache and patch log beside GameData; the shared corpus must not take them), its "instantly" addon starts with no main-thread exception, adds its
  post-patch loader to the load screen and starts its patching thread, which **stops at its mod list**: `ModListGenerator.GenerateModList` takes the first
  GameData folder among the database root's children and finds none, because the stand-in's database root *is* GameData (`InvalidOperationException`, logged by
  ModuleManager as "The patching thread threw an exception") [C]. Past that, the stand-in's tree parses no config file into nodes (plan 1628), so ModuleManager would
  patch an empty database, and its result would not reach our sim, which applies the patches itself (`ConfigDatabase`). Making the root the install root would make
  every mod that walks the tree (ReStock) walk the whole install; left for an owner decision.
- **Census (goal 4).** `Stubs/Assembly-CSharp/FlightState.cs`: `Funding`, `Reputation`, `ProgressTracking` (and `KSPAchievements` nodes, none reached [H]),
  `CheatOptions`, `RDTech`, `NavWaypoint` (kept, not drawn [H]), `FlightCamera` and `FlightUIModeController` (fields, set by the world), `Krakensbane` (zero),
  `VesselDeltaV` (no stages [H]), `DiscoveryInfo`/`DiscoveryLevels`/`UntrackedObjectClass`, `CommNet.CommNetVessel`/`CommNode`/`VesselControlState` (always connected
  [H]), `AntennaType`, `EnumExtensions`, `ListExtension`, `OrbitSnapshot` (save names `SMA` ... [P]), `PartSet`, `physicalObject`, `IEngineStatus`,
  `IPartCostModifier`. `PartVesselState.cs`: about 40 part members (attach nodes, crew capacity and seating, drag and thermal constants, editor callbacks, module
  cost and mass), about 35 vessel members (centre of mass, speeds, orbit, crew counts, discovery, link, target; flight requests refused [H]), `ITargetable`'s
  orbit, names, forward vector and vessel, `FlightGlobals` speeds and modes, crew traits. `StockModules.cs`: `AttachNode` (+ kinds, method), `DockedVesselInfo`,
  `KerbalFSM`/`KFSMState`, `ModuleDockingNode`, `ModuleGrappleNode`, `ModuleCommand`, `ModuleLight`, `ModuleAlternator`, `ModuleJettison`, `ModuleDataTransmitter`,
  `ModuleLiftingSurface`, `ModuleResourceHarvester`, `ModuleWheels.ModuleWheelBrakes`/`Deployment`/`Damage` (fields as configured; none drives the sim [H]).
  `DifficultyParameters.cs`: `GameParameters.CustomParameterNode`, `ParameterNode`, the `CustomParameterUI`/`CustomFloatParameterUI`/`CustomIntParameterUI`
  attributes, `GameMode`, `Preset`, `CustomParams<T>()`/`CustomParams(Type)`, `ParameterTypes`: one node per type with the values the mod declared. **Not in our
  difficulty screen:** that screen's settings are our own records; showing a mod's node needs a generic reflected row type and a save slot for it, more than this
  slice [H: cost]. Also `CareerParams` starting values, `GameVariables` facility gates (all unlocked [H]), `ManeuverNode.RemoveSelf`/`GetBurnVector`,
  `InternalModel` seats and lookups, `UIPartActionController`/`UIPartActionFieldItem`, `UIPartActionWindow.displayDirty`, `ContractParameter.state`,
  `BaseAction.GetGroupIndex`, `GameSettings.SHIP_VOLUME`/`WARP_TO_MANNODE_MARGIN`, `GameDatabase.GetModel` (null [H]); core: `Rect.xMin` setter,
  `Transform.LookAt(Transform, Vector3)`/`localToWorldMatrix`, `Vector3.Scale(Vector3)`, `Quaternion.Lerp` (spherical [H]), `Material.renderQueue`,
  `LineRenderer.useWorldSpace`, `Space`, `Rendering.ShadowCastingMode`, `Rigidbody.maxAngularVelocity`. New stand-in assembly `UnityEngine.Physics2DModule`
  (`Physics2D.gravity`, `Rigidbody2D`: values kept, nothing moves [H]).
- **Sixth mod (goal 5): B9 Animation Modules.** Why: after the census items its DLL binds whole (52 of 52 references, 27 of 27 methods), it is small, and its
  modules sit on corpus parts that fly (B9 Aerospace's jet pods). Its throttle animation found no engine: it looks for an `IEngineStatus` module, and the stand-in
  `ModuleEngines` was not one; it is now (`engineName` = `engineID` [P]).

## Outcome (2026-11-13)
- **Census, 27 of 27 corpus DLLs load.** Game-side references present 8,707 to **9,219 of 10,397**; types 3,289 to **3,304 of 3,348**; methods compiled 19,127 of
  20,906 to **19,721 of 21,125** (the denominator grew with the types that now load); distinct missing members 1,562 to **1,175**. Members referenced by 2 DLLs:
  128 to **3**. `B9AnimationModules.dll` 52 of 52 references, 27 of 27 methods.
- **Goal 1.** `ScansatFlightTests.Radar_scanner_in_orbit_fills_coverage_and_its_windows_draw` (radar altimeter, 100 km equatorial orbit): low-resolution altimetry
  coverage **0 % → 0.0218 % after 6 s → 0.5599 % after 500 s at 50x** [C]; the vessel's orbit point reads its mirrored place within 0.05 degree; the strip's six
  toggles open **7 of 7** windows (strip, small map, big map 203 elements, zoom map, overlay, instruments, settings) with **0** exceptions. Harness
  `science -science-script scansat`: **7 of 7** checks, 0 exceptions in the log, coverage 0 → 0.0291 % in 10 s real time; `science-scansat-flight.png` shows the small
  map, the big map with the ground track, the instruments, and the altitude legend at our terrain's range.
- **Goal 2.** `Scansat_reads_our_terrain_heights`: SCANsat's own elevation at **408 of 408** grid points equals our terrain within **0.05 m** [C]. The big map's painted
  strip: Spearman rank correlation of brightness with our height **0.951** over 1,056 scanned pixels (rows top first; 0.522 bottom first) [C].
- **Goal 3.** Timing stages: early, FixedUpdate, late [C: test]. ModuleManager: started, 0 main-thread exceptions, patching thread stops at `GenerateModList` [C].
- **Goal 5.** B9: jet pod heat animation time 0.000 idle → 0.008 after 3 s at full throttle, 0 exceptions [C]; why so little in 3 s not measured [H].
- Modhost tests with the corpus **81 of 81**. Quick tier: ModHost **31 of 31**, Data **1,329 of 1,329**, Sim **6,068 of 6,068**. Builds `--no-incremental`: 0 warnings
  (sln and Godot). Slice 16's harness `editor-part-mods -mods-scene-toolbar`: passed, only the binary formatter's 7 lines.
- Found on the way: giving the whole system before the parts numbered the home body 4 and broke index 0 = star (Near Future Solar) and DMagic's magnetometer table
  (66 overflow exceptions); only the star and home are given first now (0 and 1) [P].
- The corpus copy's `Logs/ModuleManager/ModuleManager.log` was truncated by the first ModuleManager run, before the test moved to its own temp install; no cache or
  patch file of the corpus changed.

## Guesses left in
- The stages around `FixedUpdate`; the body frame of `PQS.GetSurfaceHeight`; the terrain range grid; `heightFromTerrain`'s 10 km; every value-only census
  stand-in listed with [H] above; `Quaternion.Lerp` spherical; the spin axis as the inertial Z (checked on the home body only).

## Not done (next slice)
- The hub and editor give no terrain (their big map still paints SCANsat's filler); the coverage save (binary formatter, owner decision).
- ModuleManager's patching: the database root and parsed config files (owner decision: the root is GameData so tree-walking mods stay in GameData).
- Mods' difficulty nodes in our difficulty screen.
- Census: 1,175 distinct members still missing, each referenced by 1 or 2 DLLs; next by count: `AssetBase`, `Part.FindModelComponents<T>()` returning a list
  (the stand-in returns an array, and a second overload by return type is not possible in C#), `PartResourceList.dict`; `UnityEngine.ParticleSystemModule` (no
  stand-in yet, 51 references, SmokeScreen).
