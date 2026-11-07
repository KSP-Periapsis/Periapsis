# Plan 1522: mod support into per-mod folders (first slice)

**Status:** first slice done. **Branch:** 1522-mods-folder-restructure. **Stub:** `backlog/mods-folder-restructure.md` (what is left).

## Problem
Mod support was scattered: module definitions in `data/Parts/Modules/`, literal mod module names at call sites (plans 1496 and 1513 each fixed the same literal-name mistake at about ten places), mod names in `sim/` and the head. The AGENTS.md rule of 2026-11-06 asks for `mods/<ModName>/` per mod behind one core registry.

## Decision
ADR-019 (`docs/07-architecture-decisions.md`): `mods/<ModName>/Sim/` projects (`Periapsis.Mod.<ModName>`), found by `ModPlugins` (assemblies named `Periapsis.Mod.*`, loaded or beside the program), listed in one file (`mods/Mods.props`) that the head, tools and tests import. A mod implements `IPeriapsisMod` (`Modules`, `Aliases`). Stock-job modules are aliases read through `ModuleFamilies`.

## Slice landed (no behaviour change)
- Core: `data/Mods/IPeriapsisMod.cs`, `data/Mods/ModPlugins.cs`, `data/Parts/Modules/ModuleFamilies.cs`; `ModuleBehaviourRegistry` takes every installed mod's modules into its built-in set (so `BuiltInNames`, the modding reference and the unsupported-module report are unchanged) and exposes `Number`/`Bool` publicly for mod projects.
- `mods/DMagic/Sim`: the DMagic science modules moved out of `data/` (namespace `Periapsis.Mod.DMagic`).
- `mods/ReStock/Sim`: `Aliases.cs` with `ModuleRestockLaunchClamp` = `LaunchClamp` and `ModuleRestockLinkedMesh` = `CModuleLinkedMesh`. `LaunchClampData.IsClampModule`, `LinkedMeshData.IsLinkedMeshModule` and `PartStagingEligibility` (stage action, decoupler and deploy sets) ask `ModuleFamilies`; the `ModdedModuleName` constants and the literal `ModuleRestockLaunchClamp` set entries are gone.
- `mods/Mods.props` imported by the Godot head, Headless, ModdingDoc, Validate and both test projects.
- `ModRegistryTests`.

## Not in this slice
Firespitter (rotor model reaches the session, wheel reader, `PropSpinSpec.Firespitter`), the mod modules of plan 1464 (WBI and SCANsat mixed in `AeronauticsModules`), `ModuleRestockDepthMask` and other ReStock-only data, `Head/` projects for mod-specific drawing and harness checks, the mod name tables in `sim/Docs` and the compatibility page read from the folders. Listed in the stub.

## Tests
Quick tier (Data 1300 passed, Sim 5766 passed, 1 skipped: the mod-corpus table), plus with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` the mod, DMagic, Firespitter, Aeronautics, modding-surface, launch clamp, fuel line, staging tests (no skips). Builds: sim and godot at 0 warnings.
