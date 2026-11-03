# Plan 1440: reactors and radioactive fuel (F9 of plan 1387), and three gaps of plan 1431

**Branch:** `1440-reactors`
**Builds on:** plan 1431 (heat loops; `IHeatModule` is where the reactor plugs in), plans 1395, 1397, 1403 (module registry, part window, colour drivers), 1387 (F9).
**Provenance:** **[P]**, rules from the mods' published MIT code read as text on 2026-11-03 (owner permission for mod source; no binary opened): https://github.com/KSPModStewards/SystemHeat, `Source/Modules/ModuleSystemHeatFissionReactor.cs`, `ModuleSystemHeatFissionFuelHandler.cs`, `ModuleSystemHeatResourceAnimator.cs`, `ModuleSystemHeatColorAnimator.cs`, `ModuleSystemHeatRadiator.cs`, `ModuleSystemHeatEngine.cs`, `SystemHeatGameSettings.cs` (the repair defaults). Keys from the shipped configs of the modded copy (`nfe-reactor-*`, `nfe-nuclearfuel-*`, the recycler).

## 1. What was done

### Reactor (`data/Parts/Modules/SystemHeat/ReactorModules.cs`, `ModuleSystemHeatFissionReactor`)

| Rule | Source behaviour |
|---|---|
| Heat | waste heat `HeatGeneration(throttle) x (1 - efficiency) x integrity / 100` kW into the part's loop as a producer at `NominalTemperature` while enabled (a stopped reactor still gives the winding-down heat, without setting the nominal); efficiency = `Efficiency` or `ElectricalGeneration(100) / HeatGeneration(100)` |
| Electricity | `ElectricalGeneration(throttle)` kW to the pool while the fuel check holds (`EcGenerationRate`) |
| Throttle | percent, moves toward its goal at `ThrottleIncreaseRate` (enabled) or `ThrottleDecreaseRate` (disabled) per second; the goal is set after the move, as in the mod's order |
| Control | automatic: the goal makes what the pool lacks (x 1.05) but at least `ElectricalGeneration(MinimumThrottle)`, at most the core's maximum; manual: the player's slider (actions +/-10, at least `MinimumThrottle`) |
| Fuel | each `INPUT_RESOURCE` taken from the part's own tanks at `Ratio x goal/100` per second, each `OUTPUT_RESOURCE` added (depleted fuel); no fuel, or a full output tank, switches the reactor off |
| Core | core temperature follows the loop temperature (0.25 per second); above `CriticalTemperature` the integrity falls by `CoreDamageRate x excess x dt` percent; at 0 the core is lost: switched off, no heat, no power, cannot be enabled (a meltdown, shown in the part window) |
| Safety | above the safety temperature (`CurrentSafetyOverride`, default critical, range 0 to `MaximumTemperature`, actions +/-100 K) the reactor shuts itself down |
| Repair | action; reactor off, integrity above `MinRepairPercent` (10) and below `MaxRepairPercent` (75), loop at most `MaxTempForRepair` (325 K): adds `RepairAmountPerKit` (25) percent up to the maximum |

Part window: status, heat output, electric output, throttle, control mode, core temperature / nominal, core integrity, safety temperature, fuel time left, the loop rows; actions Enable, Disable, Manual/Automatic control, throttle +/-10, safety +/-100 K, Repair.

### Fuel container and resource animator

`ModuleSystemHeatFissionFuelContainer` (12 instances): the published module only changes who may pump the two resources between parts (an engineer of a given level aboard). This build has no crew-gated transfer rule, so the module shows its contents (units stored / capacity) and the level the mod asks for and changes nothing. `ModuleSystemHeatResourceAnimator` (6 instances, two per fuel part): its colour animator's scalar is the tank fill (`amount / maxAmount`), as in the source.

### Gap (a): loop temperatures and device state are saved

`HeatSimulation.Export` / `Import` read and write everything the simulation keeps per part: the loop members' temperatures, a sink's stored heat and temperature, the reactor's core temperature, integrity, throttle, goal, manual throttle and safety, the overheat timer. The session gives them to `World.PartStateWriter`, which writes one `MODULE { name = PeriapsisHeatState ... }` node under the saved `PART`; on load the node is a kept module (plan 663's path), and the first step of the part reads it back (once per node instance, so a rebuilt part list does not read stale state over live state). Pairs are `name = value`; a loop's remembered temperature is `member@<loop>`.

### Gap (b): overheat

The mod itself damages only reactor cores (above); a loop above a part's `maxTemp` has no consequence in its published code beyond the warning and the engine module's shutdown. So the stock rule takes over: a part whose heat loop stays above its own `maxTemp` for `HeatSimulation.OverheatDestroySeconds` (5 s, **[H]**, project-chosen: the part has no thermal mass of the coolant) goes to `ApplyOverheat` (the stock destruction, message "X overheated", crew lost, flight over when it was the last part), at the end of the thermal step; a cooler loop forgives at the same rate. Controlled vessel only.

### Gap (c): the colour animator follows the loop temperature

`ModuleSystemHeatColorAnimator` now drives a new `GlowDriverKind.Scalar` channel keyed by its `moduleID`. The sim keeps the scalars (`DemoFreePlaySession.ModuleScalars`, part id then animator id), moved by `IScalarModule`s: a radiator while cooling goes toward `clamp01((loop temperature - draperPoint) / (maxTempAnimation - draperPoint))` (draper 650, top = `maxTempAnimation` or the part's `maxTemp`) at `heatAnimationRate` per second, and 0 when off; a resource animator sets its tank fill. `GlowInputs.Scalars` carries the part's dictionary to `PartGlow`, the Godot head passes it from `VesselNodes.ModuleScalars` (set in `Boot`). The part's own heat ratio no longer drives these animators.

## 2. Gaps, stated

- The mod averages the pool's need over 10 physics steps; the sim uses the step's own need **[P]**. The core approaches the loop temperature exponentially instead of by the mod's linear per-step blend (same rate; stable at any step).
- Hibernate-on-warp, the catch-up on load, the engineer-level and repair-kit gate of a repair, the contract hooks are not modelled; a repair is a part-window action of the controlled vessel. The editor does not step reactors.
- A lost core stays on the vessel (the published code destroys nothing at integrity 0).
- The colour animator's own `animRate` smoothing is not applied (the scalar already moves at the radiator's rate; a resource animator's scalar jumps). Scalars are worked out in flight only, not in the editor.
- The fuel container's engineer-gated transfer is not enforced (see above). The legacy NFE `FissionReactor` / `FissionGenerator` modules (16 instances each, not SystemHeat family) are not touched.
- `ModuleSystemHeatFissionEngine` and the harvester modules are absent from the modded copy's catalogue (they sit in other packs), so they are not implemented; the engine's published overheat shutdown therefore has no counterpart.

## 3. Numbers (modded copy `ksp-nf`, read only)

| Check | Result |
|---|---|
| SystemHeat-family module instances (catalogue, after patches) with a behaviour | **68 of 68** (was 42 of 68: reactor 8, fuel container 12, resource animator 6 added) |
| parts whose SystemHeat-family modules all have a behaviour | **21 of 21** (was 9 of 21) |
| 0.625 m reactor + folding radiator on a pod, manual, 2 min | status Online, throttle 100 %, heat 150 kW (210 - 60), electric 60 kW, core 750 K, loop 750 K (nominal), radiator 250 kW |
| same reactor, no radiator | loop passes the part's 1600 K limit (peak 1764 K), reactor part destroyed by the stock rule |
| saved and resumed | core 749.98 K saved, 750 K read back; loop 750 K after one step |

Tests: `tests/Periapsis.Data.Tests/ReactorModuleTests.cs` (11, no install: throttle ramp, heat and electricity against the config curves, fuel burn into depleted fuel, steady state with a radiator, core damage rate and meltdown, safety shutdown, no fuel / full waste, automatic control, repair rules, export/import, loop overheat timer, scalars); `tests/Periapsis.Sim.Tests/ReactorFlightTests.cs` (5, modded copy: counts, steady state, overheat destruction, fuel container scalars, save and resume); `ModuleAnimationStateTests` (+1, colour animator scalar channel).
