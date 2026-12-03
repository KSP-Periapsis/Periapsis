# 1628: modhost native DLL layer, slice 16 (SCANsat big map painted and fitted, scene-owned windows close, the test NullReferenceException, SystemHeat height, census items)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1628-modhost-slice16`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1628-modhost-slice16-task.md`. **Builds on:** plan 1627 ("Not done (next slice)").

## Goal
1. SCANsat's big map: the map picture drawn (painted with `SetPixels32`/`Apply`, published through `ExternalTextures`), the content inside the window frame
   (cause measured), the flight-band reflection found; a harness picture with the map.
2. A mod window owned by a scene closes when the scene ends (Dynamic Battery Storage's stayed open after the editor).
3. Census items: `CelestialBody.scaledBody`, the `Orbit` timing members, `GL`, ModuleManager's loader members, then more of the top missing members.
4. The NullReferenceException `ModScenarioTests` printed for SCANsat, SystemHeat and Dynamic Battery Storage: cause and fix.
5. SystemHeat's window height, if it can be measured.

The coverage save through the runtime's binary formatter stays off (owner decision pending, plan 1627 "Open decision"); its one exception is unchanged.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the mods' own bundles and data files, and the engine vendor's public script reference. Two measurements read the
mods' own compiled code as data, names and constants only (throwaway diagnostic tests, not committed): the IL tokens of SCANsat's two FinePrint reflection
methods (which field index it takes), and the components and layout values of the SCANsat and SystemHeat window objects after their prefabs were built. No
original or engine-vendor assembly was opened; no decompiled source was read.

## Design
- **SCANsat map picture (goal 1).** Two causes, both measured:
  - SCANsat's UI start-up stopped at `PQSSurfaceObject.get_SurfaceObjectName` (a field in the stand-in; SCANsat and DMagic bind a property) and its map
    painting at `ResourceGameSettings.get_Seed` and `Texture2D.GetPixelBilinear` (missing). With those added the map texture is painted (720 x 360, `Apply`
    called 9 times in 30 steps) and the existing publish path (`NativeModuleProvider.PublishedTexture`) reaches `ExternalTextures` unchanged [C: test].
  - With a second load of the same mod in the process (any test after another, a new world) the bundle prefab's script classes were found in the **first**
    load context (`BundlePrefabs.FindType` took the first match over all contexts), so the window's `SCAN_BigMap` component was not the class SCANsat's
    code asked for: `setMap` never ran (`bigInterface` null) and the map stayed blank. The scripts are now looked up in the latest load first
    (`BundlePrefabs.CurrentModAssemblies`, set by `NativeModLoader.Load`) [C: the blank case reproduced with a warm-up world and passes after]. This is
    probably also why slice 15's test saw 41 elements and its harness 27 [P].
- **Window width (goal 1).** Measured: the big map's root has a content size fitter (preferred, both axes) over a vertical layout group and size 0 x 0, so
  the recorder's 320-wide default box held a row 842 wide (2 + 4 + 90 + 6 + 728 + 10 + 2: root padding, the row's padding, the 90-wide toggle column, spacing,
  the 728-wide map box). A layout group's width is now measured when no text is in its sum (`CanvasUiRecorder.MeasuredWidth`: every child of a horizontal
  group gives a width by its layout element, a set size or such a group; across a vertical group the widest child that gives one, a child that gives none
  taken to stretch [H]); a root with a horizontal fitter takes it. Groups with text children keep the old rule (Dynamic Battery Storage's window is unchanged,
  320 x 401) [C: test].
- **Flight band (goal 1).** SCANsat takes `typeof(SurveyWaypointParameter).GetFields(NonPublic | Instance)[2]` (IL: `ldc.i4.s 36`, `ldc.i4.2`, `ldelem.ref`)
  [C]. The stand-in now declares two private placeholder fields before `flightBand`; the log reads "FinePrint FlightBand Field Assigned" [C]. What the
  original's first two fields are is not known [H].
- **Scene-owned windows (goal 2).** Measured: Dynamic Battery Storage's panel lives under the UI master's app canvas, which is kept across scenes (as in the
  original, where the UI root is kept [P]); the mod closes it on the toolbar's unreadifying event, which the layer fired **after** destroying the scene's
  addons. Now the toolbar is torn down right after the scene load request, while the scene's objects live [P: the original's order], and the panel closes
  through the mod's own handler. In addition the scene end destroys the root objects a mod made that are not kept (`DontDestroyOnLoad`) and carry no game
  stand-in component on their root (`NativeModuleProvider.DestroySceneObjects`; the host's bodies, vessels and globals are its own to keep) [H: that split].
- **NullReferenceException (goal 4).** Each came from the home body read with no bodies supplied: `SCANcontroller.Start`, SystemHeat's and Dynamic Battery
  Storage's `ToolbarSituation`. The test entered the scene without the bodies the head always gives (`SupplySceneBodies`) [C]. A fixture fault, not a layer
  fault: the test now supplies them (`ModBundleTests.SupplyBodies`) and asserts no exception but the binary formatter's.
- **SystemHeat height (goal 5).** Measured: its root is 200 x 0 with a fitter and **no** group (so nothing sizes it [P]); its panel is anchored at the root's
  top edge with pivot at its bottom, so it grows upward by its own fitter over a vertical group. Two fixes: the window of such a root is the box around the root
  and its active children, the children still laid out against the root (`CanvasUiRecorder.ChildBox`); and a group's min height is a floor under its stacked
  height, not a replacement (its data panel had min height 0 and its rows below it) [P: the layout system takes the larger]. Window 320 x 264 with rows to 390
  became 200 x 395 with rows to 390 [C: test].
- **Census (goal 3).** `CelestialBody.scaledBody` (a field, a child object with a `ScaledSpaceFader`, no renderer [H]), `HasChild`/`HasParent`,
  `SetResourceMap` (kept [H]); `Orbit` timing: `timeToAp`, `timeToPe`, `ObT`, `eccVec` (fields refreshed with the mean anomaly), `getObtAtUT`,
  `GetNextPeriapsisTime`, `GetNextApoapsisTime`, `TimeOfTrueAnomaly`, `GetNextTimeOfRadius`, `getRelativePositionAtUT`, `TrueAnomalyFromVector`,
  `UpdateFromStateVectors` (closed orbits only [H]); `GL` (calls dropped, vertices counted [H]), `Material.SetPass`/`SetVector`, `Graphics.DrawTexture` with
  borders, `RenderTexture.GetTemporary` with format, `Renderer.bounds`/`isVisible`/`sortingOrder` [H values], `ImageEffectOpaque`, `Texture.isReadable`;
  ModuleManager's loader: `LoadingScreen` (+ state), `Experience.ExperienceSystemConfig`, `GameDatabase.ExperienceConfigs`, `PartUpgradeManager`/`Handler`,
  `TimingManager` (callbacks kept, not run by the host yet [H]), `Part.DragModel`/`dragModel` [H values], `PartResourceLibrary.LoadDefinitions`,
  `UIMainCamera`, `GameSettings.FRAMERATE_LIMIT`/`SYNC_VBL`/`SIMULATE_IN_BACKGROUND` [H], `Localizer.Instance`/`SwitchToLanguage` (the class is no
  longer static), `Versioning.get_Revision`/`get_BuildID`, `UrlDir.AllDirectories`/`AllConfigFiles`/`AllConfigs`/`GetConfigs`, `UrlFile.AddConfig`,
  `Vector2d` and `Vector2` members, `Vector3d.back`, `Debug.unityLogger` with `ILogger`/`ILogHandler`/`LogType`, `QualitySettings`, `SpriteRenderer`,
  `TrailRenderer`; SCANsat's rest: `MonoBehaviour.InvokeRepeating` (runs at most once a tick [H]), `Random.InitState`/`onUnitSphere`,
  `Component.GetComponentsInChildren(Type, bool)`, `Animation.cullingType`, `Input.GetAxis` (0), `ScenarioRunner.GetLoadedModules` (the scene's scenarios),
  `ScenarioModule.ClassName`, `KSPediaSpawner` (nothing shown [H]), `FlightGlobals.SetActiveVessel` (refused [H]), `FlightInputHandler.SetNeutralControls`,
  `CanSwitchVesselsFar`, `ModuleResourceHandler.PrintModuleResources` [H layout], `PartModuleList.GetModule<T>(int)`, `Part.PartActionWindow` (null [H]),
  `PQ`, `PQSMod`, `PQS.LineSphereIntersection`, `ResourceUtilities.GetAltitude`, `ResourceMap.UnlockPlanet`, `Vessel.obt_velocity` (zero [H]),
  `PQSAltitude`, `heightFromTerrain` as a float.

## Outcome (2026-11-13)
- **Census, 27 of 27 corpus DLLs load.**

  | Measure | Before (slice 15) | After |
  |---|---|---|
  | Game-side references present | 8,533 of 10,397 | **8,707 of 10,397** |
  | Types loaded | 3,287 of 3,348 | **3,289 of 3,348** |
  | Methods compiled | 18,975 of 20,893 | **19,127 of 20,906** (denominator grew with the 2 types that now load) |
  | Distinct missing members | 1,702 | **1,562** |
  | `Assembly-CSharp` / `UnityEngine.CoreModule` / `UnityEngine.AnimationModule` | 5,271 / 2,349 / 138 | **5,381 of 6,736 / 2,410 of 2,540 / 140 of 140** |

  `SCANsat.dll`: refs **1,036 of 1,036** (was 970), methods 1,852 of 1,853. `ModuleManager.4.2.3.dll`: types 118 of 118 (was 116), stand-in refs 409 of 409
  (was 340 of 409), methods 418 of 423.
- **Goal 1.** `ModBundleTests.Scansat_window_opens_from_its_toolbar_button`: 2 map pictures of 720 x 360 published, the first with 258 distinct colours;
  window **842 x 518**, rightmost element edge 838 (was 320 wide with the map box at 112 to 840). Harness `editor-part-mods -mods-scene-toolbar`: "2 map
  pictures, up to 258 colours; content right edge 838 in a 842 wide window", `hub-scansat-window.png` shows the map grid and the unscanned grey with the rows
  painted so far [C: picture] (SCANsat paints its map a few rows per frame [P: `Apply` ran 9 times in 30 test steps]; 0.6 s after opening, the bottom rows). The painted strip looks like noise [H: our
  terrain gives no heights, so the colours come from SCANsat's own filler]. Flight band: "Field Assigned" [C].
- **Goal 2.** `Dynamic_battery_storage_window_closes_with_the_editor_scene`: 1 window in the editor, **0** in the space centre after; harness
  `hubWindowsAfterEditor` empty.
- **Goal 4.** `Toolbar_buttons_of_the_space_centre_and_editor_scenes_are_counted`: exceptions per mod **1 to 0** for SCANsat, SystemHeat and Dynamic Battery
  Storage, now asserted.
- **Goal 5.** `System_heat_window_opens_from_its_bundle` now asserts the content fits: 200 x 395, lowest control 390.
- Modhost tests with the corpus: **76 of 76 passed**. Quick tier, build and harness: see the task doc's Runs.

## Guesses left in
- The window box for a fitter without a group, a stretching child adding no width, min height as a floor on groups only; the scene-object split; the
  flight band's two placeholder fields; GL dropped; the `TimingManager` callbacks not run; `InvokeRepeating` once per tick; `SetActiveVessel` refused;
  `obt_velocity` zero; the scaled body has no renderer; open orbits answer zero or infinity.

## Not done (next slice)
- SCANsat's map colours over our terrain (no height data reaches its height maps: "terrain config cannot be found", "GetVisualMapTexturesForBody returned a
  null material"); the binary-formatter coverage save (owner decision).
- `TimingManager` callbacks run by the host; ModuleManager's loader itself is still not started through the layer.
- Census: next by DLL count (all remaining missing members are referenced by at most 2 DLLs): `AttachNode`, `NavWaypoint`, `Funding`, `FlightCamera`,
  `GameParameters.CustomParameterNode`, `ModuleDockingNode`, `CommNetVessel`, `UnityEngine.Physics2DModule` (no stand-in assembly yet).
