# 1626: modhost native DLL layer, slice 14 (editor ship, station and menu scenes, part loader, facility levels, unloaded resources, census items)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1626-modhost-slice14`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1626-modhost-slice14-task.md`. **Builds on:** plan 1625 ("Not done (next slice)").

## Goal
1. `EditorLogic.ship` backed by the editor's craft (parts and modules).
2. Tracking station and main menu scene hooks (EnterScene/SceneStep, as the hub and editor have).
3. Census items: Gradient, AnimationCurve, Keyframe, ModuleActiveRadiator, ModuleDeployableSolarPanel, PartResource.flowState, BaseConverter.lastTimeFactor,
   KerbalEVA; then more of the top missing members by DLL count.
4. `PartLoader` and facility levels from our data. 5. Resources in unloaded vessels' saved parts. 6. Re-run the modhost bundle tests with a visible pass line.
7. Dynamic Battery Storage's window content running below its 264-high rectangle.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census) and the engine vendor's public script reference (curves, gradients, matrices). No original or engine-vendor
assembly was opened, loaded or reflected over; no decompiled source was read.

## Design
- **Editor ship (goal 1).** Sim: `ExternalEditorCraft`/`ExternalEditorCraftPart` (`FromDraft`: definitions by part name, parent index, kept MODULE nodes),
  `IExternalModuleProvider.SupplyEditorCraft`. Provider: rebuilds `EditorLogic.fetch.ship` in its own stand-in vessel: one `NativePartHost` per part
  (DLL modules and stock companions in the editor state, loaded over by the kept nodes), the config's RESOURCE amounts [H: editor tank edits are not carried],
  parent links, name and facility, then `onEditorShipModified`. A whole rebuild per change [H: the original edits in place]. Head: `ExternalSceneHost.CraftSource`
  gives the craft when the draft's version or the name changed, at most every 0.5 s [H]. `EditorLogic.RootPart/SortedShipList/Lock/Unlock`, `ShipConstruct.shipFacility`.
- **Scenes (goal 2).** The tracking station enters `ExternalScene.TrackingStation` with its own layer (`ModSceneStation`), Back enters the space centre again.
  The main menu enters `ExternalScene.MainMenu` on a return from a game (`BootFlow.ModMenu.cs`); the start-up menu has no provider yet (it is made when the
  first game loads) [P: no menu-scene mod work then].
- **Census items (goal 3).** `Curves.cs`: `AnimationCurve` (cubic Hermite, clamped [P]), `Keyframe`, `Gradient` (+keys, blend/fixed), `Matrix4x4`, `SystemInfo` [H values].
  `UnityEvent<T0,T1>`, `Transform.LookAt/Rotate(axis,angle)/Translate(x,y,z)`, `Material.mainTextureOffset/Scale`, `Color` ↔ `Vector4`, `Color * Color`,
  `Object.FindObjectOfType(Type)`, `Resources.FindObjectsOfTypeAll`. `StockParts.cs`: `ModuleActiveRadiator`, `ModuleDeployableRadiator`, `ModuleDeployableSolarPanel`,
  `ModuleGenerator`, `ModuleResourceIntake`, `KerbalEVA`, `ModuleInventoryPart`, `Kerbal`, `EditorFacility`, `PartCategories`, `ActionGroupList`, `QuaternionD`,
  `PartResourceDefinitionList`, `StringBuilderCache`, `LoadingSystem`, `FlightDriver`, `PatchedConicSolver`, `ExpansionsLoader` (none installed [H]), `FlightBand` [H values],
  `MapObject`. None runs stock behaviour: our sim does [H]. `PartResource.flowState` is a property, `info` a field, `FlowMode`, copy constructors, `SetInfo`;
  `BaseConverter.lastTimeFactor` (load × seconds of the last tick [P]) and `GetHeatThrottle` (1 [H]). Shape fixes (the census lists a field where we had a
  property): `CelestialBody.GeeASL` (set with radius and μ, plus `Mass`, `rotates`), `Part.partTransform`, `CameraManager.currentCameraMode` (set from the map state).
  Also `Orbit` patch fields, `meanAnomaly`, `GetOrbitNormal`; `Vessel.state/packed/radarAltitude [H: sea-level altitude not given]/ActionGroups/ReferenceTransform/
  GetTotalMass/patchedConicSolver`; `FlightCtrlState` trims, wheel and translation; `Part.RequestResource(int, ...)`; `GameParameters.Career/Flight`;
  `AvailablePart` extras; `PlanetariumCamera.target`; `StationaryPointParameter`.
- **Part loader and facilities (goal 4).** `PartLoader` fills on first ask from the database's PART nodes (name with dots as underscores [P], localised title,
  description, manufacturer, cost, entry cost, tech, category, module and resource names; no prefab [H]). `SupplyFacilityLevels` (head: `Boot.SupplyModFacilityLevels`
  from `FacilityLevels.LevelOf` in a levelled game) feeds `GetFacilityLevel` = (level − 1) / 2 [P]; a building not given reads 1 (top), as before [H].
  `PartResourceLibrary.resourceDefinitions` lists the install's resources (`GameHooks.ResourceNames`).
- **Unloaded resources (goal 5).** `ExternalUnloadedPart.Resources` from the vessel's inventory; the provider puts them in `ProtoPartSnapshot.resources` and,
  with vessel modules loaded, snapshots every part (not only DLL parts); later mirrors update the amounts in place (no module reload).
- **Window height (goal 7).** Cause measured, not guessed: DBS's window root carries a `ContentSizeFitter` (vertical: PreferredSize) over a `HorizontalLayoutGroup`,
  and the recorder did not fit the root, so the window kept the 240-high fallback box while the rows stacked to 380 below its top. The root is now as high as its
  group's preferred height (heights only, as plan 1624). SystemHeat's root has a fitter and no group: what sets its height is not known, left [H].

## Outcome (2026-11-12)
- **Census, 27 of 27 corpus DLLs load.**

  | Measure | Before (re-run at branch start) | After |
  |---|---|---|
  | Game-side references present | 7,851 of 10,397 | **8,211 of 10,397** |
  | Types loaded | 3,275 of 3,348 | **3,282 of 3,348** |
  | Methods compiled | 18,370 of 20,778 | **18,703 of 20,831** (denominator grew with the 7 types that now load) |
  | Distinct missing members | 2,145 | **1,937** |
  | `Assembly-CSharp` / `UnityEngine.CoreModule` refs | 4,747 of 6,736 / 2,224 of 2,540 | **5,018 of 6,736 / 2,313 of 2,540** |

  The branch-start run read 7,851 (slice 13 reported 7,847: its `experienceTrait` field change was not re-censused then).
- **Goal 1.** `EditorShipTests.The_editor_ship_holds_the_editor_craft`: pod, battery and NFE capacitor: **3 of 3** parts in `EditorLogic.ship`, the capacitor's
  DLL module built (1 module), parents linked, `onEditorShipModified` fired once, 0 exceptions; a rebuild and null empty it. Harness: the VAB (empty draft)
  gave the craft once, 0 of 0 parts.
- **Goal 2.** `The_tracking_station_and_main_menu_scenes_start`: DBS 0 exceptions in both. SCANsat's own start-up (at load) still throws 6 (ConfigNode.LoadObjectFromConfig,
  `UIRadioButton.stateFalse`, `SurveyWaypointParameter`, NREs in `SCANcontroller.Start`): next slice. Harness: station → provider in TrackingStation, layer shown; Back → SpaceCentre.
- **Goal 4.** `PartLoader` **1,428 of 1,428** parts of our catalogue; levels 2/1 read 0.5/0; resource list > 5 entries.
- **Goal 5.** Unloaded 2-part vessel: **105 of 105** EC units in the snapshots; a later mirror moves the amount without rebuilding.
- **Goal 6.** Modhost tests with the corpus: **69 of 69 passed** (`Passed!  - Failed: 0, Passed: 69`), bundle tests included.
- **Goal 7.** DBS window **401** high, lowest control at **396** (was 264 with rows to ~404). Harness `editor-mod-window.png` shows the whole window.
- Quick tier and build: see the task doc's Runs.

## Guesses left in
- Editor ship: resources at config amounts; whole rebuild per change; 0.5 s throttle. Facility level for an absent building = top. Expansions none.
- `radarAltitude`, `heightFromTerrain`, `GetTotalMass` from mirrored masses; `ActionGroupList` kept, not fired; `SystemInfo` values; `FlightBand` values.
- SystemHeat's window height.

## Not done (next slice)
- SCANsat's start-up gaps (above) and the census's next items: `CameraManager`, `GameDatabase.root`/`ExistsTexture`, `UrlDir` properties, `AudioClip`,
  `Versioning` as properties, `ProtoCrewMember.name/type` as properties (shape conflicts need the DLL split first), `DragCube*`, `BasePAWGroup`.
- The editor's tank edits in the ship; SystemHeat's window height.
