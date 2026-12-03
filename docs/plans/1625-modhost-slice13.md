# 1625: modhost native DLL layer, slice 13 (bundle texture pixels, LZMA bundles, game state, whole vessels and vessel-module saves, census items)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1625-modhost-slice13`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1625-modhost-slice13-task.md`. **Builds on:** plan 1624 ("Not done (next slice)").

## Goal
1. Decode bundle texture pixels so the head draws mod canvas images; report the format distribution with denominators.
2. The head sets the map-view state and the save folder for mods.
3. Vessel modules: `OnLoad`/`OnSave` with their nodes kept in the save; whole vessels (every part) in the stand-in vessel.
4. Census items: `InternalModule`, `TMPro.TMP_Text`, `Material.SetTexture`, `ImageConversion`, then more of the top missing members.
5. If time allows: `EditorLogic.ship`, tracking station / main menu hooks; Dynamic Battery Storage's window cut off at the screen's right edge.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the engine vendor's public script reference, the public PNG specification (W3C), the public LZMA specification (LZMA SDK
documentation, public domain), the S3TC block layout as publicly documented, TextMeshPro's published enum values. No original or engine-vendor assembly was
opened, loaded or reflected over; no decompiled source was read.

## Design
- **Texture pixels (goal 1).** `BundleFile` keeps the container's resource blobs (`.resS`/`.resource`) and reads a stream reference (`StreamBytes`).
  `Runtime/BundleTextures.cs` decodes a texture's base level to RGBA: Alpha8, RGB24, RGBA32, ARGB32, RGB565, BGRA32, DXT1, DXT5 and the crunched
  DXT1/DXT5 (through the data layer's `CrunchDecoder`). `BundlePrefabs` fills each `Texture2D` with its pixels (`PeriapsisLoadRgba`). A stand-in
  `Texture2D` with pixels (from a bundle, from code, or from `ImageConversion.LoadImage`) is published by the provider to the sim's new
  `ExternalTextures` registry (RGBA, top row first, a version that changes on `Apply`/resize/load) under a key of its own, which the GUI element then
  names (`NativeModuleProvider.PublishedTexture`, through the recorders' new `GuiElement.TextureObject`). The Godot `ExternalGuiLayer` uploads a published
  picture once per version (`ProvidedTexture`) before falling back to the database lookup.
- **LZMA bundles.** `Runtime/Lzma.cs` (from the public specification) reads UnityFS blocks of compression kind 1: DMagic's, SCANsat's and
  RasterPropMonitor's bundles now read (6 of 6 mod bundles, was 2 of 6).
- **Game state (goal 2).** `IExternalModuleProvider.SupplyGameState(saveFolder, mapOpen)`; the head calls it on every mod-scene start, on leaving the
  scenes, and on every map toggle (`Boot.SupplyModGameState`; the save folder is the game's slug). The provider keeps the values and reapplies them when its
  world is made later, so `HighLogic.SaveFolder` and `MapView.MapIsEnabled` read the head's state.
- **Whole vessels and vessel-module saves (goal 3).** `IExternalModuleProvider.WantsWholeVessels` (true when a loaded mod has vessel modules): the session then
  steps every loaded vessel (not only those with supplied parts), lists every part's own tanks, and the provider builds a plain stand-in part for every part
  without a DLL module (name, flight id, pose, resources, temperature; `MirrorBareParts`), creating its world on the first step if no supplied part did.
  `SaveVesselState`/`LoadVesselState`: a `VESSELMODULES` node with one child per module class (`OnSave`/`OnLoad` through `VesselModule.PeriapsisSave`/`Load`),
  kept in the vessel's `PERIAPSIS_EXTERNAL_MODULES` map under the reserved entry `*vessel` (`ExternalModules.VesselStateKey`), handed back before the
  vessel's first step after it loads, and to unloaded vessels (`ExternalUnloadedVessel.SavedVesselState`). The node name is the original's [P]; a module
  with no saved child loads an empty node [H].
- **Census items (goal 4).** New stand-in assembly `UnityEngine.ImageConversionModule` (`LoadImage` with a PNG reader for 8-bit grey/RGB/RGBA/palette,
  non-interlaced; `EncodeToPNG`; JPEG not read [H]). `InternalModule`/`InternalProp`/`InternalModel` (no interior is built [H]; `AddModule` resolves a
  mod class through `GameHooks.ResolveInternalModule`). `TMPro` (`TMP_Text`, `TextMeshProUGUI`, `TextMeshPro`, `TMP_InputField`, enums, `TMPProUtil`):
  text kept, drawn by the canvas recorder as a label through the new `IPeriapsisLabel`; preferred sizes estimated from the font size [H]. `Material`
  textures, offsets and scales by name and by `Shader.PropertyToID` (ids first come, first numbered [H]). Core: `Bounds`, `Color.gray/grey/cyan/magenta`,
  `Quaternion.FromToRotation`, `Vector3.ProjectOnPlane`, more `Mathf`, `Time.fixedTime/realtimeSinceStartup`, `LayerMask.NameToLayer` (built-in layers
  only [H]), `SerializeField`, `Application`, `Graphics` (draws nothing), `RenderTexture` creation, `Mesh`/`MeshFilter`, `Resources.Load` (null [H]),
  `HideFlags`, texture filter/wrap modes, modifier `KeyCode`s. Game: `ProtoPartResourceSnapshot` and `ProtoPartSnapshot.resources` (Dynamic Battery
  Storage hit it once it saw whole vessels), `ProtoVessel` fields, `VesselType`, vessel speeds/type, `CelestialBody.referenceBody/GeeASL/GetSurfaceNVector/
  GetRelSurfacePosition`, `PQS.radius/GetSurfaceHeight` (sea level [H]), `ITargetable.GetTransform`, `OrbitDriver`, `ManeuverNode`, `CameraManager`
  (map mode from the head's map state), `FlightInputHandler.state`, `ScenarioUpgradeableFacilities` (every building at level 1 [H]), `SpaceCenterFacility`,
  `Versioning` 1.12.5 [P], `GameVariables.Instance`, `UIPartActionWindow`, `PartLoader` (empty list [H]), `Experience.ExperienceTrait` and
  `ProtoCrewMember.experienceTrait`, `GameSettings.MODIFIER_KEY`, `TimeWarp.Modes/WarpMode`, `Part.symmetryCounterparts/skinMaxTemp/partTransform/
  GetResourceMass/Effect`, `PartResourceDefinition.displayName`.
- **Window on screen (goal 5).** The screen size mods lay out against is now the root viewport's visible rectangle (canvas units), not the OS window's
  pixels (they differ under a content scale), and a non-screen window is drawn moved back inside the drawing area (`ExternalGuiLayer.KeptOnScreen`, used for
  drawing and input alike) [H: the original keeps windows on screen]. Slice 11 measured the window at x 1280 of 1600 with a width that ran past the edge.

## Outcome (2026-11-12)
See the task doc's Runs table. Headlines:

- **Census, 27 of 27 corpus DLLs load.**

  | Measure | Before (1624) | After |
  |---|---|---|
  | Types loaded | 3,220 of 3,348 | **3,275 of 3,348** |
  | Methods compiled | 17,466 of 19,988 | **18,364 of 20,778** (the denominator grew: the 55 more types that load bring their methods) |
  | Game-side references present | 7,343 of 10,397 | **7,847 of 10,397** |
  | Distinct missing members | 2,383 | **2,146** |
  | `Assembly-CSharp` / `UnityEngine.CoreModule` refs | 4,431 of 6,736 / 2,042 of 2,540 | **4,743 of 6,736 / 2,224 of 2,540** |
  | `UnityEngine.ImageConversionModule` | 0 of 10 (no stand-in) | **10 of 10** |
  | Dynamic Battery Storage | 368 of 399 methods, 376 of 412 refs | **369 of 399, 381 of 412** |
  | SystemHeat | 676 of 727, 571 of 747 | **678 of 727, 577 of 747** |

  `ProtoCrewMember.experienceTrait` was a property at the census run and still listed (a field is referenced); it is a field now (not re-censused).
  Top missing now: `BaseConverter.lastTimeFactor`, `KerbalEVA`, `ModuleActiveRadiator`, `ModuleDeployableSolarPanel`, `PartResource.flowState`,
  `AnimationCurve`, `Gradient`, `Keyframe`, `Material.mainTextureOffset/Scale` (3 DLLs each).
- **Goal 1.** Mod bundles read **6 of 6** (was 2 of 6; 4 were LZMA). Textures with pixel data decoded **49 of 49**: RGBA32 6 of 6, DXT1 2 of 2, DXT5 41 of 41;
  36 more are empty font placeholders (0 x 0, no bytes) and are counted apart. Dynamic Battery Storage's editor window: **14 of 14** images carry published
  pixels (2 pictures). Harness: see Runs.
- **Goal 2.** `VesselModuleTests.The_game_state_reaches_the_mods`.
- **Goal 3.** `VesselModuleTests.A_vessel_without_dll_parts_is_stepped_whole_and_its_modules_saved`: Dynamic Battery Storage alone, pod and two stock
  batteries: **3 of 3** parts in the stand-in vessel, electric charge capacity **350 of 350**, `VesselDataManager` ready, 0 exceptions, its `VESSELMODULES`
  node in the vessel's save. The slice-12 capacitor test now sees 2 of 2 parts (was 1).
- **Goal 4.** `StandInImageAndTextTests` (3, quick tier): PNG round trip, material textures and value types, a TMP text as a label, an interior prop's lookup.

## Guesses left in
- `VESSELMODULES` node name [P]; an absent child loads empty [H]; bare parts carry no modules, mass or crew [H]; unloaded vessels' snapshots carry no resources [H].
- Font placeholder textures stay without pixels (the engine fills them from the font at run time) [P]; JPEG not read [H]; 16-bit/interlaced PNG refused [H].
- TMP sizes are estimates [H]; `Shader.PropertyToID` numbers are ours [H]; facility levels 1 [H]; `PartLoader` empty [H]; `PQS` surface = sea level [H].
- A window placed off screen by a mod is moved on [H].

## Not done (next slice)
- `EditorLogic.ship` with the editor's craft; tracking station and main menu scene hooks.
- The census's new top items (above); `Gradient`/`AnimationCurve`/`Keyframe` for SmokeScreen, ModuleManager and SystemHeat.
- Feeding `PartLoader` and facility levels from our data; resources in unloaded snapshots.
