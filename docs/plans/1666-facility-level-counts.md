# 1666: per-building facility level counts (the facility-level mod's extra levels)

Branch `1666-custombarnkit-levels` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1666-facility-level-counts-task.md`. Follows plan 1663 ("Not done": a building with more than three levels skips the mod's in-between levels).

## Problem
The career had one level range for every building (`FacilityBuildings.MaxLevel` = 3). The facility-level mod's port (`mods/CustomBarnKit/Sim`, plans
1643 and 1663) therefore read a four-level building (the planet pack's patched tracking station) at three of its levels, the same fraction of the range
(1, 3, 4): level 2's figures and price were never reached.

## Design
- The level count is per building and travels with the prices: `FacilityPrices.LevelCount(building)` (stock 3; `FacilityPrices.Of(costs, levelCounts)`).
  A facility-level source sets it; the core still never names the mod.
- `FacilityLevels.MaxLevelOf(building)` replaces the global 3 in every clamp, `IsMaxLevel`, `NextLimitsOf`, `UpgradeBasePrice`, the debug cheat
  "every building at the top" and the debug window's level picker. The stored tier of a game without levels (1 to 3) is read at the same fraction
  of a building's range (`FacilityPrices.FromStockLevel`).
- `FacilityLimitsTable.For` clamps to the building's highest row, not 3.
- Whatever knows only three levels reads `FacilityLevels.StockLevelOf` (the stock level at the same fraction, rounded half to even, as the mod's own
  DLL reads a fraction): the building models and the pad/runway markers (`Boot.LevelOfNode`), the structure biomes, the editor's model tier and the
  contract configs' facility level.
- The port gives every level of the node its own career level: values index the lists directly (a short list repeats its last value [H]), an
  `...Unlock = N` is on from level N, and a stock key the node leaves out is stretched over the count at the same fraction [H].
- The hub's info panel and hover read "Level n of N" with the building's own N.
- Saves: the level map in `career.json` is unchanged (a building's level is a plain int); no migration.

## Outcome (2026-11-14)
Done. See the task doc's Runs. A four-level building walks 1 to 4 with the config's price and figures at each level (`FacilityLevelSourceTests`), stock
buildings keep three. `modhost/Tests/CustomBarnKitAgreementTests` (plan 1663, not touched here: plan 1665 owns `modhost/`) still compares the port at
career levels 1 to 3 against the DLL at fractions 0, 0.5, 1; on the four-level station the port's level 2 is now the mod's level 2, not 3, so that test
needs the DLL read at fraction (level-1)/(count-1) per building. Not run here (it needs the mod corpus and the native layer).

## Not done
- `CustomBarnKitAgreementTests` per-building fraction (in `modhost/`, owned by plan 1665 while it runs).
- A limits text file (`FacilityLimitsTable.Parse`) still takes levels 1 to 3 only.
