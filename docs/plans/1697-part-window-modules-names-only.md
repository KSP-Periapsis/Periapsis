# Plan 1697: the part window's Modules group holds the module name list only

**Status:** done (branch `1697-part-window-modules-names-only`). **Fixes:** owner report (2026-11-15) on plan 1678: the part window put every module readout under the collapsed "Modules" expander. The owner's rule: only the list of module names may be hidden there, e.g. `GeometryPartModule, FARAeroPartModule`. Every readout a module shows (SCANsat's working altitude, a solar panel's output and status), and its buttons and sliders, must be back in the always-visible part of the window, as before 1678.

## 1. Diagnosis

Plan 1678 (`PartWindowModel.ModulesSection`) sent two kinds of row to the Modules section: the "Unsupported" line (plan 663, a list of module names) and every plugin module readout (plan 1397, `GetModuleStatuses` fields). The second kind is not a name list. Before 1678 those readouts were plain info rows with no section, so they were always visible.

## 2. Change

- `sim/Presentation/PartWindowModel.cs`: a plugin module field becomes an ordinary info row (no section). `ModulesSection` is documented as the module name list only, and the rule is written there: readouts, buttons and sliders never use it. Module buttons were already actions (`Module:<module>:<action>`, in `Actions`), so they were never in the group.
- `sim/Presentation/PartWindowModel.Editor.cs`: unchanged. Its "Unsupported" row is a name list and stays in the group.
- `godot/Scripts/Ui/PartWindow.cs`: `InfoLabelOf(key)` so the harness can see where a drawn readout sits.
- Rule in general: whatever a module shows that is not a name goes to the normal status group. On main no stock part has an inert module or a plugin readout, so the rule is checked with a ScanSat scanner (a real plugin module) and with the harness fixture.

The mod branch (`experimental-native-modssupport`) has extra external readouts and sliders in `PartWindowModel.cs`; they are not on main and the merge into that branch keeps them visible (see the Outcome).

## 3. Tests

- `ScanCoverageTests.A_module_readout_stays_in_the_part_window_outside_the_modules_group_plan1697`: the scanner's `RADAR` row has no section, and no row in the model is in `ModulesSection`.
- Harness `partwindow`, the `modules` steps: the fixture readout (`Fixture status`, no section) is visible while the group is folded, and the name list (`Unsupported`) is hidden with it. Photographs `partwindow-modules-folded.png` and `-unfolded.png`.

## Outcome

- Quick tier: Data 1,346 of 1,346; Sim 6,119 of 6,120 (1 skipped, as before).
- Harness `partwindow` (no `--headless`; a headless run has no rendering, so its screenshot steps fail): 0 failures. `partwindow-modules-folded.png` shows `Fixture status: idle` in the Status group with the Modules group folded (`+ MODULES`).
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
