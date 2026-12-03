# Plan 2073: the FTX-2 fuel duct no longer stretches in the editor (ReStock)

**Status:** fix in place, quick tier and targeted tests green; harness acceptance not run (see Outcome). **Branch:** 2073-fuel-duct-stretch (from `experimental-native-modssupport`).

## Problem
Owner, gameplay regression: in the vessel editor the FTX-2 External Fuel Duct (`fuelLine`) sits as a lump, like a static part. It does not stretch to its target. It worked before. Plan 1496 had fixed the same symptom for a ReStock install, so this is a regression of that fix.

## Cause
ReStock replaces the stock `CModuleLinkedMesh` of `fuelLine` (and `strutConnector`) with `ModuleRestockLinkedMesh`, same transform keys, new transform names (`line`, `pipe_target_anchor`, ...). Plan 1496 made compound recognition accept that name through a ReStock alias in `ModuleFamilies`, which plan 1522 put under `mods/ReStock`.

Plan 1728 (commit `48752cdd`, "drop the hand-written mod support; the native host runs the mods' DLLs") deleted `mods/ReStock/Sim/Aliases.cs`. The alias went with it. `LinkedMeshData.IsLinkedMeshModule("ModuleRestockLinkedMesh")` became false, so a patched duct was not a compound part:
- `LinkedMeshData.TryParse` found no linked-mesh module, so `LinkedMeshNodes.Capture` (godot/Scripts/LinkedMeshNodes.cs) returned null and `Apply` never posed the line: the duct was drawn at its rest pose, a static part.
- `EditorCompoundLink.IsCompound` and `PartStagingEligibility.IsCompoundPart` were false: no two-ended placement.
- Plan 1728's own table listed this as a known loss ("compound fuel lines ... read them as unknown modules"). The owner now counts it as a regression.

The stock duct is not affected by `48752cdd`: its module is `CModuleLinkedMesh`, which the stock name still recognises. Struts (`strutConnector`) follow the same path and are affected only in a ReStock install.

## Change
- `data/Parts/LinkedMeshData.cs`: new `IsLinkedMeshNode(ConfigNode)`. A `MODULE` is a linked mesh when its name is the stock one (or an alias of it), or when it names both `lineObjName` and `targetAnchorName`. `TryParse` uses it. The rule is by the transform keys, not a mod name: no per-mod port comes back. Only ReStock's `ModuleRestockLinkedMesh` carries these keys in the mod install that was surveyed (`KSP-modtest/GameData`, `stock` GameData: only `CModuleLinkedMesh`).
- `sim/Presentation/PartCatalogue/PartStagingEligibility.cs`: the compound flag reads the node (`IsLinkedMeshNode`), not the name alone.
- The name-only `IsLinkedMeshModule` is unchanged, so `ModRegistryTests` still states that a mod's name is no alias.
- Godot head: no change. `LinkedMeshNodes.Capture`, `EditorLinkedMesh` and `VesselNodes` read the recognised spec through `TryParse`, so the editor and the flight pose the duct again.

## Tests
- `ModdedCompoundPartTests`: the patched (ReStock-named) duct is compound by its transform keys, `TryParse` gives `line` / `pipe_target_anchor` / `pipe_main_cap`; the patched duct is still a fuel line (`CraftAssembly.IsFuelLine`, so the fuel graph reads its target); a module with only `lineObjName` is not compound. The old test that asserted the opposite (plan 1728) is replaced.
- Targeted sim tests (`ModdedCompound`, `ModRegistry`, `FuelLine`, `Strut`, `LinkedMesh`, `Compound`): 74 passed, 0 failed (after the fix).
- Stock struts and fuel lines: covered by the existing `FuelLinesStruts336Tests`, `FuelLineCrossFeed084Tests` and `LinkedMesh237Tests`, all in the targeted run.

## Outcome
**Breaking commit: `48752cdd` (plan 1728, 2026-11-16).** It is on `experimental-native-modssupport` only. It is not an ancestor of `origin/main`, and `origin/main` still has the ReStock alias (`mods/ReStock/Sim/Aliases.cs`). So main is not broken and nothing needs cherry-picking to main.

Not verified:
- **Editor harness and PNGs were not taken.** This machine has no double-precision Godot editor binary (`GODOT_BIN` unset; the `mod-kpbs-engine` build was cleaned up, and building one needs Python with SCons and an llvm-mingw toolchain that are not installed). The before and after pictures, the stock-install versus mod-install comparison in the editor, and the in-flight stretch are therefore open. Run `-harness editor-links` (and a ReStock install with `PERIAPSIS_MODHOST_NATIVE=1`) once a `GODOT_BIN` is available.
- **Fuel flow** is shown only by the graph rule (`IsFuelLine` keeps the `CModuleFuelLine` recognition, so a patched duct still carries its target), not by a flow run through the editor or a craft.
- **Godot node names:** the patched model's `line`, `pipe_target_anchor` and cap nodes, and whether `LinkedMeshNodes.Capture` finds meshes under `line` with ReStock's variant objects, are assumed from the spec and not checked in the scene.
