# 1660: modhost breadth: test copies under the test temp root, the aerodynamics mod's flight windows whole, its self-parent, the autopilot menu, the building-levels mod

**Branch:** `1660-modhost-breadth`, squashed onto `experimental-native-modssupport`. **ADR:** ADR-020 (branch scope).
**Task doc:** `1660-modhost-breadth-task.md`. **Builds on:** plan 1659.

## Goal
In order: (1) the tests' mod-folder copies go under the test temp root and are deleted at exit; (2) the aerodynamics mod's Flight Data window draws all its
rows, its settings window's stability-assist group opens in the harness, the cause of its "vessel under its own child" parent call, its flight model if
feasible; (3) the autopilot menu open at the start of a run; (4) the census's next mod with missing members. Owner priority: more mods working; no performance work.

## Provenance
The mods' own logs and the harness's recorded windows; `modsigs` on the mod DLLs; the published open-source code of the autopilot's menu, the aerodynamics
mod's vessel module and drop-down, and the building-levels mod's addon, read as plain-language summaries (no code copied). No original or engine-vendor
assembly opened; no decompiled source read.

## Design and findings
- **Test temp [C].** `CorpusCopy.RunRoot` is `run-<pid>-<id>` under plan 1632's base (`C:\tmp\periapsis-tests` on Windows, `<temp>/periapsis-tests`
  elsewhere, or `PERIAPSIS_TEST_TEMP`), deleted at process exit (read-only flags cleared first), and a run folder whose process is gone is deleted by the
  next run; the naming is `TestTemp`'s on `main`, so either sweeps the other's leftovers. The 17 other modhost test files that made folders under
  `Path.GetTempPath()` (and never deleted them) now make them under `RunRoot` too. This branch does not have `main`'s `TestTemp` class; the rule is
  repeated in `CorpusCopy`.
- **Flight Data rows [C].** The window's rows are two boxes whose text is many lines (`\r\n` and `\n`); the recorder sized them right (34 lines), but the
  Godot layer drew text with one `DrawString`, which drew only the first line. `ExternalGuiLayer.Text` now draws each line (vertical alignment kept).
  Harness: `flightDataRows` 34, picture shows every row.
- **Stability-assist group [C].** The settings group selector is a drop-down whose list closes on any GUI call while the pointer is outside the button
  and the list (its published source); the stand-in `Input.mousePosition` was always the origin, so the list closed before it was drawn. The provider now
  puts the pointer on a pressed control (`Input.PeriapsisPointer`, the control's centre, origin bottom left). The harness opens the drop-down, picks
  "Stab Aug" and checks the window shows that group (`flight-aero-stability-group.png`: the roll gains).
- **"Vessel under its own child" [C].** The refused call's frames name the mod's vessel module's `OnStart`, and both ends were the vessel object: the
  module adds a component to its own object and parents that component's transform to its own transform, which is the same transform (its published
  source). So plan 1659's hypothesis (a stand-in vessel placed differently) is refuted: it is a parent set to itself. The stand-in now treats that as a
  no-op [H: what the engine does]; a descendant parent is still refused with an error, which now names the parent and the calling frames. Harness: 0
  refusals, flight passes.
- **Its flight model: not hosted [C: measured].** Its vessel module's exposure component throws in `Awake` (`BoundsRenderer.Get`) and on vessel events
  (`VehicleExposure.ResetParts`), and its geometry needs part meshes and the voxel threads; reporting forces would be a slice of its own. Our aerodynamics
  stays the flight's (plan 1648 option b).
- **Autopilot menu open at start [C].** The menu's window state (`windowStat`, with its position) is a global persistent field of the mod, saved into
  `PluginData/MechJeb2/mechjeb_settings_global.cfg` beside its DLL and restored on load (its published source). A fresh copy has no such file and the menu
  starts hidden (the corpus tests: `stat=HIDDEN`); the harness runs reused one copy of the corpus (plan 1642's had `windowStat = CLOSING` saved), so a run
  started with what the previous run left. Not a layer bug: the original restores it the same way. Harness runs should use a fresh copy; the harness check
  keeps its "press again if it was up" step.
- **Building-levels mod (CustomBarnKit) [C].** The census's top runtime mod with gaps (125 of 202 references, 37 of 60 methods, and 9 overrides of
  non-virtual stand-in methods). New `Stubs/Assembly-CSharp/Facilities.cs`: `DoubleCurve`, the `Upgradeables` facility objects, `ScenarioUpgradeableFacilities.protoUpgradeables`,
  `GameParameters.AdvancedParams`, `CommNet.CommNetParams`/`CommNetNetwork`, `KSCUpgradeableLevelText`, `ModuleEvaChute`; `GameVariables` is a component
  with its fields and every limit virtual (the mod's subclass overrides 30). A fresh world gives the instance an object of its own (the mod adds its
  subclass to it). Census: **209 of 209** references, **60 of 60** methods; its space-centre addon replaces the instance with `CustomGameVariables`, 0
  exceptions (`CustomBarnKitFromDllTests`). Whether our hub reads the mod's limits is not wired (the head's facility rules are ours).
- **Main:** nothing found that belongs to `main`.

## Outcome (2026-11-14)
See the task doc's Runs. Census after: types 7,695/7,900, methods 66,037/67,964 (was 66,012), stand-in references 24,205/27,901 (was 24,115/27,893), distinct
missing 3,442 (was 3,519).

## Not done (next slice)
- The aerodynamics mod's flight model (forces); its exposure component's `Awake` exception.
- The building-levels mod's limits reaching our editor and hub; its facility objects (our buildings are not stand-in objects).
- KSPCommunityFixes' `RetractableLadder` type (a patch-only mod's part module; logged per flight).
