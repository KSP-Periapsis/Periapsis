# 1385 One drill path: the rock drill is the surface drill

**Status:** done 2026-11-02. Source (secondary, `[P]`): https://wiki.kerbalspaceprogram.com/wiki/%27Drill-O-Matic%27_Mining_Excavator. Follows plan 1383.

## Why the asteroid drill lived apart

Plan 697 wrote `AsteroidDrillSystem` before plan 208's harvester step knew about rocks, with no wiki rule for the rate. Nothing in the config separates them: one part carries a
`ModuleResourceHarvester` and a `ModuleAsteroidDrill` (and a `ModuleCometDrill`), same `ThermalEfficiency` and `TemperatureModifier`, one `ModuleCoreHeat`. The split was history, not design. No concrete reason
to keep it was found, so it is folded.

## Change

| Point | Before | After |
|---|---|---|
| Computation | `ResourceConverterSystem` (planet) and `AsteroidDrillSystem.Step` (rock), two copies of rate/room/charge | one: the harvester step. A rock drill is a `HarvesterRun` (`Key` = `ConverterKey.AsteroidDrill`, `FlatCharge`, `Source`) |
| Rock source | inside `AsteroidDrillSystem` | `HarvestSource(rockId, units)`: ore above `massThreshold`, shared by all drills on the rock; the step reports each drill's `HarvestOutcome` (units, `HarvestLimit`) |
| Adapter | n/a | `AsteroidDrillSystem.ToRun` / `TakeFromRock` / `StopText` (thin); the session's `AsteroidDrillRuns` / `FinishAsteroidDrills` |
| Rock ore | B x c | B x c x T x m (B = `Efficiency`, 5 radial, 1 mini) |
| Rock charge | flat config | flat config (unchanged) |
| Core heat for a rock drill | none (never entered `ApplyCoreHeat`), T = 1 | same core, same curve as the surface harvester |
| Heat made | modifier x module count | modifier x load: 1 per converter, m per drill module |
| Mini drill | own values | own values, same path |

Kept as-is: the plan 1384 disturbed flag, `massThreshold`, pending rock mass written at `RefreshLiveMass`.

Seam: `DemoFreePlaySession.EngineerLevelOverride` (tests and harness).

## Tests

`DrillEngineerTests`: rock ore with and without engineer, flat rock charge, heat scales with m, shared computation (same ore from the same B, c, T, m on a planet and a rock), drills sharing a rock's ore, settled core order. `Asteroids697Tests`: the old `pool` argument is gone; flight expectations carry m = 0.05 (no engineer) and a smaller rock for the threshold test. `ElectricChargePartTwo394Tests` heat flights fly with a level 4 engineer (m 1.05) because heat now scales with m.

## Open `[H]`

The m-scaling of heat is the owner's quote of the wiki; the page was not reachable by the agent. Ore processors keep m = 1 for heat. No reading of a running drill's core exists to re-fit the §12.7 constants (Q-25-coreheat).
