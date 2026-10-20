# Inventory step 5: flight, the kerbal's own inventory, moving items

**Status:** DONE (plan 447, 2026-10-20). Roadmap: [`README.md`](README.md). Depends on steps 2 and 3; plans 358, 395, 438.

## Goal

In flight, a kerbal going outside carries a 2-slot inventory (parachute and jetpack by default); items move between the kerbal and the pod, container or another kerbal within reach, through a window in the crew or part UI.

## What is known

- Kerbal: 2 slots, volume 40, mass 0.065, defaults `evaChute`, `evaJetpack` `[C]`.
- Today the chute and the jetpack are built into the EVA kerbal (plans 358, 395); `evaChute` mass 0.004 and `evaJetpack` mass 0.02, with EVA Propellant resource on the jetpack `[C]`.
- Items with `reinitResourcesOnStoreInVessel` (the propellant cylinder) refill when stored in a vessel `[C]` key, meaning `[H]`.
- Which pod crew can use (who may take items when boarding or leaving) is not in the bytes: `[H]`.

## Design

- **Spawn on EVA.** The person's inventory is created from the kerbal cfg `DEFAULTPARTS`, or from the saved `inventory` list/`STOREDPARTS` (a craft's kerbal keeps what it carried).
- **Chute and jetpack become items.** The existing behaviour stays: the jetpack works if `evaJetpack` is in the inventory, the chute likewise. A kerbal that drops or stores the pack loses that ability (`[H]`, observation 4). Propellant stays the person's resource.
- **Transfer window.** Part window of a container with inventory shows its slots and, with a kerbal nearby outside, the kerbal's slots; click or drag moves an item (step 2 `TryMove`), refusal as tooltip. Reach is plan 405's.
- **Boarding.** On boarding, items stay with the person (`[H]`); a "Store" action moves the person's items into the pod's inventory if there is room.
- **Mass.** Per owner observation 3; the person's mass includes the carried items if the vessel does.

## Checks

1. Spawn: kerbal outside has chute and jetpack (2 of 2 slots, 27 of 40); EVA behaviour unchanged against plan 438's tests.
2. Move jetpack to a pod with room and back: counts conserved; without it the jetpack action is refused.
3. Save and resume while outside: inventory equal.
4. Reach refusal out of range (plan 405).

## Risks

- Removing the built-in jetpack changes EVA feel: a flag keeps today's behaviour until step 5 is accepted.
