# 1838: editor-stack check with the full mod set

**Status:** on branch `1838-editor-stack-mods` (based on `1836-restock-clamp`). Committed, not pushed, not merged.
**Outcome:** the stock-only baseline is measured on `origin/main` and on the branch (3 failures, identical). With the full mod set (15
failures, 12 of them mod-caused), the ReStock "No fairing module found on part!" errors are fixed (5 to 0) by one companion entry. The
ReStock `DepthMask` NRE, the "no truss" clamps, the stacked-part gaps and the fairing deploy are not fixed.

## Question

Plan 1836 left 14 `editor-stack` failures with the full mod set, before and after 1836: "clamp N has no truss to measure" (9), the drawn
fairing's height (3), a stacked-part gap (2), and "the fairing did not deploy in 40 stage presses" (1). It also logged ReStock
`DepthMask.UpdateAllMaterials` (20 + 1) and `ModifyFairingMaterials` ("No fairing module found on part!", 5). Which of the 14 come from the
mods, and which are the stock craft's own?

## Stock-only baseline (no mods)

Run: `godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot --audio-driver Dummy --max-fps 30 --log-file <out>/godot.log --
-install "<reference install>" -harness editor-stack -saves <fresh> -content-settings <file>`, foreground, no `-mods`, no
`PERIAPSIS_MODHOST_NATIVE`. Harness JSON `failures` list:

| build | editor-stack failures (stock only) | messages |
|---|---|---|
| `origin/main` (2d25ef4b) | **3** | Ariane 5, ComSat Lx and Z-MAP: "the drawn fairing must rise X m ... it rises Y m" (6.79 vs 7.17, 1.87 vs 2.11, 5.37 vs 5.57) |
| `1836-restock-clamp` (a901d227), this branch base | **3** | the same three messages, the same numbers |

The stock failures are identical on `main` and on the branch, so they are not caused by 1836 and belong to `main`. They are reported here
and not fixed. Kerbal X's fairing and the clamp and stack checks pass in stock.

## With the full mod set

Run: as the stock run, plus `-install "<modtest-install>"`, `-mods <every non-stock GameData entry, the
ModuleManager cache files left out>` (comma-separated, parsed by `ModSet.ParseArgument` in `godot/Scripts/Boot/BootFlow.Mods.cs`; loose
`ModuleManager.4.2.3.dll` and `999_Scale_Redist.dll` included), `-mod-log info`, `PERIAPSIS_MODHOST_NATIVE=1`. Foreground, 10-minute cap.

| run | failures | mod exceptions in the log |
|---|---|---|
| before (this branch, `a0b04a32`'s code) | **15** | `ModuleRestockModifyFairingMaterials` "No fairing module found on part!" x5; `ModuleRestockDepthMask.UpdateAllMaterials` NRE x20 (+1 counted) |
| after (companion entry, below) | **15** (the same list) | fairing-module lines **0**; DepthMask NRE unchanged |

The 15 (before and after the fix):

- Stock failures, present in the stock run too (fairing height): Ariane 5 (6.79 m required, 7.17 m drawn) and Z-MAP (5.37 vs 5.57 m).
  These are the stock craft's own, belonging to `main`.
- Mod-caused, not fixed: 9 "clamp N has no truss to measure" (Ariane 5: 17, 39, 47; ComSat Lx: 17; Z-MAP: 81, 83; Kerbal X: 34, 35,
  36); 2 stacked-part gaps (ComSat Lx `fairingSize1 -> fuelTankSmall` 0.077 m; Z-MAP `fairingSize1 -> fuelTank_long` 0.174 m); the fairing
  did not deploy in 40 stage presses (1).
- Mod-caused, changed: ComSat Lx's drawn fairing rises 3.08 m against 2.11 m in stock (required 1.87 m). It fails in both runs, the number
  differs.

## Fix

`modhost/Runtime/NativeModuleProvider.cs`, `Companions`: `ModuleProceduralFairing` added. ReStock's `ModifyFairingMaterials` finds the
fairing's procedural module on the part (`FindModuleImplementing`); the module is built only when `ResolveModule` (a DLL, or a name in
`StandInStockModules`, which nothing fills in production) or `Companions` supplies it. Stock fairing parts had no such module beside the
mods' DLLs, so every fairing part of a ReStock craft logged "No fairing module found on part!" (5 lines, 0 after). The stand-in builds no
panels (the stand-in's own, as before) and its deploy stays an event. The companion is skipped for supply, so nothing else changes. Measured:
the same 15 checks, the same failure messages.

## Not fixed (for the next plan)

- ReStock `DepthMask.UpdateAllMaterials` NRE, 20 logged plus 1: thrown from `ModuleRestockDepthMask.OnStart` at part create (the craft
  build, `NativePartHost.Create` → `SupplyEditorCraft`). The NRE is inside the mod's method; the field it reads is null. The source is not in
  this repo, so the field is not named here. Suspect: a `maskTransform` object the config names but the stand-in does not build (plan 1788
  reads `maskTransform` in `ModelObjectVisibility.ConfigDepthMasks`), or a renderer list the stand-in leaves empty.
- The "no truss" clamps, the two stacked-part gaps and the fairing deploy: not traced.

## Changes

- `modhost/Runtime/NativeModuleProvider.cs`: one companion entry (`ModuleProceduralFairing`), with the plan's comment.
- `docs/plans/1838-editor-stack-mods.md`: this doc.
