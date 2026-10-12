# 195-fuel-cells.md — Fuel cells make electric charge

**Status:** DONE (2026-10-12). `FuelCell`/`FuelCellArray` start, stop, burn LiquidFuel + Oxidizer and charge to 95 %; ISRU left out.
**Branch:** `195-fuel-cells`
**From backlog:** `electric-charge-part-two` (the fuel-cell item).

## Goal

The two stock fuel cells (`FuelCell`, `FuelCellArray`) can be started and stopped from the part window and action
groups. While running they burn `LiquidFuel` + `Oxidizer` from the vessel and make `ElectricCharge`, at the rates
their config gives. A craft that runs out of sunlight keeps power while it has fuel.

## Problem

`ModuleResourceConverter` is read nowhere (`docs/22` §1.3: recorded, not modelled). The fuel cells are dead weight.

## M1 — census (corpus-gated test, prints)

For every part with `ModuleResourceConverter`: all module keys and values, every `INPUT_RESOURCE` /
`OUTPUT_RESOURCE` / `REQUIRED_RESOURCE` node (all keys: `ResourceName`, `Ratio`, `DumpExcess`, `FlowMode`, …), and any
nested curves. From stock `.craft` files: the keys saved in those module blocks, with value counts. The parent
decides the rules from it.

## M1 result (`ResourceConverterCensus195Tests`, all of `GameData`, 516 parts, 0 parse errors)

4 of 516 parts carry `ModuleResourceConverter`: `FuelCell`, `FuelCellArray` (1 module each) and `ISRU`, `MiniISRU` (4 each,
Ore + EC → propellants, `GeneratesHeat = true`, temperature curves).

| Part | LiquidFuel in /s | Oxidizer in /s | ElectricCharge out /s | Other keys |
|---|---|---|---|---|
| `FuelCell` | 0.0016875 | 0.0020625 | 1.5 | `FillAmount 0.95`, `AutoShutdown false`, `GeneratesHeat false`, inputs `FlowMode STAGE_PRIORITY_FLOW`, output `DumpExcess false` |
| `FuelCellArray` | 0.02025 | 0.02475 | 18 | same |

The array is exactly 12 × the cell. Stock craft (6 blocks, 3 craft) save `IsActivated = False` ×6, `EfficiencyBonus 1`,
`lastUpdateTime 0`. `M3X_Reactor` appears in one stock craft but is not in the install.

## M2 — sim (rules)

1. **Scope.** A `ModuleResourceConverter` module is modelled when `GeneratesHeat` is false and no input is
   `ElectricCharge`: the two fuel cells. ISRU stays out (needs ore, heat and temperature curves).
2. **Rates `[P]`.** `Ratio` is units per second at full output; efficiency 1 (no curves, `EfficiencyBonus 1`).
3. **Limits.** Each step the output fraction `f ∈ [0,1]` is the smallest of: 1; each input's available amount over
   `Ratio·dt`; and the room in each output up to `FillAmount × capacity` over `Ratio·dt`. Every input and output scales
   by `f`, so nothing is wasted (`DumpExcess = false`) `[P]`. With the vessel's charge at or above 95 % it burns
   nothing.
4. **Flow.** Inputs come from the vessel's tanks under the existing resource flow for `STAGE_PRIORITY_FLOW`; if that
   mode is not modelled, from any tank aboard `[P]`. Output goes into the EC pool.
5. **State.** On/off per part: from the craft's `IsActivated` (stock: off), saved in flight saves and by the craft writer.
   A part action toggles it ("Start"/"Stop" per state). The step runs on the powered path and when the vessel is on
   rails and unfocused (catch-up), like the EC pool.
6. **Readout.** Part window and harness show on/off, the current `f`, and EC/s.

## Verification

- Unit: the converter's inputs and output per second equal the config ratios. It produces nothing when off or when an
  input is empty, and output stops at the battery's capacity per the M1 rule. Save/load keeps on/off.
- Live: a probe with a fuel cell and a tank, in shadow. EC holds while the tank drains at the configured rate.

## Outcome

- Unit: `ResourceConverter195Tests` (20) and `ResourceConverterData195Tests` (1, corpus). Suite: Data 751, Sim 2175.
- Live, `Orbiter 1A` (3 × `FuelCell`, 1,500 EC) on the pad. Charge set to 750, cells on, 10 s:
  - LiquidFuel 720 → 719.9494 (−0.0506; config 3 × 0.0016875 × 10 = 0.0506).
  - Oxidizer 880 → 879.9381 (−0.0619; config 0.0619).
  - Charge +43.59 with generation 4.5 EC/s and draw 0.12 EC/s.
- Fill limit: at 96 % every cell reads f = 0 and burns nothing. From 94 % the pool rises to exactly 1,425 (95 %) and
  holds there with one cell at f = 0.099, its 0.149 EC/s matching the draw.
- Flow: `STAGE_PRIORITY_FLOW` maps to the existing stage-priority drain (any tank aboard not marked no-flow); the
  engines' feed-section restriction is not applied. The editor has no control yet; craft load/save round-trips
  `IsActivated`.
