# 687-core-heat.md - Core heat for drills, ore processors and the RTG; core radiators

**Status:** DONE (2026-10-27). **Branch:** `687-core-heat`. **Fixes:** the "Core heat, the rest" item of `backlog/electric-charge-part-two.md` (removed). Evidence: [`docs/25`](../25-resource-harvesting.md) 10 and 12.

## Change

Plan 394 relaxed a core toward its goal with two invented time constants. The core now has a heat balance built from the install's keys (docs/25 12.7), with every number the data does not give in one place (`CoreHeatModel`, `[H]`):

- **Heat in:** each running module adds its `TemperatureModifier` at the core temperature (the part's curve, 2500 at a mini drill's goal), the RTG adds its `PassiveEnergy` times `CoreEnergyMultiplier`.
- **Heat out:** to the part through `CoreToPartRatio`; to radiators (`ModuleActiveRadiator`, new `CoreRadiatorData`) up to `maxEnergyTransfer`, nothing at or below the target (goal while running, part temperature while idle), full capacity `overcoolFactor` x goal above it; the sum limited by the core's `MaxCoolant`. A folding radiator cools only when deployed, a panel with `parentCoolingOnly` only the cores next to it, none when broken or the vessel is out of charge; its electric draw is the plan 394 constant line.
- **Efficiency and shutdown** as before (curve at the core temperature; stops at `CoreShutdownTemp`, now with the install's "Core Overheating - shutting down", `#autoLOC_204715`, posted once).
- **Saved** as `PERIAPSIS_CORE_ENERGY` (part id to kJ, the original's `CoreThermalEnergy` convention: temperature x part mass x 800), read back on load.
- **Part window:** the core line adds heat and cooling in kW; a radiator part gets "Core cooling: cooling x of y kW".

`[H]` in `CoreHeatModel`: `KilowattsPerConfigUnit` (the curves and `maxEnergyTransfer` share one scale; read as watts), `CoreShareOfPartCapacity` (1 % of the part's heat capacity, which gives a mini drill about a two-minute warm-up), `CouplingKwPerKelvin`. Q-25-coreheat replaces them. Not modelled: heat passed into the part's own temperature, `CoreTempGoalAdjustment`, `DefaultShutoffTemp`, `radiatorCoolingFactor`/`HeatingFactor`.

## Tests

`ElectricChargePartTwo394Tests` (model by numbers: warm-up rate, goal held with enough radiator, hot without, `MaxCoolant` cap, warp stability, saved energy, passive heat; flight: folded radiator cools nothing, part window text, save round trip), `CoreHeat394DataTests` (the census numbers of docs/25 12.1 and 12.2 against the install).
