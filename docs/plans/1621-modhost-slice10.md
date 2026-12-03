# 1621: modhost native DLL layer, slice 10 (engine and RCS stand-ins, canvas UI, camera, text areas and clipboard)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1621-modhost-slice10`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1621-modhost-slice10-task.md`. **Builds on:** plan 1620 ("Not done").

## Goal
0. Plan 1620's Outcome and task doc pointed at each other for the run numbers: put them in.
1. `ModuleEngines`/`ModuleEnginesFX`/`ModuleRCS` stand-ins backed by our sim's engine rule, proven with a Near Future Propulsion module from its DLL against our port
   (thrust, propellant use).
2. `UnityEngine.UI` (+ `UIModule`, `AssetBundleModule`) stand-ins drawn through the engine-neutral GUI model, aiming at Dynamic Battery Storage's editor window and
   SystemHeat's toolbar/window; the census counts references into assemblies we do not stand in for.
3. A camera stand-in (10 DLLs).
4. Text areas wrap; clipboard.

## Provenance (unchanged from 1610)
Mod DLL metadata only (`modsigs`, the census), the engine vendor's public script reference, the mods' published source (Near Future Propulsion's
`VariableIspEngine.cs`, MIT, read as text for what `OnStart` looks up), our own sim. No original or engine-vendor assembly was opened, loaded or reflected over;
no decompiled source was read. Every stand-in member added is one a corpus DLL references, with that signature.

## Design
- **Census** (`NativeLoadCensus`): references are now collected for every game-side assembly (`Assembly-CSharp*`, `UnityEngine`, `UnityEngine.*`); one not stood
  in for counts as missing. Rows carry `GameRefs`/`GameMissing` beside plan 1620's stand-in measure; `LastAssemblyCounts` and an `ASSEMBLY` line give each
  referenced assembly's present/total.
- **Engines** (`Stubs/Assembly-CSharp/Engines.cs`). `ModuleEngines` loads its `[KSPField]`s, `atmosphereCurve` and `PROPELLANT`s; each tick: throttle from the
  vessel's main throttle and the thrust limiter (spool at `engineAccelerationSpeed`, instant at 0 [P]/[H]), full mass flow `maxThrust / (g Isp(0))`
  (recomputed when thrust or vacuum Isp change, kept when a mod wrote it [H]), Isp at `Vessel.staticPressurekPa` (not mirrored yet: vacuum [H]), thrust
  `flow g Isp`, each propellant's draw `flow ratio / sum(ratio density)`: our sim's rule (`DemoEngineModule`). It draws nothing unless
  `GameHooks.EnginesDrawResources` (our engine burns in a flight; the stand-in reports). `ModuleEnginesFX` (effect names), `MultiModeEngine` (by `engineID`,
  `SetPrimary`/`SetSecondary` switch the running engine), `ModuleRCS`/`ModuleRCSFX` (thruster transforms from the model; forces stay 0: our RCS is not
  mirrored [H]), `Propellant`, `EngineType` (values [P]).
- **Two fixes the engine work found.** `KSPField.guiUnits` is a property in every corpus DLL that names it (4), and `guiActiveUnfocused`/`unfocusedRange` are
  fields; with the old shape, reading the attribute threw and the field was silently left out of `Fields` (Near Future Propulsion's `EnergyUsage` stayed 100
  instead of the config's 399.99, and its `OnStart` crashed on `Fields["EnergyUsage"]`). `GameHooks.ResourceDensity` was never set: every
  `PartResourceDefinition.density` was 0; the world now gives the install's densities.
- **Camera** (`Stubs/UnityEngine.CoreModule/Camera.cs`): projection maths (world/viewport/screen, rays), `main` made on first ask at the origin [H: our heads'
  cameras are not mirrored], nothing rendered.
- **Canvas UI.** New stand-in assemblies `UnityEngine.UIModule` (`Canvas`, `CanvasGroup`, `CanvasRenderer`, `RenderMode`, `RectTransformUtility`),
  `UnityEngine.UI` (event-system types, `Graphic`/`Text`/`Image`/`RawImage`, `Selectable`/`Button`/`Toggle`/`ToggleGroup`/`Slider`/`Scrollbar`/`ScrollRect`/
  `InputField`/`Dropdown`, layout types), `UnityEngine.AssetBundleModule` (`AssetBundle`: a file opens, every load returns nothing [H]). In the core module:
  `RectTransform` (adding it replaces the object's `Transform`), `RequireComponent`, `Object.Instantiate` (tree copy; references inside the copied tree point at
  the copies; events of the copy start empty [P]), `UnityEvent`/`UnityAction`. `CanvasUiRecorder` joins every GUI pass (`GuiRecorder.Contributors`): each active
  root canvas is one draggable window of the same model, its controls one row each in hierarchy order (label, button with its caption, toggle, slider, text
  field, dropdown as choices) [H: anchors and layout groups are not laid out]; the head's answers run the control (click invokes `onClick`, a value sets
  `isOn`/`value`, text sets `text`). The Godot head draws it with the existing layer (the stand-ins are under its extern alias).
- **Text.** `ExternalGuiTextEdit.Selection`/`Selected`/`Replace`/`Wrap` (engine-neutral, tested); `ExternalClipboard` (set by the head). Godot `ExternalGuiLayer`: a text
  area wraps at its width (at a space, mid-word for one long word), keeps line breaks, takes Enter as a break; Ctrl+A selects all, Shift+arrows/Home/End select,
  Ctrl+C/X/V copy, cut and paste through the system clipboard, typing or Backspace replaces a selection; the selection is drawn. `GUIUtility.systemCopyBuffer` is the
  head's clipboard (a local buffer without a head).

## Outcome (2026-11-11)
- **Goal 0.** 1620's task doc has a Runs table (census before/after, fourth mod 8 of 8, scenes 5 of 5, corpus tests 34 of 34, both harness runs); its Outcome
  lists the tests. 1620 never recorded a quick tier or warning count; this plan's (below) is on a branch that contains 1620.
- **Census, all 27 corpus DLLs (27 of 27 load).**

  | Measure | Before (1620 + extended census) | After |
  |---|---|---|
  | Types loaded | 3,183 of 3,348 | **3,212 of 3,348** |
  | Methods compiled | 15,331 of 18,885 | **16,634 of 19,819** (more types load, so more methods are tried; failures 3,554 to 3,185) |
  | Game-side references present (every game assembly) | 6,031 of 10,397 | **6,716 of 10,397** |
  | Plan-1620 stand-in measure | 6,031 of 9,906 | 6,716 of 10,224 (the denominator grew by the three new stand-in assemblies) |
  | Distinct missing members | 3,043 | 2,720 |
  | `UnityEngine.UI` / `UIModule` / `AssetBundleModule` | 0 of 283 / 0 of 20 / 0 of 15 | **283 of 283 / 20 of 20 / 15 of 15** |
  | `UnityEngine.Camera` references (31) | 0 present | 31 present |
  | `ModuleEngines`/`EnginesFX`/`MultiModeEngine`/`ModuleRCS(FX)`/`Propellant` | all missing | none missing |
  | Near Future Propulsion | 43 of 66 methods, 124 of 147 refs | **66 of 66, 147 of 147** |
  | Dynamic Battery Storage | 250 of 365 methods, 232 of 412 game refs | 296 of 365, 321 of 412 |
  | SystemHeat | 418 of 667 methods, 361 of 747 game refs | 490 of 667, 464 of 747 |

  Still not stood in for: `ParticleSystemModule` (51 refs), `Assembly-CSharp-firstpass` (39), `AudioModule` (33), `UnityEngine` (15), `VehiclesModule` (14),
  `ImageConversionModule` (10), `Physics2DModule` (7), `UnityWebRequestWWWModule` (4). Top missing now: `KeyBinding`, `PhysicsGlobals`, `UISkinDef` (7 DLLs each), the
  `ConfigNode` node/value lists, popup dialogs, `InputLockManager`, `XKCDColors` (6).
- **Goal 1, engine from a DLL against the port** (`NearFuturePropulsionFromDllTests`). Near Future Propulsion's `VariableISPEngine` on `vasimr-125` (argon mode),
  the stand-in engine at full throttle, against the port's tuning and our sim's engine rule:

  | Efficiency | Thrust kN DLL / port | Vacuum Isp DLL / port | Argon units/s DLL / port | EC/s DLL / port |
  |---|---|---|---|---|
  | 0 % | 22.6500 / 22.6500 | 4000 / 4000 | 323.6627 / 323.6627 | 399.990 / 399.990 |
  | 25 % | 18.6750 / 19.5169 (-4.3 %) | 5000 / 5000 | 213.4888 / 223.1129 (-4.3 %) | 399.990 / 399.990 |
  | 50 % | 14.7000 / 14.7000 | 6000 / 6000 | 140.0395 / 140.0395 | 399.990 / 399.990 |
  | 100 % | 9.1800 / 9.1800 | 8000 / 8000 | 65.5899 / 65.5899 | 399.990 / 399.990 |

  Isp and power equal at 4 of 4; thrust and flow equal (0.1 %) at the three settings on a curve key, 4.3 % apart between keys: the DLL evaluates its
  `IspThrustCurve` with the stand-in `FloatCurve`, the port with our Hermite curve, and the two pick different tangents there [H which one the original uses];
  inside the owner's 10 % rule. 0 exceptions.
- **Goal 2, canvas UI.** `CanvasUiTests` (quick tier): a canvas built from code is one window with label, button, toggle, slider and text field in order; a click,
  toggle, slider value, text and a window drag reach the controls; an `Instantiate`d copy is its own window whose button reaches only the copy's listeners.
  **Dynamic Battery Storage's and SystemHeat's windows still do not open** (`ModScenarioTests`): DBS in the editor 3 addons, 1 button, pressing it gives 0 windows
  and 11 exceptions; SystemHeat 4 addons, 0 buttons, 11 exceptions. Both build their windows from prefabs in their own asset bundles (`systemsmonitor.dat`,
  `systemheatui.dat`), which the stand-in does not decode, and both stop earlier on missing game members: `GameEvents.onEditorLoad`,
  `GameEvents.onGUIEngineersReportReady`, `VesselModule`, `SystemHeatSettings`' type initialiser.
- **Goal 3, camera.** 31 of 31 `Camera` member references present; the projection maths is covered by the census only (no mod run uses it yet).
- **Goal 4, text.** `ExternalGuiTextEditTests` 4 of 4 (selection, replace, cut, paste of line breaks into one-line and multi-line fields, the length cap, wrap at
  spaces, hard breaks, mid-word). The Godot side is built (0 warnings); no harness scenario types into a mod text area yet.
- **Modhost tests with the corpus: 36 of 36** (34 before). Harness `science -science-script dmagic` (DMagic + Near Future Electrical, layer on): **24 of 24**
  (reactor IMGUI window drawn as before). Harness `editor-part-mods -mods-scene-toolbar` (Dynamic Battery Storage): **0 failures**, the mod's button in the editor
  (`editor-mod-toolbar.png`). Both background, `--audio-driver Dummy --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, temporary saves and settings.
- Build: `Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: **0 warnings, 0 errors**. Quick tier: three `Passed!` lines: ModHost 8 of 8, Data 1,325 of 1,329 (4 skipped),
  Sim 6,064 of 6,068 (4 skipped), 0 failed.

## Guesses left in
- Engine spool rule, flow kept when a mod writes it, `throttleSetting` = requested throttle, `engineID` default [H]; vacuum Isp because pressure is not mirrored [H];
  RCS forces 0 [H]; `EngineType`, camera enums, UI enums from the script reference's order [P].
- `Camera.main` at the origin, not our head's camera [H]. Canvas rows stacked, not laid out by anchors/layout groups [H]; `UIBehaviour` requires a `RectTransform` [H];
  raycasts find nothing [H]; an asset bundle loads nothing [H].
- Copy events start empty on `Instantiate` [P].

## Not done (next slice)
- Asset bundle prefabs (UnityFS decompression, the serialized objects, the mods' own behaviours on them): what DBS's and SystemHeat's windows are made of.
- `GameEvents.onEditorLoad`, `onGUIEngineersReportReady`, `VesselModule`, SystemHeat's settings initialiser; `KeyBinding`, `PhysicsGlobals`, `UISkinDef`, popup dialogs.
- The stand-in engine is not yet wired to the session: our engine's ignition, throttle and pressure are not mirrored into it, and a DLL's tuning reaches our engine
  only through the existing port (`ModuleEngineTuning`) and the saved setting. RCS forces not mirrored.
- Canvas layout (anchors, layout groups, scroll views); a harness that types into a mod text area and pastes.
- The tracking station and main menu scenes; the editor's craft in `EditorLogic.ship` (from 1620).
