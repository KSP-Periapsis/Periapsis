# 1627: modhost native DLL layer, slice 15 (SCANsat start-up and window, census items, editor tank fills, a real craft in the editor harness)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1627-modhost-slice15`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1627-modhost-slice15-task.md`. **Builds on:** plan 1626 ("Not done (next slice)").

## Goal
1. SCANsat starts with no exception, and its windows open and draw through the GUI layer (harness check and picture).
2. Census items: `GameDatabase.root`/`ExistsTexture`, `UrlDir` members, `AudioClip`, `DragCube*`, `BasePAWGroup`, the field-or-getter shape conflicts
   (`Versioning`, `ProtoCrewMember.name/type`); then more of the top missing members.
3. The editor's tank fills in `EditorLogic.ship`. 4. SystemHeat's window height, only if its cause is measured. 5. The editor-ship harness with a real craft;
   a return to the main menu with the layer on, if feasible.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the mods' own data files (SCANsat's palette file shows the list item name), and the engine vendor's public script
reference. To find which stand-in member an exception came from, the call and field targets of the failing mod method were listed from its IL tokens (names only,
a throwaway diagnostic test, not committed; mod code, not the original's). No original or engine-vendor assembly was opened; no decompiled source was read.

## Design
- **SCANsat start-up (goal 1).** Six exceptions had four causes, each found by measurement:
  - `ConfigNode.LoadObjectFromConfig`/`CreateConfigFromObject` and `[Persistent]` (`Stubs/Assembly-CSharp/ConfigObjects.cs`): numbers, text, enums, vectors, colours as
    values; other classes as nodes; a `List<T>` from every child of its holder node (SCANsat's own file names items `Item`) [P]. `IPersistenceLoad`/`Save` called.
  - The menu-addon order: the world started the main-menu addons while the scene still read as a flight, so SCANsat's resource coroutine (it waits for the
    toolbar) ran before its menu addon loaded its palettes. Now those addons start with the scene reading as the main menu, which has no toolbar
    (`ApplicationLauncher.Instance` is null there [P]); the scene before is put back afterwards. The host reaches the toolbar through `PeriapsisCurrent`.
  - `ApplicationLauncher.listItemPrefab` is a real object (toggle with `stateTrue`/`stateFalse` sprites, an `Image`) [H: sprites null].
  - `SCANcontroller.Start` read the home body: `Planetarium.Home` is now set by the bodies the hub and editor give, not only in a flight.
  - Then the type loads its UI assembly needed: `UnityEvent`/`UnityAction` with three arguments, `AddComponentMenu`/`ExecuteInEditMode`/`SpaceAttribute`/`TextAreaAttribute`
    (and two collection attributes, `Stubs/UnityEngine.CoreModule/EditorAttributes.cs`), `DrivenRectTransformTracker`, `UIBehaviour.IsDestroyed` as a **virtual** method
    (an interface is answered only by a virtual method; a plain one left `BoxSlider` unloadable) with the other lifecycle virtuals, `UISkinManager.TMPFont`,
    `GameVariables.GetOrbitDisplayMode` [H: all orbits], `Rect.position/size`, `Color ==`, `Vector2[i]`, `Transform.SetAsLastSibling`.
  - FinePrint and survey types: `SurveyContract`, `SatelliteContract`, `ExplorationContract`, `SurveyWaypointParameter` (`wp`), `ContractDefs.Survey` [H values],
    `WaypointManager` as an instance (`Instance()`, `Waypoints`), `Waypoint` members, `StringUtilities` [H: plain site names], `GetHighestPeak` [H: 1 % of radius],
    `Contract.AllParameters`, `ContractSystem.loaded` [H: static]. Resource survey types (`Stubs/Assembly-CSharp/Survey.cs`): `ResourceCache` filled from the
    database's PLANETARY/GLOBAL/BIOME_RESOURCE nodes; `ResourceMap`, `AbundanceRequest` (abundance 0 [H]), `ResourceScenario`, `ScaledSpace` (1/6000 [P]), `ROCManager`
    (none), stock scanner module types (no behaviour [H]).
- **Window (goal 1).** SCANsat's space-centre toolbar button opens `SCAN_BigMap` from its prefab bundle. The map picture itself is empty and its content area runs
  wider than its window frame (picture `hub-scansat-window.png`) [H: the map texture is drawn by code the layer does not run yet; the width is not measured].
- **Census (goal 2).** New stand-in assembly `UnityEngine.AudioModule` (`AudioClip`, `AudioSource`, `AudioRolloffMode`, `AudioListener`; nothing is heard [H]).
  `GameDatabase.root` (a lazy `UrlDir` tree of GameData: `UrlFile`, `DirectoryType`, `FileType` [H values]), `ExistsTexture`, `GetTextureInfo`, `ExistsAudioClip`,
  `GetAudioClip`, `Recompile`; `UrlConfig.parent` (null [H]). `DragCube`, `DragCubeList` members (zero numbers [H]), `DragCubeSystem`. `BasePAWGroup`,
  `BaseField.group`, `BaseEvent.group`. `FXGroup.audio`, `Burst`. `PartResourceDefinition` flags [H defaults].
- **Field-or-getter conflicts.** A call binds by method name and signature, and C# lets a class declare a plain method named `get_name` when it has a field
  `name` and no property of that name. So the field stays and a method with the getter's name answers the getter references: `ProtoCrewMember.get_name/get_type`
  (and a `type` field), `Versioning.get_version_major/minor`, `PartResourceDefinition.get_name`. Both kinds of reference resolve [C: the census counts them present
  and the modhost tests pass].
- **Tank fills (goal 3).** `ExternalEditorCraftPart.ResourceFills` (from the draft entry's launch settings) sets the stand-in tank's amount, clamped to its capacity.
- **Harness (goal 5).** `editor-part-mods -mods-scene-toolbar` loads the install's Kerbal X before its checks and, when SCANsat is in the layer, presses its
  space-centre button and photographs the window.

## Outcome (2026-11-13)
- **Census, 27 of 27 corpus DLLs load.**

  | Measure | Before (slice 14) | After |
  |---|---|---|
  | Game-side references present | 8,211 of 10,397 | **8,533 of 10,397** |
  | Types loaded | 3,282 of 3,348 | **3,287 of 3,348** |
  | Methods compiled | 18,703 of 20,831 | **18,975 of 20,893** (denominator grew with the 5 types that now load) |
  | Distinct missing members | 1,937 | **1,702** |
  | `Assembly-CSharp` / `UnityEngine.CoreModule` / `UnityEngine.AudioModule` | 5,018 / 2,313 / 0 of 33 | **5,271 of 6,736 / 2,349 of 2,540 / 33 of 33** |

  `SCANsat.Unity.dll`: types 74 of 74, methods 822 of 822 (was 72 of 74, 756 of 783). `SCANsat.dll`: refs 970 of 1,036 (was 856).
- **Goal 1.** SCANsat from start-up through space centre, tracking station and main menu: exceptions **6 to 1** distinct (2 occurrences): its coverage save through
  the runtime's binary formatter, which .NET 8 has off. Turning it on for the process was not done: it is a security decision for the owner (it lets any mod
  deserialise with that formatter), see "Open decision". `ModBundleTests.Scansat_window_opens_from_its_toolbar_button`: **1** button, **1** window
  (`SCAN_BigMap`, 41 elements: 7 labels, 12 buttons, 13 toggles, 8 sliders, 1 picture). Harness: `SCAN_BigMap` 27 elements, `hub-scansat-window.png`.
- **Goal 2.** See the census; every listed item is present (AudioModule 33 of 33).
- **Goal 3.** `The_editor_ship_holds_the_editor_craft`: the battery's EC after an editor fill of 10 reads **10**; a fill of 10^9 reads its capacity.
- **Goal 4.** Not done: no measurement of what sets SystemHeat's height was made this slice [H stays].
- **Goal 5.** Harness with the Kerbal X: **73 stand-in parts for 73 draft entries**, craft given 2 times; passed, 0 failures. The return to the main menu with the
  layer on was not run: no harness drives the menu mode; the provider side is covered by `The_tracking_station_and_main_menu_scenes_start`.
- Modhost tests with the corpus: **70 of 70 passed**. Quick tier and build: see the task doc's Runs.

## Open decision (owner)
- SCANsat stores its coverage with the binary formatter. Enabling it (`System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization`) would clear the last
  exception, but opens that formatter to every mod in the process. Left off.

## Guesses left in
- Persistent list item name `Item` on write; `ContractSystem.loaded` static; Survey trigger ranges; site names; highest peak; orbit display mode; drag numbers zero;
  audio silent; UrlDir kinds; stock scanner modules inert; the list prefab's sprites null.

## Not done (next slice)
- SCANsat's map picture (empty) and its content wider than the window; SCANsat's FlightBand reflection still logs "not found" (which private field it takes is not known).
- DBS's window stays open after the editor scene ends (seen in the harness: still listed in the space centre).
- The pre-existing `ModScenarioTests` print of one NullReferenceException per mod (SCANsat, SystemHeat, DBS; not asserted, unchanged by this slice).
- SystemHeat's window height; the main-menu harness run; the census's next items (`CelestialBody.scaledBody`, `Orbit` timing members, `GL`, `ModuleManager`'s loader members).
