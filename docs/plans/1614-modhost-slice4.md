# 1614: modhost native DLL layer, slice 4 (part-window fields, editor action groups, heat, vessel switch, unloaded vessels)

**Status:** done on the experimental branch `experimental-native-modssupport` (owner 2026-11-11: "keep implementing, merge into the experimental branch"; never merged to `main`).
**Branch:** `1614-modhost-slice4`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1614-modhost-slice4-task.md`. **Builds on:** plans 1610, 1611, 1612 (its "Next slice" list).

## Goal
1. The part window shows a DLL module's readouts and its sliders (`UI_FloatRange`) and switches (`UI_Toggle`) for fields with `guiActive`; an edit reaches the
   module's field.
2. The editor offers a DLL module's actions for action groups; the assignment is saved in the `.craft` and fires in flight.
3. A DLL's `AddThermalFlux` heats the part in our thermal model, and the part's `temperature` reads ours.
4. More of Near Future Electrical (converters, reactors) from the DLL.
5. A vessel switch keeps each stand-in vessel's state; crafts beyond the load range appear as unloaded vessels (`ProtoVessel`s) for addons.

## Provenance (unchanged from 1610 to 1612)
Mod DLL metadata (`docs/analysis-tools/modsigs`), the archived modder API reference for behaviour labelled `[P]`, our own sim. No original or engine-vendor
assembly was opened, loaded or reflected over; nothing under `../unity-merged`, `../decompiled` or `RECONSTRUCTION-NOTES.md` was read. The one reflection a test
does is over DMagic's own addon type (the mod's DLL), to print its collection sizes.

## Design
- **Hook (`sim/World/ExternalModules.cs`).** New default interface members, so a slice-3 provider still compiles: `IExternalPart.Fields(controlled)`
  (`ExternalField`: id, module, name, label, `ExternalFieldKind` Slider/Toggle, value, range, step, text), `SetField(id, value)`, `TakeHeatKw()`;
  `IExternalModuleProvider.DescribePart(definition)` (`ExternalEditorPart`: actions, supplied MODULE names, replaces-the-deploy-toggle) and
  `MirrorUnloaded(vessels)` (`ExternalUnloadedVessel`, `ExternalUnloadedPart`). `ExternalVesselState.PartTemperatures`. `ExternalModules.EditorActions(def)`:
  the catalogued actions less the port's duplicates plus the DLL's (kind `External`), kept per definition and provider.
- **Session.** `ExternalFields(vessel, part)`; part-window id `ExternalField:<id>` (`ExecuteAction` with the slider's value; a switch's button flips it).
  `PartWindowModel.Build` adds the DLL readouts as info lines (`ext:<label>`) and its sliders as slider rows (the Godot window already draws both); switches
  are buttons ("Label: On"). The port's own readouts of a module the DLL supplies are hidden (`GetModuleStatuses`), as its buttons already were.
  Heat: after the external step the DLL's kW go into `_externalHeatWatts` (controlled vessel only) and `StepThermal` adds them beside the ports' module heat.
  Unloaded: once a second (`ExternalUnloadedPeriodSeconds`) and whenever the set of loaded vessels changes, every craft not loaded goes to `MirrorUnloaded`
  with each part's definition and saved module state.
- **Editor.** `EditorActionGroups.ActionsOf`/`Contents` read `ExternalModules.EditorActions`; the craft writer already wrote every override, and the flight
  reader already kept unknown keys, so the `(module, ordinal, action)` key round-trips. The Godot editor installs the provider when the layer is on.
- **Provider (`modhost/Runtime`).** `Fields`/`SetField` (a field is a control when it declares a `UI_Control` attribute whose scene includes flight: a host-only
  `BaseField.PeriapsisDeclaredControl`; value clamped and snapped to the increment, then `onFieldChanged(field, old)`); such a field is not also a readout.
  Before each tick the parts' `temperature` and `skinTemperature` are set from ours and `ThermalFluxKw` cleared; after it, the tick's flux is collected.
  `DescribePart` builds a throwaway part in `StartState.Editor` on an editor stand-in vessel, reads its actions, removes it (kept per part name).
  `MirrorUnloaded` keeps one stand-in per unloaded craft (`loaded` false, body, latitude, longitude, altitude, situation) whose `protoVessel` has a
  `ProtoPartSnapshot` per part with a DLL module: its saved MODULE nodes, or its config's when it was never loaded. A craft coming into range drops its unloaded
  stand-in (`NativeWorld.VesselFor`). A world made by the editor gets the session's science data later (`NativeWorld.SupplyScience`).

## Acceptance
- `NearFutureCapacitorTests.Capacitor_fields_edit_the_dll_and_its_discharge_heat_reaches_our_thermal_model` (corpus).
- `EditorDllActionTests` (corpus): editor list, craft text, flight group.
- `NativeFlightWorldTests.A_vessel_switch_keeps_each_stand_in_vessels_dll_state`, `...A_craft_beyond_the_load_range_is_an_unloaded_vessel...` (corpus).
- `-harness science -science-script dmagic` with `PERIAPSIS_MODHOST_NATIVE=1`: every check, including the new "window draws every DLL readout, slider and switch".
- Quick tier unchanged; `Periapsis.sln` and `godot/` 0 warnings.

## Outcome (2026-11-11)
Goals 1, 2, 3 and 5 are in; goal 4 (more Near Future Electrical) is not (see "Not done").
- **Part-window fields (goal 1):** the Near Future Electrical capacitor's DLL fields reach the window as readouts (`ext:` info lines), sliders and switches;
  a slider edit to the middle of its range lands in the DLL field within one increment and a switch flips (`NearFutureCapacitorTests`, corpus).
- **Editor action groups (goal 2):** DMagic's DLL actions are in the editor's list without the port's duplicates (no animation toggle, no deploy/reset
  duplicates), the assignment is written to the `.craft` and fires from the group in flight, 0 DLL exceptions (`EditorDllActionTests`, corpus).
- **Heat (goal 3):** with heat turned on in the test's copy of the capacitor's data (50 kW; the mod ships it off), a discharge from the DLL warms the part in
  our thermal model as the port's discharge does.
- **Vessel switch and unloaded vessels (goal 5):** switching keeps each stand-in vessel's DLL state; a craft past the load range is an unloaded stand-in
  whose `protoVessel` carries its DLL modules' saved nodes (`NativeFlightWorldTests`, corpus).
- Modhost tests with the corpus: **16 of 16** passed. Godot `-harness science -science-script dmagic` with `PERIAPSIS_MODHOST_NATIVE=1` (modded copy as
  the install): **9 of 9** checks passed; the new "window draws every DLL readout, slider and switch" check passes vacuously on the magnetometer, whose
  DLL module has no `guiActive` field (0 readouts, 0 fields). `Periapsis.sln` and `godot/` with `--no-incremental`: 0 warnings, 0 errors.

## Guesses left in
- A switch with no `enabledText`/`disabledText` reads "On"/"Off" `[H]`; a field's control is offered only on the controlled vessel `[H]`; a slider value is
  snapped to its increment from the minimum `[P]`.
- Interior and skin temperature of the stand-in part are both our interior value `[H]`; flux added outside a tick (a button press) is dropped `[H]`; the heat of a
  step reaches the thermal step of the same frame or the next, depending on the session's order (one step late at most) `[H]`.
- In the editor, a DLL module that holds science keeps its run/reset/review as the port's (science role) `[H]`.
- An unloaded craft's never-loaded part shows its config MODULE nodes as its module snapshots `[H]`; unloaded vessels are refreshed once a second `[H]`.

## Not done (next slice)
- **Near Future Electrical converters and reactors (goal 4):** not started. They need `BaseConverter`/`ModuleResourceConverter`, `FloatCurve`, `ModuleCoreHeat`
  stand-ins; the capacitor stays the one NFE module proven.
- **DMagic's seismic pairing end to end:** the unloaded vessels are there, but DMagic's hammer and pod modules throw on `UnityEngine.Renderer`/`Material`
  (not built), so their pairing was not exercised; the test uses the magnetometer.
- Editor sliders and switches (`uiControlEditor`, `guiActiveEditor`): the editor part window shows no DLL fields yet.
