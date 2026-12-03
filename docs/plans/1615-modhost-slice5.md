# 1615: modhost native DLL layer, slice 5 (converters and reactors, seismic hammer and pod, editor DLL fields, a harness check that draws something)

**Status:** done on the experimental branch `experimental-native-modssupport` (owner: keep implementing on the experimental branch; never merged to `main`).
**Branch:** `1615-modhost-slice5`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1615-modhost-slice5-task.md`. **Builds on:** plan 1614 ("Not done").

## Goal
1. Near Future Electrical's converters and reactors from their DLL: stand-ins for `BaseConverter`/`ModuleResourceConverter`, `FloatCurve`, `ModuleCoreHeat`;
   compared with our native port where one exists.
2. Minimal `Renderer`/`Material` stand-ins so DMagic's seismic hammer and pod load and run; the pairing end to end, compared with our port.
3. A DLL module's fields in the editor's part window.
4. The Godot harness check for DLL readouts must check something (the boom shows none).

## Provenance (unchanged from 1610)
Mod DLL metadata (`docs/analysis-tools/modsigs`), the mods' published source (DMagic Orbital Science's hammer, pod and seismic handler, read for what they
call and when), the archived modder API reference for behaviour labelled `[P]`, our own sim. No original or engine-vendor assembly was opened, loaded or
reflected over; nothing under `../unity-merged`, `../decompiled` or `RECONSTRUCTION-NOTES.md` was read. Tests reflect only over the mods' own types.

## Design
- **Converters (`modhost/Stubs/Assembly-CSharp/Converters.cs`).** `ResourceRatio`, `ConversionRecipe`, `BaseConverter` (inputs, outputs and requirements from
  the config's `INPUT_RESOURCE`/`OUTPUT_RESOURCE`/`REQUIRED_RESOURCE`, the rate limited by the scarcest input and the fullest output, start/stop events and
  actions, `AutoShutdown`, the temperature modifier), `ModuleResourceConverter`, `FloatCurve` (a self-loading field type: `PartModule.Load` reads the child
  node of the field's name), `ModuleCoreHeat` (core temperature, `AddEnergyToCore`, the radiators' pull ignored `[H]`). `NativeModuleProvider.StandInStockModules`
  runs a stock MODULE name as the stand-in class of that name, so the stand-in base can be measured against our port on a stock part.
- **Engine objects.** `Renderer`, `MeshRenderer`, `SkinnedMeshRenderer`, `Material` (colours and numbers read back as set), `Shader`, `Texture`, `Texture2D`, `Light`
  (`Stubs/UnityEngine.CoreModule/Rendering.cs`), `Rect`/`RectOffset`, `KeyCode`; `UnityEngine.InputLegacyModule` (`Input`, nothing pressed). The part's model
  objects are built from its `.mu` files by our model reader (names, local poses, a renderer where a non-collider mesh is, a light with the file's values).
  Correction: a component's `name` is its game object's (script reference); before, the transforms our host made were nameless, so `FindModelTransform`
  found nothing on them.
- **Game API.** `TimeWarp` is an object (`fetch` a static field, as NearFutureElectrical.dll references it; `warpRates`, `current_rate_index` refreshed each step),
  `FlightCtrlState` (`mainThrottle` from the session), `Vessel.externalTemperature`/`angularVelocity`, `Part.thermalConvectionFlux`/`thermalRadiationFlux`/`dragVectorMag`,
  `PartModuleList.GetModule(int)`, `BaseFieldList` enumerates with the list's struct enumerator (the bound signature), `KSPUtil.dateTimeFormatter`
  (`IDateTimeFormatter`, a 6-hour day and 426-day year `[P]`), `GameDatabase.GetTexture`, the toolbar (`ApplicationLauncher`, never `Ready`) and its two events.
  Each module's `snapshot` field is its entry in the part's `protoPartSnapshot` (DMagic's seismic handler reads both).
- **Culture.** Every call into mod code (`Send`, `Guard`, a coroutine step) runs under the invariant culture and restores the caller's. On this machine
  (comma decimal separator) DMagic's `float.TryParse("0.4")` gave 0, so every seismic score was 0 `[P]`: the original's runtime parses invariantly.
- **Ground ray.** `Physics.Raycast` asks a host hook (`Physics.PeriapsisGround`): a plane `GroundBelowMetres` below the nearest landed vessel, square to
  `UpInVessel` (the local up in the vessel's assembly frame through its attitude, as the servo load does). Correction: part poses were mapped with plan 1612's
  inertial Y/Z swap; the assembly frame holds the craft file's numbers, which is the original's part frame, so a pose is now taken as is `[P]`.
- **Editor.** `ExternalEditorPart.Readouts` (the `guiActiveEditor` fields after `OnStart(Editor)`), `ExternalModules.EditorReadouts(def)`, info lines in
  `PartWindowModel.BuildEditor` (`ext:<label>`). Edits in the editor do not reach the DLL yet.
- **Harness.** The dmagic science craft carries a Near Future Electrical capacitor under the pod; with the layer on and `PERIAPSIS_MODHOST_NATIVE_MODS` listing
  `NearFutureElectrical`, a new check requires at least one DLL readout and one control on the capacitor and all of them drawn.

## Acceptance
- `NearFutureReactorTests` (corpus): the stand-in converter runs the stock fuel cell like the port; the legacy fission reactor from its DLL.
- `DMagicSeismicTests` (corpus): the hammer alone, and with an armed pod 100 m away, scored by DMagic's handler like the port.
- `EditorDllActionTests.Dll_editor_fields_are_the_editor_part_windows_lines` (corpus).
- `-harness science -science-script dmagic` with `PERIAPSIS_MODHOST_NATIVE=1` and both mods.
- Quick tier three `Passed!` lines; `Periapsis.sln` and `godot/` 0 warnings.

## Outcome (2026-11-11)
See the task doc for the runs. Goals 1, 3 and 4 are in; goal 2 is in up to the thump (see "Not done").
- **Fuel cell (stock part, stand-in base vs port), 10 s:** liquid fuel 0.01687 vs 0.01688, oxidizer 0.02062 vs 0.02063, charge 14.9983 vs 14.9982 (within 0.1 %).
- **Fission reactor (`reactor-0625`) from NearFutureElectrical.dll, 60 s at 100 %:** enriched uranium used 1.4345e-5, equal to the config rate x power x time
  (1.4345e-5); depleted fuel made the same; core 287.6 K to 616.3 K; available power 106.6 kW; generation 42.6 EC/s; 0 DLL exceptions; 0 of 12 part module
  classes fail to load (3 type-load failures before `Rect`). No native port of the reactor exists, so this is against its own config.
- **Seismic:** hammer alone, DMagic's handler score 0.400, port 0.400 (amount 24 of full 60); with an armed pod 100 m away 0.5775 (readout 58 %), port 0.5776
  (amount 34.65). 0 DLL exceptions. DMagic pairs only pods on another vessel and finds them at the scene start (its own rule), so the test places the pod
  vessel before the first step.
- **Editor:** the capacitor's `Discharge Rate: 160` is its editor line; the reactor shows no editor field.
- Modhost tests with the corpus: **21 of 21** passed (16 before). Godot harness: see the task doc.

## Guesses left in
- Core heat: the radiators' pull and the reactor's heat curve beyond what its config names are not modelled `[H]`; the calendar is 6 h / 426 d `[P]`.
- The ground for a ray is a flat plane under the nearest landed vessel `[H]`; its height is from the vessel's position to our contact radius `[H]`.
- Part poses in the original's frame without change `[P]`; the vessel object is not turned `[H]`.
- Toolbar never ready, no key ever down, the toolbar's scene flags (only "never" and "all") `[H]`.
- Mod code under the invariant culture `[P]`.

## Not done (next slice)
- **The thump.** The hammer's ray (`-forward` of its casing, 4.8 m) never meets our ground plane: the local up `UpInVessel` comes out along the craft's -Z
  for an upright craft on the pad and the ground 6.3 m below its centre, so either the attitude frame or the contact height is not what the plane assumes. The
  result stays unfiled; the score (what the result is scaled by) is proven. Next: measure the up and height against a part on the ground in a known pose.
- Editor edits of a DLL field (a slider in the editor) do not reach the DLL or the craft file.
- The reactor's control window (an IMGUI window) is not drawn; `UnityEngine.IMGUIModule` is not stood in.
