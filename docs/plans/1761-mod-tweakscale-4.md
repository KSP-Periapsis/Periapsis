# Plan 1761: TweakScale through the native host, round 4 (the scale control, the set, the rescale reaching the editor)

Status: partly done. Continues `1750-mod-tweakscale.md`, `1753-mod-tweakscale-2.md` and `1757-mod-tweakscale-3.md`. Branch `mod-tweakscale-4` (from
`origin/experimental-native-modssupport` at `66d3ec1c`). Target `experimental-native-modssupport`, never `main`.

## Goal

Owner's request: scale the stock FL-T400 fuel tank to 2x (slider value 2.5 = 2 x the stock 1.25) and see it bigger and heavier. Steps: (1) the scale slider
takes TweakScale's own range and steps and 2.5 reaches the module's field; (2) the sim follows the scale (the draw, the mass in the readout, the attach
nodes, the resources), with a generic path from the native host to the editor draft and no mod name in the core (ADR-019); (3) the harness: scale to 2.5,
read the numbers before and after, save, reload, launch.

## What was found

**(1) The scale control's type (metadata, not a guess).** `Scale.dll`'s member references (read with `System.Reflection.Metadata`, a throwaway probe outside the
repo) name `UI_ScaleEdit::incrementSlide : float32[]`, `UI_ScaleEdit::intervals : float32[]`, `UI_ScaleEdit::sigFigs : int32`, `UI_ScaleEdit::unit : string`,
and `UI_FloatRange::minValue/maxValue/stepIncrement : float32`. The stand-in had `incrementSlide` as a `float`, so the module's object initializer failed
(MissingFieldException) and the slider stayed at the 0 to 1 default. Fixed: `incrementSlide` is `float[]`, `sigFigs` is `int` (`Resources.cs`).

**(2) The range comes from the intervals.** With the type fixed, the slider reads `sliderMin 0.1`, `sliderMax 20.05` (run14 checkpoint; before: 0 and 1).
`NativeModuleProvider.SliderOf` takes a scale control's range from its first and last `intervals`, its step from the smallest `incrementSlide` (a hundredth
of the range otherwise), and `SnapSlider` clamps and snaps a value to the nearest interval. A plain `UI_FloatRange` keeps its own range (unchanged).

**(3) The set reaches the module.** The slider set of 2.5 reaches `EditorSetField`, the field's `onFieldChanged` runs (non-null handler) and the field reads
2.5 on the throwaway part (run6 debug line: `wanted=2,5 now=2,5`). The saved MODULE node carries `currentScale=2.5` after the stand-in gaps below were closed
(run14 checkpoint: `keptAfter: MODULE:TweakScale currentScale=2.5`; before: `currentScale=1.25`).

**(4) Why the rescale did not happen: the module applies it in its own update, and the stand-in threw in it.** TweakScale's `OnTweakScaleChanged` ->
`HandleTweakScaleChanged` -> `ScaleAndUpdate` -> `Scaler.Scale` -> `StandardPartScaler.DoScale` runs the rescale. The throwaway editor part is not in the
engine's loop, so no `Start` or `Update` ever reached its module. A first `Update` threw a NullReferenceException (its update delegate is set in `Start`).
Each stand-in gap then stopped the rescale at the next call, in this order (each logged by `Emit` as `[modhost-native]`):

- `ModelMultiParticleFX`, `ModelParticleFX` (named as types by TweakScale's emitter updater): empty stand-in classes (`Effects.cs`) [H: no emitters].
- `UnityEngine.Transform.hasChanged` (set): a property (`Objects.cs`).
- `UnityEngine.Transform.Translate(Vector3, Transform)`: added (`Objects.cs`).
- `Part.SendEvent(string, BaseEventDetails, int)`: a no-op (`AlarmsAndToolbars.cs`) [H: no part-event listeners in the layer].
- `GameEvents.onEditorNewShipDialogDismiss`, `GameEvents.onEditorPartPlaced` (`Events.cs`), `UI_ScaleEdit.sigFigs` (above).

Run14's log has no exception on the set path any more (`grep "Method not found|Field not found"` finds only the unrelated `ShipConstruction.ShipManifest`).

**(5) The provider runs a module's Start and Update once.** `NativeModuleProvider.UpdateModules` invokes each DLL module's `Start` and `Update` once on the throwaway
part, after the set (`EditorSetField`) and before the part's numbers are read (`PartScale`). A generic engine-frame step, no mod name.

## The generic path (core, no mod name)

- `IExternalModuleProvider.PartScale(definition, craftModules)` (default null) and `ExternalModules.PartScale`; the record `ExternalPartScale(ScaleRatio,
  MassTonnes, ResourceMaxAmounts)` in `sim/World/ExternalModules.cs`.
- `NativeModuleProvider.PartScale` reads the throwaway stand-in part: mass = `prefabMass + GetModuleMass(prefabMass)` (the engine's own mass-modifier sum),
  ratio = the part transform's `localScale.x` (1 for a stock part), resources by name with their `maxAmount`.
- `PartWindowModel.Editor.cs` (the slider set): after the kept nodes are stored, `draft.SetEntryMass(member, scale.MassTonnes)`.
- `EditorAssemblyDraftCraftLoader.cs` (a craft load): the same mass for a part with kept nodes.
- Tests: `tests/Periapsis.Sim.Tests/ExternalPartScaleTests.cs` (4: no provider, a provider that reports nothing, the report reaching the caller with
  its part and modules, the values), `modhost/Tests/TweakScaleSliderTests.cs` (6: the members' types, the interval range, a range without intervals, a plain
  slider, snapping to the nearest interval, a plain slider's step).

## Harness

`editor-part-mods -mods-tweakscale -mods TweakScale` (`godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`): the default value is now 2.5 (was 200).
The checkpoint JSON gained `keptAfter` (the draft's kept MODULE node: `currentScale`, `mass`).

Runs (Godot 4.7.2 double editor, `--audio-driver Dummy --max-fps 30`, a copy of the reference install with `GameData/TweakScale` and
`999_Scale_Redist.dll` at `C:\tmp\ts4-install`; the install copy is 4,508 reference files plus the two TweakScale items):

| run | what changed | slider range | set reached | kept `currentScale` after set |
|---|---|---|---|---|
| 1 | no `-mods TweakScale` | none | no | none (no module) |
| 2 | `-mods TweakScale` | 0 to 1 | no (sigFigs/incrementSlide) | 1.25 |
| 3 | `incrementSlide` float[] | 0 to 1 | no | 1.25 |
| 4 | intervals range | 0.1 to 20.05 | value 1.25 kept | 1.25 |
| 6 | set diagnostics | 0.1 to 20.05 | 2.5 on the module | 1.25 (saved before rescale) |
| 12 | Translate, hasChanged | 0.1 to 20.05 | 2.5 | 2.5 |
| 13 | SendEvent | 0.1 to 20.05 | 2.5 | 2.5 (no exception on the set path) |
| 14 | mass from modifiers, ratio from transform | 0.1 to 20.05 | 2.5 | 2.5; draft mass 0.25 |

## Measured (run 14, the last)

- Slider: `Scale: 1.25` at value 1.25 after the set (the window re-reads the slider from the throwaway part; it still shows 1.25, see Not done).
- Draft mass before and after the set: `MassTonnes` 0.25 (stock config value) both times; `massReloadedTonnes` 0.25.
- Stand-in part `rescaleFactor` 1.25 and `mass` 0.25 (the live editor part is not rebuilt after the set, so these are the stock values, not the throwaway's).
- Pictures: `C:\tmp\ts4-shots\editor-tweakscale-set.png` (the stock tank, the `Scale: 1.25` slider at its left end, `TweakScale is: Active`,
  readout `1 part, 0.250 t dry`), `editor-tweakscale-reloaded.png` (the same after the save and reload), `run13-editor-tweakscale-set.png` (run 13, the same).
  The tank is the stock size in all three; nothing in them is bigger or heavier.
- Launch: not reached in the run (the final JSON with `launchedLanded` / `launchedMassKg` was not written).

## Not done

- **The size and the mass do not follow in the editor.** TweakScale's rescale runs without exception after this round, but the throwaway part's
  transform scale (`ScaleRatio`) and mass come out at the stock values in run 14 (`massAfterTonnes 0.25`), so the draft is unchanged. Open: which part
  object TweakScale rescales (the model's root transform or the part's), and whether its mass modifier (`IPartMassModifier`) is active at the time we read.
  The next diagnosis is a probe of the throwaway part's transform scale and `GetModuleMass` right after the update, not more stand-in gaps.
- **The part window's slider** still reads `Scale: 1.25` after the set: the window's values come from the editor's cached fields (`_editorFields`, keyed by
  the kept nodes), so a re-read is needed after the set to show 2.5. Not checked.
- **Node offsets and the drawn model.** The draft and the head do not scale a part's model or attach nodes yet (the sim reads node positions from the
  config times the part's `rescaleFactor`; a mod's rescale changes neither). Not built.
- **The resources.** `ResourceMaxAmounts` is reported by the provider but not applied to the draft's tank capacities. Not built.
- **Save and reload of a scaled part and the launch** (`launchedLanded`, `launchedMassKg`): not measured; the checkpoint before the launch is written.
- **Warnings:** the Godot project builds with no `warning CS` line. The solution's quick tier output is in the report.

## Outcome

Done: the scale control's member types (metadata-read) and its range and steps from TweakScale's intervals; the set reaches the module (2.5 kept in the craft
node); the rescale path runs without an exception (eight stand-in gaps closed, listed above); a generic `PartScale` report from the native host to the
editor draft (mass on the set and on a craft load); tests (10 new). Partly: the scale's visible effect (size, mass, window readout) is not yet there (see Not
done). Not done: the bigger model, the attach nodes, the resources, the launch.
