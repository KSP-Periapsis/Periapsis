# Career 02: funds, part and craft costs, launch cost, recovery value

**Size:** L. **Depends on:** 01. **Ships:** a funds balance in career, costs shown in the editor and flight, a launch deduction, a recovery payout.

## Goal

Career has a funds balance. A craft's cost is the sum of its parts' costs (plus fuel and resource content), shown in the editor. Launching spends it; recovering a vessel pays back a share of its value that depends on where it landed. Insufficient funds block launch. Sandbox and science show no money.

## What exists to build on

- Part cfg `cost` and `entryCost` keys, variant `CostDelta` (`PartVariantsData`), resource definitions (`ResourceDefaults`, `ResourcesGeneric` under `GameData/Squad/Resources`: **unit cost per resource** is in `RESOURCE_DEFINITION` `unitCost`; confirm).
- `CraftAssembly` (editor mass and CoM), tracking station recover button (plan 334), `VesselRemovalRecord` and the flight report (plan 234), `Recover` already returns crew.
- Plan 018c launch path; `RevertRecord`.

## Data to decode

- Per part: `cost` is the cost with **no** resources? In the original the cfg cost excludes resource contents, and the dry cost is cost minus full-tank resource value for some parts. **[OBS or data]**: verify on one tank against the in-game readout; record the rule (dry cost = `cost`, total = `cost` + sum(amount x unitCost) + variant delta + module costs).
- Resource `unitCost` for each resource (`RESOURCE_DEFINITION`), whether ablator, monopropellant and xenon use it identically.
- Part module cost modifiers (`ModuleCostModifier`-like keys on some modules **[search the cfgs]**).
- Starting funds per difficulty preset: step 01 tuning.
- Recovery rule: **[OBS]** the funds fraction by distance from the launch site (percentage is highest at the pad and falls toward a floor with distance; parachute speed damages parts: each part's value reduces with the speed it hit at). Formula is not in the cfgs; record as `[H]` with a tuning table: recovery fraction = f(distance), part value x (1 - damage), the recovery multiplier from difficulty.

## New shared sim rules

- `PartCost.Dry(part)`, `PartCost.Resource(part state)`, `CraftCost.Total(craft)` in `data/` or `sim/Career`, used by the editor and flight alike.
- `LaunchCost`: spend `CraftCost.Total` x launch multiplier at the launch click; refuse if funds are short (and say so). In the original the launch cost is the craft's **full** cost at launch (clamps and similar excluded) **[OBS]**; revert refunds it **[OBS]**.
- `RecoveryValue(vessel, location)`: sum over parts of value, each reduced by the recorded impact damage and by the distance factor, multiplied by the recovery multiplier. Recovery also pays out for stored resources and returned science (step 06 hooks this).
- Funds change events carry a reason (launch, recovery, contract, strategy, facility, hire) for the UI log and for strategies.
- Hire and facility spending use the same `TrySpend`.
- Cheats: add funds.

## UI

Editor: a cost readout in the top bar and per-part window ("cost: x", dry and total), part list tooltips and the catalogue sort by cost. Launch confirmation shows cost; failed launch shows a message. Flight: funds in the top bar in career; the report on recover shows the recovery breakdown. Tracking station recover dialog shows the expected payout before confirming (the original shows a recovered-parts summary).

## Save format

`career.json`: `funds` (double). A vessel's launch cost is **not** saved per vessel; recovery uses current part states and a saved `launchSite` + coordinates snapshot already in the vessel (confirm; otherwise add `launchLat/Lon` to the vessel save, with a missing read as "at the pad"). Revert: funds revert to the pre-launch balance.

## Verification

Unit: cost of a known craft (sum by hand), resource cost, variant delta, spend and refusal, recovery at the pad and far away with a hand-computed table, damaged part reduces value. Harness: build a stock craft, assert the editor total, launch (balance drops by it), recover (balance rises), refuse launch with funds at zero. Compare the editor total of a stock craft with the original's readout if the owner provides one.

## Risks

Cost values for resources and the dry/total convention are easy to get slightly wrong: one observation (one tank, one craft total) calibrates. Recovery formula is `[H]`: keep it in the tuning table.

## Owner observations needed

Total cost of three stock craft as the original's editor shows; launch cost and the revert refund; recovery payout at the pad and at a far site for one known craft; impact damage reduction.
