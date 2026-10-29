# 752 - A fuel request asks for liquid fuel and oxidizer

**Status:** DONE (2026-10-29). Our own design, an improvement on the original (owner decision).

## Problem
A station contract's `RESOURCE_REQUEST` `Name = LiquidFuel` asked for liquid fuel only, so ordinary tanks forced hauling unrequested oxidizer.

## Solution
Measured from the install's tank configs: LiquidFuel 0.9 : Oxidizer 1.1 per unit of capacity (e.g. 900:1100, 1125:1375, 360:440). A fuel request of A units is split in that ratio: liquid fuel round(A x 0.45) and oxidizer round(A x 0.55), so the total stays A (4,000 gives 1,800 + 2,200). Two `HasResource` parameters (ids 2 and 3), shown together. Other resources are unchanged; saved contracts with a single LF parameter are untouched. Reward unchanged (backlog `contract-rebalance`).

## Files
`sim/Contracts/ContractGenerator.More.cs` (resource request case, `StockFuelShare`); tests `Contracts426Tests`.

## Types that can request fuel
The install's `Contracts.cfg` has a `RESOURCE_REQUEST Name = LiquidFuel` row in exactly two types, Base (outpost) and Station; both go through `ContractGenerator.MakeBuild`, so both are changed. ISRU's request is Ore only (the generator has no resource-delivery path of its own), ARM and the rest have no fuel row.
