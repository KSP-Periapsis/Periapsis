# Inventory step 8: repair kits

**Status:** DONE (plan 451, 2026-10-21, see `../451-inventory-kits-pickup.md`). Roadmap: [`README.md`](README.md). Depends on step 5; plans 430 and 433 (repairs).

## Goal

Repairing a broken leg, wheel, solar panel, antenna or radiator uses up repair kits from the person's inventory, as the original's item description says.

## What is known

- Item `evaRepairKit`: mass 0.005, volume 5, `stackableQuantity = 4`, cost 75, `TechRequired = spaceExploration`, entry cost 1500; effects `repair1` and `repair2` (audio clips, `maxVolumeDistance = 150`) `[C]`.
- Description (cfg text): kits "will be used up effecting repairs, and more than one repair kit may be required for especially large parts" `[C]` text, rules `[H]`.
- Today's repair (plans 430, 433): an engineer of the right level (legs 2, wheels 3, antennas and radiators 4, solar panels 5) within reach gets a Repair action; "No funds or parts are consumed" (plan 430, an open owner item).

## Design

- **Cost function.** Kits needed per repair by part kind and size: `[H]`, owner observation 5; the first cut is one kit per repair, a larger count for large parts (mass or part class) when the owner gives the rule.
- **Gate.** The repair action's refusal list gains `NeedsRepairKit` (not enough kits); the tooltip says how many are needed and held. The level gates stay.
- **Consume.** A successful repair removes the needed kits from the person's inventory (a stack decrements, an empty slot frees); `repair1`/`repair2` sound plays (existing effect names `[C]`).
- **Sources.** Kits come from step 4 (editor, pod inventory) or step 6 (picked up); a kerbal does not get kits by default.
- **Plan 430's open item closes** (what a repair costs).

## Checks

1. Repair with no kit refused `NeedsRepairKit`; with a stack of 2 and cost 1, the stack becomes 1 and the part is repaired.
2. A repair that needs 2 with 1 held is refused and nothing is consumed.
3. Level and reach refusals unchanged (plan 430/433 tests).
4. Save and resume after a repair: kits as left.

## Risks

- A career with no kits and no way to get them cannot repair: until the owner decides, a game setting (`[H]`) can turn the kit requirement off.
