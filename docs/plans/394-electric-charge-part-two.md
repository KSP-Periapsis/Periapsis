# 394-electric-charge-part-two.md — Electric charge, part two

**Status:** DONE (2026-10-19). **Branch:** `394-ec-part-two`
**From backlog:** `backlog/electric-charge-part-two` (now trimmed to what remains: the lab and the abundance field).

## Goal

A player opening the window of a probe core, a lamp, an active radiator, an RTG or an engine's alternator sees what that part draws or
makes now, in electric charge per second, and the numbers add up to the net rate the pool moves at. A drill or an ore processor warms
up: cold it digs or makes little while still taking its full charge, warm it runs at the config rate, and a core past its shutdown
temperature stops. The electrical step allocates as little as the immutable inventory allows.

## What was already done (re-checked on `main`, 2026-10-19)

| Item of the backlog | State |
|---|---|
| HUD EC readout, ion engines, rover motors, fuel cells, hibernation, lights, control loss, tracking angles saved, drills and ore processors | done (plans 076, 077, 082, 121, 195, 197, 208, 373) |
| Part-window lines for solar panels, reaction wheels, drive motors | done (plan 245) |
| Part-window lines for **constant** draws and generators | **this plan** |
| Core heat of drills and ore processors | **this plan** (simple, `[H]`) |
| The per-step EC allocation | **this plan** |
| Live checks: unfocused catch-up, EC save and load, empty-probe control loss | already tests (`ElectricalCatchUp076Tests`, `EcControlAndLights121Tests`); this plan adds a save and load of pool, lamp and lines |
| The lab (`ModuleScienceLab`, `ModuleScienceConverter`) | **left**: it makes science, and the sim has none (career step 5) |
| A seeded abundance field and a scanner | **left**: the original's field is not in the install (docs/25 section 8) |

## Problem

1. The EC step pools the constant draws (command parts, SAS, active radiators, lights) and constant generation (RTGs, alternators)
   into single sums. A part's window said nothing about them, so a player could not tell what a probe core costs.
2. A drill and an ore processor ran at the config rate from the first second (plan 208 took thermal efficiency at its best point).
   The install gives each module a `ThermalEfficiency` curve (core kelvin to a multiplier; 0.1 cold to 1 at the goal for the drills
   and the Mini processor, 0 cold for the ISRU) and each part a `ModuleCoreHeat` goal and shutdown temperature (docs/25 sections
   2 and 4.2).
3. `ElectricalSystem.StepPool` copied the tank array and then the inventory copied it again; `foreach` over interface lists boxed an
   enumerator per bucket and per body; the converter step allocated two empty lists a step.

## Solution

**Part lines (shared, `sim/Presentation`).** `GetPartPowerLines(vessel, part)` returns lines (kind, EC/s, draw or make, note) read from
the same part data the step reads: command (at the hibernation multiplier while asleep, plan 197), SAS, radiator, a light only while it
is on, RTG, and an alternator at its engine's current thrust fraction (primary vessel; "up to" the full rate in the note). A draw is
noted "supplied by the launch clamps" while clamps hold the craft (plan 078). `PartWindowModel.Build` adds one row per line, so the
Godot part window shows them with no head change.

**Core heat (`sim/Resources/CoreHeatModel`, `sim/Presentation/DemoFreePlaySession.CoreHeat`).** Rules, all `[H]` (the install gives
the goal, shutdown and curve, not the dynamics):

- The core of a part with a converter or drill module and a `ModuleCoreHeat` relaxes exponentially: with a 20 s time constant toward
  the larger of its goal and the part's temperature while a module of the part runs, with a 60 s constant toward the part's
  temperature otherwise.
- The efficiency is the module's curve at the core temperature, clamped to 0..1, and scales what the module **makes** (ore, fuel,
  charge), not what it takes: a cold processor still burns its full ore and charge. It does not change the fraction `f`.
- A core at or above `CoreShutdownTemp` runs nothing until it has cooled below it (the switch stays on).
- The curve is a Hermite curve through the config keys with automatic tangents, so it dips to 0 between about 800 K and the last key at
  1000 K on the drills (the overshoot below the 0.1 key is clamped).
- State is a session map (part id to kelvin) holding only cores that differ from their part; it is not saved, so a loaded craft
  starts cold. No heat flows into the part's own temperature and `TemperatureModifier` is unread. Both are recorded gaps.

**Allocation.** `ResourceInventory.WithOwnedTanks` (internal) adopts the step's own array without a second copy or re-validation;
indexed loops replace the `foreach` over interface lists in the electrical step; the converter step returns a shared empty array when
nothing is switched on.

## File changes summary

| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/DemoFreePlaySession.PowerLines.cs` | New | Part lines |
| `sim/Presentation/PartWindowModel.cs` | Modify | Rows for the lines and the core |
| `sim/Resources/CoreHeatModel.cs` | New | Warm-up, cooling, efficiency |
| `sim/Presentation/DemoFreePlaySession.CoreHeat.cs` | New | Core state, shutdown, status |
| `sim/Presentation/DemoFreePlaySession.Converters.cs` | Modify | Apply core heat; readouts scale by efficiency; no per-step lists |
| `sim/Resources/ResourceConverterSystem.cs` | Modify | Runs carry an efficiency that scales outputs |
| `data/Parts/CoreHeatData.cs` | New | `ModuleCoreHeat` reader |
| `data/Parts/ResourceConverterData.cs`, `ResourceHarvesterData.cs` | Modify | Read `ThermalEfficiency` |
| `sim/Resources/ElectricalSystem.cs`, `ResourceInventory.cs` | Modify | Allocation |
| `docs/25-resource-harvesting.md` | Modify | Section 10, the core-heat rules |
| `tests/Periapsis.Sim.Tests/ElectricChargePartTwo394Tests.cs`, `tests/Periapsis.Data.Tests/CoreHeat394DataTests.cs` | New | Tests |

## Implementation order

1. Data readers (core heat, `ThermalEfficiency`), with the install test.
2. `CoreHeatModel` and the converter step's efficiency.
3. Session core state, shutdown, readouts.
4. Part lines and part-window rows.
5. Allocation changes and the benchmark test.
6. Docs, project plan, backlog stub.

## Verification

| Check | Result |
|---|---|
| Lines equal the config numbers (probe 0.05, SAS 0.02, radiator 0.1, lamp 0.5 when on, RTG 0.75) | pass |
| Lines sum to the pool's measured movement over 20 s (+0.08 EC/s) | pass |
| Core: 63.2 % of the gap in one time constant; the curve at 0, 250, 500, 750, 1000 K; ore made scales, charge taken does not | pass |
| Drill on the pad: first second under a quarter of 0.024 ore/s; after 100 s core 495 to 500.5 K and 0.024 ore/s (3 decimals) | pass |
| Shutdown at 1100 K stops the drill, it resumes after cooling | pass |
| Install: goal and shutdown 500/1000 (both drills), 1000/4000 (ISRU), 1000/1500 (Mini ISRU); 10 of 10 drill and processor modules carry a curve with maximum 1; fuel cells carry none | pass |
| Step allocation, 40 EC tanks | 2,304 bytes a step: one copy of the list and the inventory object (2,656 with the foreach boxing; one more copy before) |
| Save and load keeps the pool, the lamp and its line | pass |
| Godot head | builds; the part window renders any row the model lists; not run in a harness (no visual change) |

## Risk / trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Time constants are guesses | Medium | Named constants, `[H]` in docs/25; a reading of a drill's core against time replaces them |
| Cores start cold on load | Low | Recorded; a warm drill re-warms in about a minute |
| A cold processor's start (10 to 100 s) is new behaviour | Low | It is the install's own curve; the plan 208 rates hold once warm |
| Hermite overshoot makes the efficiency 0 for the drills between about 800 and 1000 K | Low | Only reachable by a part heated well past its goal |

## Future enhancements

1. Heat flowing from the core into the part's temperature, and `TemperatureModifier`.
2. Saving the core temperature.
3. The lab, when science exists.
