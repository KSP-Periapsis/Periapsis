# 1624: modhost native DLL layer, slice 12 (curve evidence, vessel modules, scene bodies and air, canvas images/fitters/scrolling, census items)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1624-modhost-slice12`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1624-modhost-slice12-task.md`. **Builds on:** plan 1622 ("Not done (next slice)").

## Goal
1. Settle the curve disagreement (VASIMR 4.3 % at 25 % efficiency, 37 % near sea level): which evaluation is right; if ours is wrong, record it for `main`
   (no sim curve change on this branch).
2. Add mods' `VesselModule` subclasses to stand-in vessels; prove it with a corpus mod.
3. The Godot editor and hub give the layer the scene bodies and the air; atmosphere getters return real values.
4. Canvas windows: images (sprites from bundles), content size fitters, masks and scroll offsets; destroyed objects detach.
5. Census items: `ConfigNode` node/value lists, `Load`/`Save`; `Texture2D.Apply`; `HighLogic.UISkin`; `MapView` basics.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the engine vendor's public script reference, the mods' published source read as text (Near Future Propulsion's
`VariableIspEngine.cs` and `Utils.cs`: how it builds its curves; Dynamic Battery Storage's `VesselDataManager.cs`: when it builds its vessel data; both MIT),
our own sim. No original or engine-vendor assembly was opened, loaded or reflected over; no decompiled source was read. The modder API reference page for
`VesselModule` was not reachable (404), so its activation flags stay [H].

## Design
- **Curves (goal 1).** No evaluator changed. `StandInApiTests.The_stand_in_curve_and_ours_agree_on_the_same_keys`: the stand-in `FloatCurve` and
  `sim/Curves/HermiteCurve` agree within float rounding on 1,206 samples over 6 key sets (tangent-less keys, explicit zero tangents). The gaps come from how the
  port builds the curves, not from evaluation: the mod adds its Isp-thrust keys with **explicit zero tangents** (`Add(t, v, 0, 0)`; 18.675 kN at Isp 5000, the
  DLL's number) while the port reads them as tangent-less keys (19.5169 kN); and the mod rebuilds the engine's atmosphere curve at pressures **0, 1, 4**
  (tangent-less) from the config curve, while the port keeps the config's keys 0, 1, 2 with only the vacuum Isp replaced [P that this is the whole 37 %].
  Both are port fixes on `main` (`mods/NearFuture/Sim/EngineSettingBehaviours.cs`), written up in `backlog/near-future-isp-curve-tangents.md`. Whether the
  engine's own auto tangent for a key added without tangents is our central difference stays [H] (no public formula).
- **Vessel modules (goal 2).** `NativeModLoader.VesselModules` lists every mod class derived from `VesselModule`; `NativeWorld.AttachVesselModules` adds one of
  each to every stand-in vessel a flight claims (`VesselFor`, `UnloadedVessel`) and to each made later. A module wakes at once (`Awake` sets `vessel`,
  `OnAwake`), starts on the next tick, and is enabled when its `GetActivation()` has the vessel's flag (loaded: `LoadedVessels`, else `UnloadedVessels`)
  and `ShouldBeActive()` is true [H: flag values and rule]. Not added outside a flight (the world's spare vessel gets none). `OnLoad`/`OnSave` of vessel
  modules are not called yet [H].
- **Scene bodies and air (goal 3).** `IExternalModuleProvider.SupplySceneBodies` and `SupplyAtmosphere` (default no-ops); `sim/World/ExternalSceneBodies.cs`
  turns a body catalogue into `ExternalBody` rows (positions at the origin outside a flight [H]) and an `ExternalAtmosphere` (our model: pressure Pa to kPa,
  temperature, density; speed of sound √(γRT/M) from the stock model; a synthetic model gives density only). The Godot `Boot.SupplyModSceneBodies` gives both
  from the stock body catalogue before the hub or editor scene starts; the flight session gives the air once per provider. The provider sets
  `GameHooks.Atmosphere`, so `CelestialBody.GetPressure/GetTemperature` read our values.
- **Canvas (goal 4, `CanvasUiRecorder`).** An `Image` with a sprite (or a `RawImage` with a texture) is a picture element carrying the texture's name and
  the sprite's rectangle as UV; bundle sprites now carry their texture and rectangle (`m_RD.texture`, `m_Rect` [P]); the textures have no pixels yet [H], so
  the head draws nothing for a bundle texture (it finds no database texture of that name). A layout group's preferred height is its children's (padding,
  sizes, spacing; widths keep the old guess because text is not measured [H]); a `ContentSizeFitter` grows its object to it about the pivot, never shrinks
  it, and a window's own root is not fitted ("min size" treated as preferred [H]). A `Mask`/`RectMask2D` object or a
  `ScrollRect` is a clip region (a scroll view element; its descendants carry its index), a scroll rect's content is moved by its vertical normalized
  position, and the head's wheel answer sets that position (elastic movement and inertia not modelled [H]). Destroying an object detaches it from its parent.
- **Census items (goal 5).** `ConfigNode.ConfigNodeList`/`ValueList` (views over the node's own lists, `Count`, indexer, `Add`, `Remove`, non-generic
  enumerator), `nodes`/`values` properties, `Load(path)` (a node named `root` [P]), `Save(path[, header])`, `Parse`, vector/colour/quaternion parse and write
  helpers, `TryGetValue` for `Vector3`/`Color32`, `TryGetEnum`. `Texture2D(w, h[, format, mips])` keeps pixels (`SetPixel(s)`, `SetPixels32`, `GetPixel(s)`,
  `GetPixels32`, `ReadPixels` clears [H], `Resize`), `Apply` counts; `TextureFormat` values [P]. `HighLogic.UISkin` (the default dialog skin [H]),
  `HighLogic.SaveFolder` (`GameHooks.SaveFolder`, "default" until a host sets it [H]), `MapView` (`MapIsEnabled` from `GameHooks.MapViewOpen`, `MapCamera`,
  enter/exit do nothing [H]), `PlanetariumCamera`, `ScreenMessages.PostScreenMessage(ScreenMessage)`. Also what Dynamic Battery Storage's vessel module stopped
  on: `BaseFieldList.GetValue(string)` (object), `PartResourceList.Get(string)`.

## Outcome (2026-11-12)
See the task doc's Runs table for every run. Headlines:

- **Census, 27 of 27 corpus DLLs load.**

  | Measure | Before (1622) | After |
  |---|---|---|
  | Types loaded | 3,220 of 3,348 | 3,220 of 3,348 |
  | Methods compiled | 17,357 of 19,988 | **17,466 of 19,988** |
  | Game-side references present | 7,192 of 10,397 | **7,343 of 10,397** |
  | Distinct missing members | 2,444 | **2,383** |
  | `Assembly-CSharp` / `UnityEngine.CoreModule` refs | 4,311 / 2,011 | **4,431 of 6,736 / 2,042 of 2,540** |
  | Dynamic Battery Storage | 359 of 399 methods, 374 of 412 refs | **368 of 399, 376 of 412** |
  | SystemHeat | 668 of 727 methods, 565 of 747 refs | **676 of 727, 571 of 747** |
  | `ConfigNode` lists/`Load`/`Save`, `Texture2D.Apply` and its constructors, `HighLogic.UISkin`, `MapView`, `PostScreenMessage(ScreenMessage)` | missing (3 to 6 DLLs each) | none missing |

  Top missing now: `InternalModule` (5 DLLs), `TMPro.TMP_Text` (5), `Material.SetTexture` (5), `ImageConversion` (5), `CelestialBody.referenceBody`,
  `ExperienceTrait`, `FlightInputHandler`, `GameSettings.MODIFIER_KEY`, `GameVariables` (4 each).
- **Goal 1.** Evaluators equal (above); the two gaps are port construction differences, recorded for `main` in the backlog stub. Our sim's curve code is unchanged.
- **Goal 2.** `VesselModuleTests`: with Dynamic Battery Storage and Near Future Electrical loaded and a capacitor craft on the pad, the loader finds **2 vessel
  module classes** (`VesselDataManager`, `ModuleDynamicBatteryStorage`); the active stand-in vessel has both; `VesselDataManager` is enabled and its own
  `FixedUpdate` built its data: `Ready` true, `ElectricalData` a `VesselElectricalData`, 0 exceptions (before the two missing members were added: 22
  `MissingMethodException`s and `Ready` false). The stand-in vessel holds only the parts with DLL modules (1 part here) [H: DBS sees a partial vessel].
- **Goal 3.** In flight a mod reads the home body's sea level as **101.325 kPa, 288.15 K** and 0 kPa above the air (before: vacuum, the background
  temperature). In the editor scene (`The_editor_scene_lists_the_bodies_and_their_air`) the provider holds **17 of 17** catalogue bodies and the home body
  reads 101.325 kPa. Godot editor harness: see Runs.
- **Goal 4.** `CanvasLayoutTests` (3, quick tier): a sprite image names its texture with UV 0.25 wide; a fitted strip is 70 high (3 rows of 20 and 2 gaps of 5,
  from 0); a scroll rect of 20 rows (400 high in a 300 view) clips every row to it, and a wheel answer of 100 scrolls rows up 100 and sets the normalized
  position to 0; a destroyed child leaves its parent and its window.
- **Goal 5.** `StandInApiTests` (4, quick tier).

## Guesses left in
- The engine's auto tangent for tangent-less keys [H]; that the atmosphere curve's key times are the whole 37 % [P].
- `VesselModule.Activation` values and the enable rule [H]; vessel modules' `OnLoad`/`OnSave` not called [H]; the stand-in vessel holds only DLL parts [H].
- Scene body positions at the origin outside a flight [H]; speed of sound only for stock air models.
- Bundle textures have no pixels [H]; an image without a sprite is not drawn [H]; a mask clips to the object's rectangle, not its graphic [P]; min-size fit =
  preferred [H]; no elastic scrolling or inertia [H].
- `ConfigNode.Load` returns a node named `root` [P]; `WriteVector` separator ", " [H]; `TextureFormat` values [P]; `ReadPixels` clears [H]; `HighLogic.UISkin`
  = default skin [H]; `SaveFolder` not set by the head [H]; `MapView.MapIsEnabled` not set by the head (always false in a game) [H].

## Not done (next slice)
- The port fixes on `main` (backlog `near-future-isp-curve-tangents`), then recheck the VASIMR in flight against the stand-in.
- Bundle texture pixels (decode the texture data so the head can draw canvas images); the head setting `MapViewOpen` and `SaveFolder`.
- Vessel modules' saved nodes; whole vessels (every part) in stand-in vessels.
- Census top items above; the tracking station and main menu scenes; `EditorLogic.ship` with the editor's craft.
