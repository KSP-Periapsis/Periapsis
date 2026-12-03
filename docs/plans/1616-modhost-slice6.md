# 1616: modhost native DLL layer, slice 6 (the Godot harness run, the seismic thump, editor DLL fields that reach the craft, the reactor's controls)

**Status:** done on the experimental branch `experimental-native-modssupport` (owner: keep implementing on the experimental branch; never merged to `main`).
**Branch:** `1616-modhost-slice6`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1616-modhost-slice6-task.md`. **Builds on:** plan 1615 ("Not done").

## Goal
1. Run the Godot harness slice 5 never ran (`-harness science -science-script dmagic`, layer on, DMagic and Near Future Electrical); fix what fails. Check the
   dmagic craft without Near Future Electrical (layer flag off, mod not in the list, mod absent from the install).
2. The seismic hammer's thump reaches our ground and files its result; compared with our port.
3. A DLL field edited in the editor reaches the DLL, is saved in the `.craft` and is restored in flight.
4. Near Future Electrical's reactor controls drawn in Godot.

## Provenance (unchanged from 1610)
Mod DLL metadata, the mods' published source (DMagic's `DMSeismicHandler.makeData` and `DMSeismicHammer`, read for which biome a seismic result is named by),
our own sim. No original or engine-vendor assembly was opened, loaded or reflected over; nothing under `../unity-merged`, `../decompiled` or
`RECONSTRUCTION-NOTES.md` was read.

## Diagnosis
- **The thump (goal 2).** Measured, not guessed: the session's local up in the assembly frame (`UpInVessel`) was right when the flight began (0, 1, 0) and
  moved because **the test craft fell over**: plan 1615's fixture stood the hammer as the root with the pod on top of it, and that craft tips on the pad (the pod's
  nose 0.9999 to -0.28 of the local up over about 20 s). The attitude frame was not wrong. The **ground height was**: it was our terrain contact radius under the
  centre of mass, which on the pad is the terrain *under the deck* (6.3 m below a craft standing on the deck), and it was measured from the centre of mass while
  the provider applied it from the assembly origin (where the part poses start).
- **The biome of a seismic result.** The stand-in's biome lookup gets radians (the original's `GetAtt`) and compared them with the vessels' degrees, so with two
  vessels the nearest was arbitrary; and on the pad the stand-in's biome was empty (the pad is a facility, which went only into `landedAt`). DMagic names a
  seismic result from the biome map alone (`makeData`: `ScienceUtil.GetExperimentBiome` at the vessel's latitude and longitude when the experiment's biome mask has
  the landed bit), never from `landedAt`.

## Design
- **Ground (`DemoFreePlaySession.ExternalModules.cs`, `ExternalGroundBelowOrigin`).** The ground of a landed vessel is the plane it rests on: through its lowest point
  (our contact boxes' clearance below the centre of mass, `LowestPointBelowComMetres` for the controlled vessel, `PieceClearance` for others), square to the local
  up, given as the distance below the assembly origin along `UpInVessel` [P]. `ExternalVesselState.GroundBelowMetres` documents the new meaning.
- **Biome.** `NativeWorld.BiomeAt` converts the lookup's radians to degrees. `ExternalVesselState.Biome` is the map biome under the vessel also on a facility
  (`MapBiomeOf`; the facility stays `LandedAt`) [P]: the original's biome map has a biome under the pad.
- **Seismic test fixture.** The pod stands on the pad and the hammer is on its side, upright (its own +Y up, as a surface-attached part sits).
- **Editor fields (goal 3).** `IExternalModuleProvider.SuppliesModule`, `EditorFields(definition, craftModules)`, `EditorSetField(...)`;
  `ExternalModules.EditorFields`/`SetEditorField`. The provider builds a throwaway editor part, loads the config then the part's kept craft nodes, lists its
  `guiActiveEditor` fields that declare a slider or switch editor control; a set clamps and snaps a slider (as in flight), sets the field in its type, runs
  `onFieldChanged` with the old value, then each DLL module saves (`Save`) and those MODULE nodes replace the part's kept nodes of the supplied modules
  (`EditorAssemblyDraft.SetKeptModules`, every member of the symmetry set). `PartWindowModel.BuildEditor` draws them (sliders as sliders, switches as buttons;
  a readout that is also a control is not repeated) and `ApplyEditor` handles `ExternalField:` ids. While a provider is set,
  `ModuleSupport.ExternallyKept` keeps the craft nodes of the modules it supplies (load, draft, save, flight build), and `ExternalPartRequest.CraftModules`
  carries them to the provider, which loads them over the config when the part has no save yet, as a craft part loads [P]. Saved nodes are matched to DLL modules
  by name and occurrence (a craft's kept nodes hold other modules' nodes too).
- **Craft writer.** Kept nodes are written as copies: the action groups add their `ACTIONS` into the MODULE of the same name, and that wrote into the draft's own
  node, one more block per save.
- **Reactor (goal 4).** Its fields and controls in the part window (the original draws its control window in IMGUI; `UnityEngine.IMGUIModule` is still not stood in).
  The dmagic harness craft carries `reactor-0625` under the capacitor and the readout/control check runs on both.

## Acceptance
- `-harness science -science-script dmagic`: layer on with both mods; layer on with DMagic only; layer off; layer on with both on an install without Near Future Electrical.
- `DMagicSeismicTests` (corpus): the thump files a result whose amount equals the port's.
- `EditorDllActionTests.A_dll_field_edited_in_the_editor_is_saved_in_the_craft_and_restored_in_flight` (corpus).
- Quick tier three `Passed!` lines; `Periapsis.sln` and `godot/` 0 warnings.

## Outcome (2026-11-11)
- **Harness (goal 1):** 4 runs, all checks passed, nothing failed: both mods 9 of 9 (11 of 11 with the reactor added); DMagic only 9 of 9; layer off 6 of 6; an
  install without Near Future Electrical (the capacitor and reactor left out of the craft as missing parts) 9 of 9. Nothing needed fixing for goal 1.
- **Thump (goal 2):** the hammer's ray now meets our ground (0.60 m below the assembly origin for the pod-and-hammer craft) and DMagic's handler files the result:
  alone 24 (port 24, score 0.400 both), with an armed pod 100 m away 34.653 (port 34.653, score 0.578 vs 0.580). Subject: the DLL's `dmseismicHammer@KerbinSrfLandedShores`,
  the port's `dmseismicHammer@KerbinSrfLandedLaunchPad` (the DLL names it from the biome map, see Diagnosis; the port is left as it is).
- **Editor (goal 3):** the capacitor's `Discharge Rate` (80 to 160, default 160) is an editor slider; set to 120 the DLL holds 120, the saved craft has
  `dischargeActual = 120` in its `DischargeCapacitor` MODULE, the reloaded draft shows 120, a second save writes it once, and the flight's DLL module starts with 120.
- **Reactor (goal 4):** the part window draws its 6 readouts (power, available power, core temperature, health, life, generation) and 2 sliders (safety override,
  power percent) and its events (start, the control window toggle, fuel transfer).
- Modhost tests with the corpus: **22 of 22** (21 before). Quick tier and builds: see the task doc.

## Guesses left in
- The ground is a flat plane through the vessel's lowest contact-box point, square to the local up [P]; terrain slope is not seen [H].
- The stand-in's biome is the map biome under the vessel, facility or not [P]; between vessels the nearest vessel's biome [H] (no biome map in the stand-in).
- A craft's MODULE node is loaded over the config's before `OnStart`, as a save is [P].
- An editor switch flips; a slider snaps from its minimum by its increment [P].

## Not done (next slice)
- The reactor's own control window (IMGUI) is not drawn; its fields and controls are the part window's.
- The `science-dmagic-capacitor-window.png`/`-reactor-window.png` pictures show the boom's window on top (the check reads the window's drawn rows, which pass); the
  shot should bring the part's window to the front.
- The port's seismic subject is named by the facility on the pad, the DLL's by the map biome; the port was not changed.
- No Godot harness check drives the editor slider (the sim test does).
