# 1383 Drill rate and two part facts from the community wiki

**Status:** done 2026-11-02. Sources (secondary, owner-opened, `[P]`): https://wiki.kerbalspaceprogram.com/wiki/%27Drill-O-Matic%27_Mining_Excavator and https://wiki.kerbalspaceprogram.com/wiki/Basic_Fin.

## A. Drill

Wiki rule: ore/s = B x c x T x m; planetary charge = config charge x T x m; asteroid mode a flat 1.5 EC/s; m by best engineer aboard (none 5 %, level 0..5 = 25..125 % in 20 % steps).

| Claim | Code before | After |
|---|---|---|
| B (1.5 planet, 5 asteroid) | config `Efficiency` 1.5 / 5 | same, no change |
| c, T | abundance, `CoreHeatModel.Efficiency` | same |
| m | absent | `DrillEngineer.Multiplier` (best engineer aboard, `DemoFreePlaySession.BestEngineerLevel`); `HarvesterRun.EngineerMultiplier` |
| planetary charge | config charge, unscaled | x T x m (`ResourceConverterSystem`, drill readout `DrillStatus`) |
| asteroid charge 1.5 EC/s | `PowerConsumption` 1.5 | same, no change |
| heat scales with m | no | **not changed** (needs the heat balance re-fitted, `25` §10.1) |
| asteroid ore x T x m | no | **not changed** |

Tests: `DrillEngineerTests` (table, ore and charge); `Harvesting208Tests` and `ElectricChargePartTwo394Tests` flight fixtures carry no engineer, so their expected numbers are multiplied by `DrillEngineer.NoEngineer`; the 394 "charge not scaled" test now asserts the scaled charge.

## B. maxTemp and crashTolerance

Docs only (`09` §2.7.1 items 5, 6 and the `crashTolerance` bullet; `QUEUE.md` Q-09-maxTemp, Q-09-crashTolerance). The code already reads `crashTolerance` as m/s and `maxTemp` as kelvin.
