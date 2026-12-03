# Plan 1729: FerramAerospaceResearch on the native host: its patches no longer take the stock lift away

**Status:** implemented on branch `1729-far-native` (uncommitted until the squash merge into `experimental-native-modssupport`). **Follows:** plan 1728 (the hand-written port was removed, and with it the port's patch guard), plan 1649 (the patch guard), plans 1659, 1673 and 1681 to 1682 (FAR's DLL on the native host).

## Problem

Plan 1728 removed the FAR port under `mods/`. That port declared a `PatchGuard` for the folder `FerramAerospaceResearch` (its kept modules and part keys), and `ModPlugins.PatchGuards` was the only source of guards. With the port gone, the guard list is empty, so the data layer's patch applier (`data/Patch/Dialect/PatchApplier.cs`) applies every FAR patch whole. FAR's patches delete the stock `ModuleLiftingSurface`, `ModuleControlSurface`, `ModuleCargoBay` and rename `ModuleParachute` on parts. Our aerodynamics reads those modules, so a FAR craft loses its lift in our simulation.

The native host does not change this. Its ModuleManager runs with zero patches (`modhost/README.md`, plan 1631: "our sim applies the patches"), so every patch that reaches the craft goes through our applier.

## What the native host does with FAR today

Measured by reading `modhost/README.md` and the plans it lists, and the code paths they name. I did not start a Godot harness run in this plan (see "Not done").

- FAR's DLL loads on the native host and its modules can run: plan 1659 has a flight get through its frames, plan 1665 runs its flight model on a flying craft (the Aeris 4A at 1,000 m, 100 m/s, 5 degrees: 38.8 kN lift, 4.1 kN drag, ours 164.0 and 38.7 kN), plan 1673 flies the craft on its forces when `PERIAPSIS_MODHOST_NATIVE_AERO=1`, and plans 1681 and 1682 fly a turn with it.
- That aero is opt-in (`ExternalModules.ReplaceAerodynamics`). With the layer off, which is the default (`PERIAPSIS_MODHOST_NATIVE` unset), the craft flies on our aerodynamics, and the lift our aerodynamics reads comes from the part's stock modules.
- So with the layer off, FAR's patches are the whole problem. With the layer on and the hosted aero off, the same.

Numbers, on the read-only mod copy (`KSP-modtest/GameData`, 1,435 `PART` nodes in both runs; counts of parts that carry the module after patching, from `ConfigDatabase.Build`):

| Module | Unpatched | HEAD (1728) | This plan |
|---|---|---|---|
| `ModuleLiftingSurface` | 124 | 18 | 124 |
| `ModuleControlSurface` | 37 | 17 | 37 |
| `ModuleCargoBay` | 63 | 14 | 63 |
| `ModuleParachute` | 5 | 0 | 5 |

`PatchReport.Guarded` at HEAD: 0 lines. After this plan: 1,078 lines, held back by folder: FerramAerospaceResearch 706, Mk2Expansion 333, B9_Aerospace 32, NearFutureSpacecraft 7.

## Choice

A generic, data-driven rule in the data layer, not a native-host route. Reasons:

- The owner's rule: the core names no mod, and the native API is the only mod support. A rule that reads the folder's own files names no mod.
- Making FAR's own aero fly by default would replace our lift with a model that gives about a quarter of the stock lift for the same plane (plan 1681), so the craft would fly worse, and it needs the native layer on, which is off by default.
- The patch guard is the mechanism that already exists (plan 1649) and it is the only place where the patches are applied, so the rule goes there.

The rule (`data/Mods/ModelPatchGuard.cs`, `PatchApplier.GuardOf`):

1. A non-stock top-level folder of `GameData` that holds a plugin DLL (`*.dll`, read by file name, never opened) gets the guard. Its patch statements do not delete or rename the `MODULE`s in `KeptModules` (`ModuleLiftingSurface`, `ModuleControlSurface`, `ModuleAeroSurface`, `ModuleCargoBay`, `ModuleParachute`) and do not change the part keys in `KeptPartKeys` (the drag fallbacks, the wing and control-surface numbers, the part class, the parachute sounds). Everything else applies: the mod's own modules are added and its other settings are kept.
2. A statement gated on such a folder (`NEEDS[<folder>]`) is guarded the same way while that folder is present. The gate is closed without the folder, so the statement does not run at all.
3. The explicit `IPeriapsisMod.PatchGuards` list still works and takes precedence; it is empty now.

The lists are the modules and keys our sim and data layer read (`sim/Aero`, `data/Parts/LiftingSurfaceData`, the parachute code, the drag keys). Their names are data literals a config must match.

Which folders the rule touches, measured by grep on the copy before the change: only folders with a DLL that delete these modules: FerramAerospaceResearch (59 lifting-surface deletion statements in its file; 44 of them reach a part of this install, the rest name parts it lacks) and NearFutureSpacecraft (its 9 deletions are gated on `NEEDS[FerramAerospaceResearch]`). Config-only folders (B9_Aerospace, Mk2Expansion) are not guarded by file presence; they are caught only through rule 2, which is the same FAR gate.

## Result

- `tests/Periapsis.Data.Tests/ModelPatchGuardTests.cs`: 4 fixture tests (quick tier) and 1 corpus test (`Tier=Install`, reads `PERIAPSIS_MOD_CORPUS`, read only).
- On the copy, lifting surfaces 18 to 124 (raw 124), control surfaces 17 to 37, cargo bays 14 to 63, parachutes 0 to 5. No part loses its stock lift, control or cargo module.
- The guarded statements of Mk2Expansion (333) are key changes under a FAR gate, which the patch guard holds back. They include the drag keys (`maximum_drag`, `minimum_drag`, `angularDrag`) that the port's list named, so Mk2 parts keep their stock values for those keys. Whether our model reads those keys was not verified in this plan; the list is the old port's, and it is the first thing to check if Mk2 drag looks wrong.

## Not done and still lost

- FAR's own aerodynamics do not fly on the default path (the native aero stays opt-in). The craft flies on ours, with stock lift, not on FAR's model.
- The native aero path (`PERIAPSIS_MODHOST_NATIVE_AERO=1`) was not run in this plan; the held statements may change its forces (its stand-in modules still see the stock lift modules now).
- FAR's renamed parachute (`RealChuteFAR`) is held back: the stock parachute runs instead. RealChuteLite's own parts are not measured.
- Part keys that FAR changes outside `KeptPartKeys` are still applied.
- `KzFairingBaseShielding` (a FAR cargo-bay kept module in the old port) is not in the rule (not measured in this plan).
- The harness and a flight with FAR on the native host were not run: no Godot run in this plan (time), so the in-game effect of the restored lift is measured in the data layer only.
- Mods without a DLL that replace these modules on purpose are applied whole (by design: the rule follows the plugin).
