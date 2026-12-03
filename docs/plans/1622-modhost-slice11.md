# 1622: modhost native DLL layer, slice 11 (mods' own asset bundles, the game UI roots, popup dialogs, DLL engines in a flight, canvas layout)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1622-modhost-slice11`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1622-modhost-slice11-task.md`. **Builds on:** plan 1621 ("Not done (next slice)").

## Goal
1. Read the mods' own asset bundles into the stand-in object model so Dynamic Battery Storage's and SystemHeat's windows open and draw with 0 exceptions;
   add what they stop on (`GameEvents.onEditorLoad`, `onGUIEngineersReportReady`, `VesselModule`, SystemHeat's settings initialiser, ...).
2. Next census items: `KeyBinding`, `PhysicsGlobals`, `UISkinDef`, popup dialogs (drawn through the GUI model).
3. Wire the stand-in engines into the flight session (ignition, throttle, staging, static pressure from our engine): a DLL engine moves the craft and burns
   fuel once; proven with Near Future Propulsion's `VariableISPEngine` in flight against the port.
4. Canvas layout from RectTransform anchors (basic), replacing one-per-row stacking.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the engine vendor's public script reference, the mods' published source read as text (Dynamic Battery Storage's
`Settings.cs` and `UI/Tooltips.cs`, MIT: where its settings and tooltip prefab come from), the public xkcd colour survey list (`XKCDColors` values), the
reference install's `Physics.cfg` values, our own sim. The bundle reader follows docs/08 §1 and `analysis-tools/shaderprobe/UnityFS.cs` for the container;
the type-tree metadata layout and the engine's shared type-tree string list are what open-source bundle readers document [P], checked against both corpus
bundles (every object decodes to exactly its byte size, every shared-string offset lands on a string start, the metadata ends where the header says). No
original or engine-vendor assembly was opened, loaded or reflected over; no decompiled source was read.

## Design
- **Bundles** (`modhost/Runtime/BundleFile.cs`): UnityFS container (LZ4 or uncompressed blocks), serialized file versions 17 to 21 with type trees, every
  object decoded generically through its type tree into plain values. `BundlePrefabs` builds the objects as **asset objects** (`AssetObjects` in the core
  module: not in the scene, not ticked, behaviours asleep): game objects, transforms/RectTransforms (anchors, size, pivot, position; children in file order),
  `Canvas`/`CanvasGroup`/`CanvasRenderer`, script components by the assembly and class their script names (UI stand-ins for `UnityEngine.UI.dll`, else a
  loaded mod assembly), then each serialized field into the matching member (a mod class's field; a stand-in's property: `m_IsOn` to `isOn`, Text's font data,
  Dropdown options), references resolved inside the file; sprites, textures, fonts are named stand-ins without pixels [H]. Serialized events' persistent calls
  are not read [H]. `AssetBundle.PeriapsisReader` (set by `NativeWorld`) answers `LoadFromFile`; loads match the container path or the file name.
- **Wake order** (`EngineRuntime`, `Object.Instantiate`): a copy is built and its references re-pointed first, then put under its parent, then every behaviour
  wakes (`Awake`, then `OnEnable`); a behaviour on an inactive object waits until the object is activated (script reference). `FindObjectOfType(s)`.
- **Game UI and globals** (`Stubs/Assembly-CSharp/GameUi.cs`, `XKCDColors.cs`): `KSP.UI.UIMasterController` (app/action/dialog/tooltip/main screen canvases,
  marked `Canvas.PeriapsisHostCanvas`), `VesselModule` (type only; the host does not yet add it to vessels [H]), `EditorScreen`, `CraftBrowserDialog.LoadType`,
  `EngineersReport` + `PreFlightTests` (concerns kept, never shown [H]), tooltip types and a stand-in `UIListSorter/StateButtonName` the mods borrow a tooltip
  prefab from [H], `PhysicsGlobals` (the install's `Physics.cfg` through `GameHooks.PhysicsValue`), `InputLockManager`/`ControlTypes` (64-bit [P], names [H]),
  `KeyBinding` (never down [H]), `UISkinDef`/`UIStyle`/`UISkinManager`, `GameObjectExtension`, `UtilMath`, `HexColorField`, `LingoonaGrammarExtensions`,
  `XKCDColors` (survey values [P]), 45 more `GameEvents` + `HostTargetAction`, contract events; `Orbit.ApA/ApR/PeA/PeR`, `CelestialBody.isStar`,
  `sphereOfInfluence`, `getPositionAtUT` (position now [H]), `GetObtVelocity` (zero [H]), atmosphere getters (`GameHooks.Atmosphere`, vacuum when unset:
  not wired yet [H]), `GameParameters.Difficulty`, `Part.isAttached`, `Vessel`/`ShipConstruct.GetConnectedResourceTotals`, `ConfigNode.GetValuesList` returns a
  list (the 1621 array was wrong), `PartResourceLibrary.ElectricityHashcode`. A fresh world drops every handler mods added to `GameEvents` (it is static; one
  test's SystemHeat handlers fired in the next test's world).
- **Editor scene**: `EditorLogic.fetch` exists before the scene's addons start; `onEditorLoad` and `onGUIEngineersReportReady` fire after them [H: order].
  `NativeModuleProvider.SupplySceneBodies` mirrors the system's bodies outside a flight (the situation panels list them); the Godot editor does not call it yet.
  A config url `Folder/NODE` matches the first such node in a file under that folder [H] (Dynamic Battery Storage's settings).
- **Popup dialogs**: `PopupDialog.SpawnPopupDialog` builds the `MultiOptionDialog` (title, message, labels with text functions read each frame, buttons with
  callbacks and dismiss-on-select, layouts, spaces, scroll lists) as canvas UI under the dialog canvas, so the recorder draws it; `Dismiss` destroys it.
- **Canvas layout** (`CanvasUiRecorder`): a host canvas's children are each a window; a RectTransform's rect is its anchors' share of the parent rect plus
  size, about its pivot; vertical/horizontal layout groups stack active children by preferred size (LayoutElement, else sizeDelta, else 22 high / 100 wide)
  with padding and spacing, expanding across when `childForceExpand`/`childControl` [P]. Not computed: content size fitters, flexible sizes, child alignment,
  scroll offsets, masks [H]. A window under 40 x 20 is given 320 x 240 about its centre [H].
- **DLL engines in flight**: `ExternalVesselState.StaticPressureKpa` and `IgnitedParts` (activated and not held) come from the session; the provider lights or
  shuts each stand-in engine with ours (a multi-mode part: only the running mode) and gives the vessel our pressure. Stock engine/RCS modules on a part that
  has a DLL module are built as **companion** stand-ins (`NativeModuleProvider.Companions`): never supplied, no controls, not saved, so our own engine keeps
  burning and the stand-in (with `EnginesDrawResources` off) reports without drawing.

## Outcome (2026-11-12)
- **Census, all 27 corpus DLLs (27 of 27 load).**

  | Measure | Before (1621) | After |
  |---|---|---|
  | Types loaded | 3,212 of 3,348 | **3,220 of 3,348** |
  | Methods compiled | 16,634 of 19,819 | **17,357 of 19,988** (failures 3,185 to 2,631) |
  | Game-side references present | 6,716 of 10,397 | **7,192 of 10,397** |
  | Distinct missing members | 2,720 | **2,444** |
  | `Assembly-CSharp` / `UnityEngine.CoreModule` refs | 3,847 of 6,736 / 1,999 of 2,540 | **4,311 of 6,736 / 2,011 of 2,540** |
  | Dynamic Battery Storage | 296 of 365 methods, 321 of 412 refs | **359 of 399, 374 of 412** |
  | SystemHeat | 490 of 667 methods, 464 of 747 refs | **668 of 727, 565 of 747** |
  | `KeyBinding`, `PhysicsGlobals`, `UISkinDef`, popup dialogs, `InputLockManager`, `XKCDColors`, `VesselModule` | missing (6 to 7 DLLs each) | none missing |

  Top missing now: `ConfigNode` node/value lists (6 DLLs), `Texture2D.Apply` (6), `ConfigNode.Load/Save(path)`, `HighLogic.UISkin`, `InternalModule`, `MapView`,
  `ScreenMessages.PostScreenMessage(ScreenMessage)` (5 each).
- **Goal 1, bundles.** `ModBundleTests`: both bundles decode every object to exactly its byte size (Dynamic Battery Storage 627 objects, SystemHeat 956; Unity
  2019.2.2f1, serialized version 20; 14 scripts each, all `UnityEngine.UI`, 0 missing). In the editor, pressing each mod's toolbar button opens **one window
  each with 0 exceptions** (before: 0 windows, 11 exceptions each): Dynamic Battery Storage's `DBSToolbar` (25 elements: power flow, battery, situation
  panel with body choice, two text fields and sliders) and SystemHeat's `SystemHeatToolbar` (27 elements: overview, situation, altitude/velocity fields and
  sliders, simulation rate). Mods' own asset bundles read: 2 of 2 corpus bundles (the corpus has no other mod `.dat` bundle).
- **Goal 2.** `KeyBinding`, `PhysicsGlobals`, `UISkinDef`, popup dialogs present (census above). `CanvasUiTests.A_popup_dialog_is_a_window_whose_button_runs_and_dismisses_it`:
  title, message and a live label, two buttons; a click runs the callback and closes the dialog.
- **Goal 3.** `NearFuturePropulsionFlightTests` (pod, argon tank, `vasimr-125` on the pad, staged at full throttle, 3 steps of 0.02 s): argon drawn **8.4024
  units without the layer and 8.4024 with it** (burned once), applied thrust 302.8 N both; the stand-in engine is lit by our staging (ignited, throttle 1.000)
  and reads our pad pressure (100.24 kPa); 0 exceptions. The stand-in's own thrust readout is **190 N against our 303 N** at 0.99 atm: the atmosphere curve's
  steep sea-level end evaluated by the stand-in `FloatCurve` and by our curve differs (1621's tangent difference) [H which matches the original]; recorded,
  not fixed. The DLL's tuning still reaches our engine through the port's setting path, not from the stand-in's numbers.
- **Goal 4.** `CanvasUiTests.Controls_are_placed_by_their_anchors_and_layout_groups`: a top-right pinned button at x 300 of 400, a stretched column's labels
  stacked with padding 10 and spacing 5. The two mod windows are laid out by their prefabs' anchors (elements at many x positions, all inside the window).
- Tests, build, harness: see the task doc's Runs table.

## Guesses left in
- Shared type-tree string list and blob layout [P]; LZMA bundles not read [H: none in the corpus]; sprite/texture/font pixels not read [H]; persistent event calls [H].
- `VesselModule` not added to vessels [H]; `EditorScreen`, `LoadType`, `DesignConcernSeverity`, `ControlTypes` names, `VesselModule.Activation` values [H].
- Atmosphere getters vacuum (hook unset) [H]; `GetObtVelocity` zero, `getPositionAtUT` = now [H]; folder-url config lookup [H]; tooltip stand-in objects [H].
- Layout: fitters, flexible sizes, alignment, masks, scroll offsets not computed; small windows enlarged [H].
- Stand-in engine thrust at sea level vs ours (above) [H].

## Not done (next slice)
- `VesselModule`s on vessels (Dynamic Battery Storage's and SystemHeat's flight data); the atmosphere hook and scene bodies from the Godot editor/hub.
- Images in canvas windows (sprites, the mods' textures), fitters/scroll views/masks; destroying an object does not detach it from its parent.
- The DLL engine's own tuning feeding our engine directly; RCS forces.
- Census top items above; the tracking station and main menu scenes; `EditorLogic.ship` with the editor's craft (from 1620).
