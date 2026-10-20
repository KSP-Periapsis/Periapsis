# 414 - Plumes expand in thin air, by how vacuum-suited the nozzle is

**Status:** DONE (2026-10-20). Godot head and shared `sim/Presentation` (Unity frozen, ADR-017). Branch `414-plume-expansion`. Builds on plans 322 (width from the bell), 377 (aerospike keeps its own altitude compensation) and 385 (bell rim).

## Goal

Owner, from a NASA reference picture: near vacuum a rocket plume opens into a wide, soft, faint fan far wider than the nozzle, with a bright core near the nozzle. Engines not optimised for vacuum (Reliant, Swivel, Mainsail) expand most; vacuum engines (Terrier, Poodle) less.

## Problem

Plan 322 limited the vacuum bloom to 1.2 x the bell radius for every engine (the owner had complained that plumes were too wide at sea level). The plume in vacuum was a thin straight tube.

## Solution

1. **Optimisation from the atmosphereCurve.** `ExhaustRules.IspRatio` reads the first engine module's keys at pressure 0 and 1 (vacuum over sea-level Isp). `NozzleOptimisation` = `ln(ratio) / ln(3.5)` clamped 0..1 (0 sea-level-optimised, 1 vacuum-optimised, 0.5 with no curve). Stock: Mainsail 1.09 gives 0.07, Reliant 1.17 gives 0.13, Swivel 1.28 gives 0.20, Terrier and Poodle about 4 give 1. Solid boosters use their own curve by the same rule.
2. **Exit pressure and expansion.** Exit pressure runs log-linearly from 1 atm (sea-level nozzle) to 0.02 atm (vacuum nozzle). `Expansion = 1 - p / exitPressure` clamped 0..1: a column while the air is denser than the exit pressure, fully expanded in vacuum. A sea-level nozzle starts opening below 1 atm; a vacuum nozzle only above about 30 km.
3. **Width.** Tail radius over bell radius = `1 + (vacuumSpread - 1) * Expansion`, vacuum spread 6.0 (sea-level nozzle) to 1.8 (vacuum nozzle), interpolated by optimisation. Width at the bell, length and brightness are unchanged; at the pad every engine is as before. Project choice from the owner's picture, one table of constants.
4. **Softness.** `PlumeParameters.Expansion` goes to the plume shader (`expand`): the tail fades faster (`1.6 + 0.9 expand` exponent) and the brightness falls toward the rim of the fan (`facing^2.2`, from 0 to 0.4 along the plume), the near-nozzle core keeps its brightness.
5. **Unchanged:** the aerospike's ring plume (spread 1.0, expansion 0, plan 377's waist relaxation); flames the engine's effects define (jets, afterburner, shock styles) keep the plan 322 bloom (`EvaluateFromThrust` without an optimisation). `PERIAPSIS_PLUME_EXPAND_OLD=1` draws the plan 322 plume (before pictures).

Cost: no new nodes, puffs or draw calls; two extra operations per plume fragment. Within the Medium budget.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/ExhaustRules.cs` | Modify | Isp ratio, optimisation, exit pressure, expansion, spread; `Expansion` on `PlumeParameters` |
| `godot/Scripts/PlumeNodes.cs` | Modify | Per-nozzle optimisation, `expand` uniform, old-plume switch |
| `godot/Scripts/EffectShaders.cs` | Modify | Soft rim and tail by `expand` |
| `godot/Scripts/PlumeCensus.Expansion.cs`, `PlumeCensus.cs` | New, Modify | Gallery `PERIAPSIS_EXPANSION=1` |
| `tests/Periapsis.Sim.Tests/PlumeExpansion414Tests.cs` | New | Rules by hand value |
| `docs/plans/414-*.md` | New | Plan, task |

## Verification

- Tests: ratio, ordering (Mainsail < Reliant < Swivel < Terrier), exit pressures, spread 1 at the pad and monotone in falling pressure, 6.0 and 1.8 in vacuum, vacuum nozzle straight at 10 km, aerospike and legacy paths unchanged.
- Harness `plumes` (`PERIAPSIS_EXPANSION=1 PERIAPSIS_PLUME_CENSUS_ONLY=1 PERIAPSIS_HUD=off -site orbit`, dark background): `expansion-<reliant|swivel|terrier|poodle>-<pad|10km|30km|vacuum>.png`, before (`PERIAPSIS_PLUME_EXPAND_OLD=1`) and after.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Spread of 6 on a sea-level nozzle is a project choice | Low | Constants in `ExhaustRules` |
| Ratio ordering puts the Wolfhound (about 1.3) near the Swivel | Low | The owner asked for derivation from the curve; the curve decides |
| A fan wider than a neighbouring nozzle on a cluster | Low | Plumes are additive and soft; the plan 357 neighbour cap limits only the bell radius |
