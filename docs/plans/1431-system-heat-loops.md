# Plan 1431: generic heat loops (F8 of plan 1387)

**Branch:** `1431-system-heat-loops`
**Builds on:** plans 1395, 1397, 1403 (module registry, part window, state drivers), 1387 (F8). Reactors (F9) are the next plan and plug into this as heat devices.
**Provenance:** **[P]**, rules from the mod's published MIT code read as text on 2026-11-03 (owner permission for mods; no binary opened): https://github.com/KSPModStewards/SystemHeat, `Source/HeatLoop.cs`, `Source/SystemHeatSettings.cs`, `Source/CoolantType.cs`, `Source/Modules/ModuleSystemHeat.cs`, `ModuleSystemHeatRadiator.cs`, `ModuleSystemHeatExchanger.cs`, `ModuleSystemHeatSink.cs`, `ModuleSystemHeatConverter.cs`. Keys from the shipped configs of the modded copy.

## 1. Design

Our stock heat model stays the default and is not touched; a part without these modules is unchanged (the vessel's heat pass returns at once when no part has a heat module).

**Model (`data/Parts/Modules/SystemHeat/HeatLoopModel.cs`, pure numbers).** A loop is the set of heat modules (`ModuleSystemHeat`) of the vessel that share a `currentLoopID`; its coolant volume is their sum, its fluid the mod's default (1000 kg/m3, 4 kJ/kg K). Devices (`HeatDevice`) ask the loop for a flux in kW as a function of the loop temperature: positive makes heat, negative takes it. Per step the loop runs the published iteration: temperature change = flux x 1000 / (volume x density x capacity) x dt, 1 to 30 iterations (25 K per iteration), above the nominal temperature free heating and cooling scaled by the distance to nominal over 50 K, below it only producers heat and the temperature is clamped to nominal, decay to nominal at 0.15 when nothing produces, consumers served in priority order from what the producers and the cooling loss give. Nominal temperature = volume-weighted mean of the outlet temperatures of the producing devices; with none it is the environment's (2.7 K).

**Devices (`SystemHeatModules.cs`, registered through the registry, so they leave the unsupported report):**

| Module | Rule |
|---|---|
| `ModuleSystemHeat` | coolant `volume`, `moduleID`, `currentLoopID`; part-window loop number, temperature / nominal, net flux, overheat warning; Next/Previous loop actions when the config does not fix the loop (saved as a setting of the part) |
| `ModuleSystemHeatRadiator` | rejects `temperatureCurve(loop T)` kW while switched on (Activate/Shutdown); readout rejection, efficiency against the curve's last key |
| `ModuleSystemHeatExchanger` | source loop gives `HeatRate` kW, destination receives min(taken, rate) + delta-curve at outlet = source nominal + `OutletAdjustment` while the destination is below 1.5 x outlet; electric cost from the two cost curves, nothing moves without charge; enable/disable, swap direction, rate and outlet steps |
| `ModuleSystemHeatSink` | takes `maxHeatRate` while storing and not full (counted only when the loop is at or above nominal), dumps at the same rate when set to dump; stored heat and storage temperature kept in the session |
| `ModuleSystemHeatConverter` | **heat side only**: `systemPower` at `systemOutletTemperature` while started; stops when the loop is above `shutdownTemperature`; efficiency from `systemEfficiency` at the loop temperature is shown. A part with several converters (the recycler has 3 in the catalogue) gets one module per `moduleID` (`ModuleSystemHeatConverter:<id>`) |

**Session.** `StepModuleBehaviours` (all three electrical paths) calls `StepHeatLoops` after the behaviours: members and devices from the parts' `IHeatModule`s, `HeatSimulation.Step`, readouts per part id back to the contexts (`IModuleStepContext.Heat`, `HeatState`, `PartMaxTemperature`). The exchanger's pumps' charge joins the draw. Loop temperatures are kept per part and loop (so staging keeps what a part had) and are **not saved**: a loaded vessel starts its loops at 290 K and a sink starts empty **[H]**.

**Part window.** The rows come free from plan 1397's module fields and actions (loop temperature as "T / nominal K", flux, rejection, heat stored, converter status), and the actions are assignable.

## 2. Gaps, stated

- **[H]** the mod's internal heat-production factor (a scalar on loop flux, set outside the published files) is taken as 1.
- Convection into an atmosphere, `affectedByAtmosphere`/`affectedByAcceleration` radiator scaling and sun tracking are not modelled: the vacuum rule everywhere.
- A radiator's switch is the module's own (Activate/Shutdown), not a deploy state: a deployable radiator works retracted.
- A converter's *resource conversion* is not run (the heat module is separate from the stock converter, whose recipe keys it shares); no efficiency scaling of a recipe, no specialist bonus, no `AutoShutdown` option (it always shuts down above the limit). Follow-up with F9.
- Overheat is reported (warning row, `HeatLoopResult.Overheated` = loop above the lowest part `maxTemp`); parts do not take damage and an engine/reactor meltdown is F9.
- Not saved across a save/load (see above). Coolant types other than the default are not read.
- `ModuleSystemHeatColorAnimator` (plan 1403) still follows the part's own heat ratio, not the loop temperature (the loop temperature is now available through `IModuleStepContext.Heat`).

## 3. Numbers (modded copy `ksp-nf`, read only)

| Check | Result |
|---|---|
| SystemHeat-family module instances (catalogue, after patches) with a behaviour | **42 of 68** (ModuleSystemHeat 19 of 19, color animator 12 of 12, radiator 6 of 6, converter 3 of 3, exchanger 1 of 1, sink 1 of 1; inert: fuel container 12, reactor 8, resource animator 6, i.e. F9 and F5) |
| parts whose SystemHeat-family modules all have a behaviour | **9 of 21** |
| recycler on a pod, converter started, 10 s | loop 288.9 K -> 376.4 K (rate 8.75 K/s from 175 kW into 5 m3 = 87.5 K expected) |

Tests: `tests/Periapsis.Data.Tests/SystemHeatLoopTests.cs` (11, no install: heat balance 25 K/s, radiator rejection vs the curve and the 200 K balance of a 5 kW source on a 10 kW at 400 K radiator, overheating and converter shutdown, sink storing to full, exchanger transfer and no transfer without charge, loop sharing and loop change); `tests/Periapsis.Sim.Tests/SystemHeatFlightTests.cs` (2, modded copy).
