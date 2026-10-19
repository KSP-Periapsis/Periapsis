# 394 task - Electric charge, part two

Read `docs/plans/394-electric-charge-part-two.md` first. Work in the worktree on branch `394-ec-part-two`; never on `main`.

## Blocks

1. **Data.** `data/Parts/CoreHeatData.cs` (goal and shutdown from `ModuleCoreHeat`); `ThermalEfficiency` curve on
   `ResourceConverterEntry` and `ResourceHarvesterEntry` (via `CurveNode.Parse`). Data test against the install (`CoreHeat394DataTests`).
2. **Core heat.** `CoreHeatModel` (pure), `DemoFreePlaySession.CoreHeat.cs` (state map, `ApplyCoreHeat` before the converter step,
   `GetCoreHeatStatus`, `SetCoreTemperature` test seam). `ConverterRun` and `HarvesterRun` gain `Efficiency` (default 1) that scales
   outputs only.
3. **Part lines.** `DemoFreePlaySession.PowerLines.cs`; rows in `PartWindowModel.Build`.
4. **Allocation.** Adopt the step's tank array in the inventory; indexed loops; no per-step empty lists.
5. **Docs.** docs/25 section 10, project plan item, trim the backlog stub.

## Acceptance

- [x] `ElectricChargePartTwo394Tests` (12) and `CoreHeat394DataTests` pass; `dotnet test Periapsis.sln` prints two `Passed!` lines.
- [x] `sim/` builds for net8.0 and netstandard2.1; `godot/` builds.
- [x] No edits under `unity/`.

## Notes

Expected values in tests are literals from the config texts and docs/25, never the code's constants. Floats compare with an epsilon.
Set `PERIAPSIS_KSP_INSTALL` before running tests from a worktree (AGENTS.md, plan 292).
