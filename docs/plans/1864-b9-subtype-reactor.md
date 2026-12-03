# 1864: B9 subtype choice and the reactor's fuel

**Status:** partly done, not verified. Branch `1864-b9-subtype-reactor` (from `1863-mod-parts-flight`). Committed locally, not pushed, not merged.
Neither acceptance check passed: the ion engine still does not launch, and the reactor was never flown, so its fuel check is unverified.

## Diagnosis (measured)

- **Editor live choice is already correct for the DLL.** Choosing a switch in the part window (the DLL's `currentSubtypeIndex` slider) saves the subtype's
  config name (`0.625m`, `Compact`, `Inline`) through `EditorSetField` (`modhost/Runtime/NativeModuleProvider.cs`). The data-layer choice
  (`B9PartSwitch.WithChoice`) stores the displayed title (`SavedText`); `SavedForDll` maps that title to the name for the DLL.
- **The unset switch is a start-up problem.** A fresh part's B9 module takes no subtype. Its `OnStart` runs `EnsureAtLeastOneUnrestrictedSubtype`, which indexes
  the subtype list. In the harness the Sim-side instances of `ionArgon-0625` carry an empty list (`SubtypesCount 0`, config has 2), so `OnStart` throws
  `ArgumentOutOfRangeException` and every later `get_CurrentSubtype` (mass path, autosave, launch) throws. The Godot-side instance of the same part is fine.
- **Reactor fuel.** In the harness the reactor holds `EnrichedUranium 10/10` after its modules start (`[1864]` diagnostic, run 1). The "Reactor has no fuel!"
  line from plan 1863 did not reappear, but the reactor was never flown (the craft never launched), so this is not a result.

## Changes

- `modhost/Runtime/NativeWorld.cs`, `NativePartHost.Create`:
  - a B9 switch whose subtype list is empty loads its own config node again before `OnStart` (`SubtypesCount` read by reflection);
  - `ApplyB9Choices` (after `OnStart`): the switch takes the craft's saved `currentSubtype` (title mapped to name), else the highest-priority default.
    It sets the DLL's `currentSubtypeIndex` field and its `onFieldChanged` handler, as the editor's own control does, and falls back to `SwitchSubtype(name)`.

## Result

- Harness `-harness editor-part-mods -mods-part-flight ionArgon-0625,nfe-reactor-0625-1` (KSP-modtest, native host): the reactor's default is set (`Compact`);
  the ion's Godot-side instance gets `0.625m`. The Sim-side instances still have an empty subtype list, so the editor autosave and the launch still throw
  (16 to 430 `ArgumentOutOfRangeException` lines per run). No thrust was measured. No reactor EC reading was taken.
- Tried and reverted: skipping the prefab copy for B9 switches (every instance then had 0 subtypes).

## Open

1. Why the Sim-side instances get an empty subtype list. The prefab (`PrefabOf`) loads the modules in the loading scene with the game flag false; the
   B9 module's subtype read may depend on that flag (`[P]`, not checked). The next step is to check the prefab's `SubtypesCount` after its `Load`.
2. The reactor's "no fuel" line, once the craft flies.
3. The live editor choice stores a title in the data-layer craft (`WithChoice`), which the DLL reads through `SavedForDll`. Storing the name instead would change the
   craft file text that plan 678's harness checks (`currentSubtype = Liquid Fuel`), so it is left as is.
