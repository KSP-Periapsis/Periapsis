# Plan 1525: mod support into per-mod folders (second slice)

**Status:** done. **Branch:** 1525-mods-restructure-2. **Stub:** `backlog/mods-folder-restructure.md` (what is left). **Follows:** plan 1522 (registry, DMagic, ReStock aliases), plan 1524 (mods load in their own load context).

## Problem
Plan 1464's `AeronauticsModules.cs` mixed three mods (WBI, Animated Intakes, SCANsat) in the core; `DepthMaskData` was ReStock-only data in `data/`; the modding-surface table held every mod's rows in `sim/Docs`; the sim named the hover module and the SCANsat resource display.

## Decision (no behaviour change)
- **Split by mod:** `mods/WBI/Sim` (`HoverControllerDefinition`, `PropSpinnerDefinition`), `mods/AnimatedIntakes/Sim` (`AnimatedIntakeDefinition`), `mods/SCANsat/Sim` (`ScanResourceDisplayDefinition`; the scanner, coverage and experiment modules stay in the core, the sim's scan layer reads them). Each has an `IPeriapsisMod`.
- **Core hooks instead of module names in the sim:** `ModuleBehaviourDefinition.ClimbHold` (`ClimbHoldSpec`: module name, switch, target key, throttle rule; read through `ModuleBehaviourRegistry.ClimbHoldOf`) replaces the session's `HoverControllerDefinition` references; `ModuleBehaviourDefinition.ReadsScanWhenLanded` (`ModuleBehaviourRegistry.ReadsScanWhenLanded`) replaces the `ScanResourceDisplayDefinition.ModuleName` test in `ContextFor`.
- **ReStock:** `DepthMaskData` moved to `mods/ReStock/Sim`; `IPeriapsisMod.HiddenObjects(part)` (aggregated by `ModPlugins.HiddenObjectsOf`) is what `PartVisibility.HideDepthMasks` asks.
- **Doc rows:** `IPeriapsisMod.ModuleNotes` (`ModuleDocNote`) holds each mod's rows of the modding-surface table (DMagic, WBI, Animated Intakes, SCANsat resource display); `ModdingSurfaceDoc.Modules()` merges them (generated block of `docs/42` unchanged).
- The five mod projects are in `Periapsis.sln` (solution folder `mods`) and in `mods/Mods.props`.

## Not in this slice
Firespitter (the core hooks are not generic yet: `FsRpm` in `DemoEngineModule` and the session, `FsWheelDefinition` in `WheelPartData`, `PartPoseRules`, `PartModelData`, `PropSpinSpec.Firespitter`), the SCANsat scanner/coverage/experiment modules, SystemHeat, antenna feed and state-driver families, `ModuleRestockModifyFairingMaterials` (only named in the compatibility notes), `Head/` projects, `ModCompatibilityNotes` rows and `ScienceModuleRules` (the DMagic rules). Listed in the stub.

## Tests
Quick tier: Data 1304 passed, 2 failed (`PatchOracle669Tests`, which compares the patch engine with the modded copy's own cache: the same two fail without this change, nothing in them reads modules), Sim 5767 passed. Targeted with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS`: Aeronautics, DMagic, Firespitter, modding-surface, mod registry, ScanSat, launch clamp, hover (89 passed, 0 skipped), mod part model rules and mod registry (Data, 12 passed). Builds: `Periapsis.sln` and `godot/Periapsis.Godot.csproj` at 0 warnings.
Harness: `-harness editor-catalogue -install <modded copy>` on this branch and on `origin/main` (godot editor, mods loaded from their own context): the same 8 failures on both (7 one-colour previews of modded parts, the search check), the part catalogue builds, no `WBIHoverController`/DMagic module in the unsupported-module report.
