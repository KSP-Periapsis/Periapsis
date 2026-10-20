# 451: inventory steps 6 to 8 (pick up and place, EVA science kit, repair kits)

**Status:** DONE 2026-10-21 (owner pre-approved, asleep). Roadmap: [`inventory/README.md`](inventory/README.md), steps [06](inventory/06-eva-pick-up-place.md), [07](inventory/07-eva-science-kit.md), [08](inventory/08-repair-kits.md). Godot head only.

## Problem

Plan 447 gave a person two slots and let items move between them and a container, but items could not be put on the ground or picked up, the crew window had no "EVA Science" button (plan 438: no kit item), and repairs (plans 430, 433) consumed nothing although the repair kit's description says it is used up.

## Outcome

Step 6 (pick up and place):
- A placed item is a **one-part craft of the item's own part**, typed Debris and landed on the ground (body-fixed pose, on rails), put one metre in front of the person at the level of their feet (`DemoFreePlaySession.WorldItems.cs`). It is saved, loaded and drawn by the vessel machinery with no new save node; it never joins another craft's mass or drag; it is only loaded near the player like any vessel. `IsWorldItem` recognises it (crewless Debris craft of one storable part).
- **Take:** the part action `TakeItem` ("Take") on the item's part (`AddCrewSkillActions`), within plan 405's reach, into the first fitting slot; the refusal is the slot rule's reason ("no free slot", "not enough volume") or "too far away". Nothing changes on a refusal.
- **Place:** `PlaceItem(slot)` puts one of the slot's stack down; refused when not standing on the ground, on a ladder, with an empty slot or with an open parachute. In the window a click on a filled cell of the **person's own** inventory runs `inv.place:<vessel>:<part>:<slot>` (`PartWindowInventoryRow.Placeable`; a container's cells still click-transfer).

Step 7 (EVA science kit):
- `ScienceExperimentModule` reads `requiresInventoryPart` and `requiresEVASituation`. `ExperimentRunRefusal` refuses "needs an EVA science kit" when the person carries none (a session with no inventory data for them does not ask, as for the chute) and "needs a person outside" from inside.
- `CrewPanel` offers an **EVA Science** button (after Take surface sample), disabled with the reason as its tooltip; removing the kit disables it at once (the panel re-evaluates every refresh). `RunEvaExperiment("evaScience")` yields baseValue x dataScale = 25 `[C]`.
- The kit is **not used up** `[H]`; the rule is the one number `EvaScienceKitsUsedPerRun` (0).

Step 8 (repair kits):
- `RepairRefusal` appends the kit check **after** the level and reach gates: "needs 1 repair kit, carrying 0". `ExecuteRepair` removes the kits (a stack decrements, an emptied slot frees) and alternates `LastRepairEffect` between the install's effect names `repair1` and `repair2`.
- `RepairKitsNeeded(partName)` is one kit for every part `[H]` (owner observation 5: the text says "more than one ... for especially large parts" without a number); `RepairKitCost` replaces it when the owner gives the size rule. `RepairKitsRequired = false` lets a repair go ahead with no kits (`[H]`: a game with no way to get kits). Plan 430's open item (what a repair costs) is closed: kits.

## Labelled guesses (`[H]`)

Where an item is put (1 m ahead, pinned to the ground at the person's level, no physics body, no loss), the controls (a click on the cell, the part's Take action), one kit per repair, the kit not used up by EVA science, the kit requirement setting.

## Not done

- A dropped item has no physics (it does not roll, fall from a height or ride a moving vessel); resting on a deck works because the item takes the person's level, not from a collision.
- (Plan 452 ran the Godot UI of all three steps in the harness and made the head play `repair1`/`repair2`.)
- Item icons, a context menu in the world, EVA construction (step 9).

## Tests

`InventoryKits451Tests` (Sim, 13; the science ones read the install): take and place conserve counts and leave one resting item, refusals (reach, full, empty), save and load at the same pose, the window action, repair with none, a stack of two, a cost of two with one held, gate order, the kit-off setting, saved kits; the module's two new flags and the kit's volume and stack from the install; the EVA science button needing a kit, following its removal, yielding 25 and absent inside a vessel.
