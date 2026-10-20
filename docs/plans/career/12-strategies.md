# Career 12: strategies (Administration)

**Done: plan 424** (`docs/plans/424-career-12-strategies.md`, data in `docs/37-strategies.md`). The data section below was written before the file was read: the real field names and counts are in `docs/37`. The notes below stay as the original brief.

**Size:** M. **Depends on:** 02, 06, 08, 03. **Ships:** the Administration building, with strategies that convert between funds, science and reputation at a chosen commitment.

## Goal

The player activates strategies (a small list, limited by the Administration level and by reputation). Each takes a commitment from 0 to a maximum and then re-routes part of every funds, science or reputation income into another currency, or changes costs, at some price. Strategies can be deactivated after a minimum duration.

## What exists to build on

The shared reward function and `CareerEvent`s (README rule 4; steps 02, 06, 08, 09 route all income through them), the hub building panel pattern, `FacilityLimits` (03).

## Data to decode

- **Strategy definitions** (`STRATEGY` nodes; `GameData/Squad/Strategies/*.cfg` or in `Resources`; **locate**: the `docs/25` file list does not name one, so search the whole install for `STRATEGY` and `STRATEGY_EFFECT`-like nodes; if compiled, `[OBS]`). Expected fields: `name`, `title`, `desc`, `groupTag`, `requiredReputation`, `initialCostFunds`, `initialCostScience`, `initialCostReputation`, `minLeniency`/`maxLeniency` (commitment range), `factor` (the curve that maps commitment to effect size), `ResearchOnly`, `departmentName`, and `EFFECT` children (`name`, `parameter`-type keys: currency conversion pairs such as "funds to science", "reward multiplier by type").
- The department set (names, head portraits) from the dictionary and UI atlas.
- Effect types: **currency conversion** (a fraction of an income stream is moved to another currency at a ratio, by commitment), **reward modifier** (multiplier on a contract type), **cost modifier**. The ratios are in the cfg fields if found, else `[OBS]`.

## New shared sim rules

- `StrategyCatalogue`, `StrategyState` (active, commitment, activated UT) in `CareerState`; `Activate`, `SetCommitment`, `Deactivate` (blocked before the minimum duration; the original requires it **[OBS]**); active count cap from the Administration level, one active per group tag, reputation gate.
- `RewardPipeline` (exists from 02/06/08): each income event passes through active strategies in a fixed order, which may split it (the converted part is added to the other currency and subtracted here).
- The up-front cost on activation (funds, science, reputation as defined).
- Effects recorded in the event reason so the UI log shows "strategy X moved +y science to funds".

## UI

Administration screen: left a list of strategies grouped by department, with lock reasons (level, reputation); right a detail with the effect description, a commitment slider with the live effect size, and Activate or Deactivate; a top strip of active strategies. Career top bar shows a marker when a strategy is converting.

## Save format

`career.json`: `strategies` list of {name, active, commitment, activatedUT}. Revert: income converted during a reverted flight reverts with the balances.

## Verification

Unit: conversion at a given commitment on a known reward (hand table), group-tag exclusion, level cap, duration lock, reputation gate, rounding. Harness: activate a funds-to-science strategy at 50 percent, recover science-bearing data, assert the split in the balances.

## Risks

If the definitions are compiled, the numbers are `[OBS]` and the list of strategies is a short set seen in play. Be careful that conversion never creates currency (property test: total conserved at the stated ratio).

## Owner observations needed

The strategy list with each one's effect at minimum and maximum commitment, activation costs, minimum durations, and the Administration level to slot mapping.
