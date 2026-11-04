# Inventory roadmap: kerbal and part inventories, cargo, EVA kits

**Status:** PLAN (roadmap only, 2026-10-20). Each step becomes its own numbered plan plus task doc when picked up, per `../how-to-implement-a-plan.md`. Godot head only (Unity frozen, ADR-017); shared rules in `sim/` and `data/`.

**Clean-room:** every number marked `[C]` is read from the install's part configs (`GameData/Squad/Parts/Cargo`, `Command`, `Prebuilt`, `Utility`, the expansions) or from the `.craft` and `.sfs` files under the install's `saves/`. What the files do not say (how volume is derived when `packedVolume = -1`, the exact UI, the rules of pick up and place) is `[H]` and listed as an owner observation (section 6). No decompiled source is used or needed.

## 1. Goal

Parts and kerbals carry items as in the original: command pods, cabins and cargo containers have inventory slots; a kerbal outside has two slots; cargo parts (chute, jetpack, kits, science, anchors, lights) are stored, moved and used. Players drag items into slots in the editor, pick up and place items outside, use an EVA science kit (enabling the "EVA Science" crew-window button that plan 438 left out) and repair kits (for plans 430 and 433 repairs). Everything is saved. EVA construction is the last step.

## 2. What the install holds (census; counts are files read, `[C]`)

| Fact | Evidence |
|---|---|
| `ModuleInventoryPart` is in 33 part configs (1 in `zDeprecated`). Fields: `InventorySlots`, `packedVolumeLimit`, optional `massLimit`, optional `DEFAULTPARTS` child with repeated `name = <part>` | grep of `GameData` |
| Slots on parts (25 stock and Making History rows read; slots / volume limit): `cargoContainer` 9 / 650, `smallCargoContainer` 3 / 180, `CargoStorageUnit` 24 / 2500, `ConformalStorageUnit` 3 / 60, `crewCabin` (mk3 hitchhiker) 18 / 1500, `mk3CrewCabin` 16 / 400, `mk3Cockpit_Shuttle` 4 / 800, `mk2CrewCabin` 4 / 200, `mk1-3pod` 3 / 200, `MK1CrewCabin` 2 / 100, `mk2Cockpit_Inline` and `_Standard` 2 / 150, `mk2LanderCabin` and `_v2` 2 / 100, `Large_Crewed_Lab` 2 / 200, `Mark1Cockpit` and `Mark2Cockpit` 1 / 75, `mk1pod_v2` 1 / 50, `landerCabinSmall` 1 / 40, `kv1Pod` 1 / 35, `kv2Pod` 1 / 20, `kv3Pod` 1 / 10, Making History `Size1_5_Lander` and `Mk2Pod` 2 / 100 (unit of volume `[H]`) | per-file read |
| Kerbal outside (the 4 stock and 4 expansion EVA kerbal cfgs: base, female, slim suit, vintage, future): `InventorySlots = 2`, `packedVolumeLimit = 40`, `massLimit = 0.065`, `DEFAULTPARTS` = `evaChute`, `evaJetpack` | `Prebuilt/kerbalEVA*.cfg` |
| `ModuleCargoPart` is in 371 part files: `packedVolume` (127 files `-1`, the others positive), `stackableQuantity` (1 on 93 files, 4 on 29, 2 and 3 on 8 each), on a few `reinitResourcesOnStoreInVessel`, `shellMass`. Ordinary parts (e.g. wings) carry it with `-1`, meaning `[H]` (not storable) | grep |
| Cargo items in `Parts/Cargo` (mass t, volume, cost, tech): `evaChute` (0.004, 10, 10, `start`), `evaJetpack` (0.02, 17, 25, `start`, resource EVA Propellant), `evaRepairKit` (0.005, 5, 75, `spaceExploration`, stack 4), `evaScienceKit` (0.015, 5, 150, `miniaturization`, stack 4), `Cylinder` (volume 15, `reinitResourcesOnStoreInVessel`, EVA Propellant 3), `groundAnchor` (`ModuleGroundPart`, volume 40, 0.05 t, `specializedConstruction`) | the six cfgs |
| `ModuleGroundPart` also on two ground lights (3 files in all); `ModuleGroundExperiment` (volume 25, 0.04 t, 1000 funds, `miniaturization`) on four Serenity deployed-science parts | grep |
| The EVA kerbal's `ModuleScienceExperiment` `evaScience` has `requiresInventoryPart = True`, `requiresEVASituation = True`, `resourceToReset = Supplies`, `resourceResetCost = 5`, `rerunnable`, `resettable`; actions "Perform EVA Science", "Discard EVA Science Report", "Review EVA Science Report". `ScienceDefs.cfg` `evaScience`: `baseValue = 25`, `scienceCap = 25`, `situationMask = 63` | `kerbalEVA.cfg`, `ScienceDefs.cfg` |
| Save form: module `ModuleInventoryPart` with `inventory = evaChute,evaJetpack` (EVA kerbals in `.sfs`) and a `STOREDPARTS` node holding `STOREDPART` { `slotIndex`, `partName`, `quantity`, `stackCapacity`, `variantName`, a full `PART` snapshot }; `STACKAMOUNTS` on some modules; empty `STOREDPARTS {}` on empty containers | 84 `.craft` and `.sfs` files hold the module; 3,700 `STOREDPART` nodes in the saves, every one `quantity = 1`, `stackCapacity = 1`, parts `evaChute` and `evaJetpack` only |
| **Not in the bytes:** no `evaRepairKit`, `evaScienceKit`, stack above 1, or kit use in any save or craft. Kit rules come only from the cfg text and the owner | grep |

## 3. Design decisions (recommended)

1. **A model in `sim/`, not in the head.** `Inventory` (slots of part name, quantity, stack capacity, variant, snapshot) belongs to a part of a vessel or to a person outside; the rules (slot count, volume limit, mass limit, stacking) are one pure function, testable without Godot.
2. **A stored part is data, not a vessel part.** It leaves the part tree; whether its mass counts is owner observation 3 `[H]`.
3. **One storage shape** for editor, flight and save, so a craft round-trips unchanged.
4. **Unknown cargo is kept** (the `STOREDPART` snapshots round-trip verbatim), so an original-game save loses nothing.
5. **EVA construction last**, once pick up and place work.

## 4. Roadmap

| Step | Doc | Delivers | Depends on |
|---|---|---|---|
| 1 | [`01-data-reader.md`](01-data-reader.md) | `data/` readers for the two modules, cargo item catalogue, census with denominators | none |
| 2 | [`02-inventory-model.md`](02-inventory-model.md) | `sim/` inventory: slots, volume, mass, stacks | 1 |
| 3 | [`03-save-format.md`](03-save-format.md) | `STOREDPARTS` read and write in `.craft`, `.sfs`, flight saves; round trip | 2 |

**Steps 1 to 3: DONE (plan 446, 2026-10-20).** Outcome: `data/Parts/InventoryModuleData.cs` (both module readers, unread-key lists), `data/Inventory/` (`StoredPart`, `InventoryModuleState`), `sim/Inventory/` (`ItemInventory`, `InventoryCatalogue`, `InventoryStateCodec`), `WorldVessel.InventoryStates` carried through save, split, undock and dock. Measured on the install: 33 of 33 inventory modules read, 371 cargo modules (244 storable, 127 `packedVolume < 0`), no unread keys on either module; 295 craft and save files, 92 of them with an inventory container (84 contain the text `STOREDPART`, the empty ones included; 45 hold at least one item), 3,700 of 3,700 `STOREDPART` nodes read and written back node for node, zero unknown fields. One census correction to section 2: the 3,700 items sit in the roster's per-person `INVENTORY` node (1,850 `KERBAL` nodes, each with `inventory = evaChute,evaJetpack` and a `STOREDPARTS` child, no `MODULE` wrapper), not in a `ModuleInventoryPart`; the 136 `ModuleInventoryPart` modules in the same files (22 with `STACKAMOUNTS`) all hold an empty `STOREDPARTS`. Reader and model accept both forms. What is still not done: the editor craft path does not yet keep a `ModuleInventoryPart` node through draft and `.craft` write (step 4), and the per-person roster `INVENTORY` is not yet loaded into the game's crew state (step 5).
| 4 | [`04-editor-slots.md`](04-editor-slots.md) | Part window slots, drag items in and out, limits shown | 2, 3; plans 380, 375 |
| 5 | [`05-flight-and-eva-inventory.md`](05-flight-and-eva-inventory.md) | Inventory in flight, the kerbal's own inventory, chute and jetpack as items, move between kerbal and pod | 2, 3; plans 358, 395, 438 |

**Steps 4 and 5: DONE (plan 447, 2026-10-20).** Slots row in the editor part window (click, drag from the item list or part list, between slots and parts, out), limits and refusal reasons shown, tech and entry-cost gating, item cost in the craft cost, the module written to and read from `.craft`, loaded into flight; the roster's per-person items seed the person's two slots outside (chute and jetpack by default), the pack and chute follow the items, items move between person and pod or container within reach, and boarding keeps them. Not done: stored mass in the vessel mass (observation 3), item icons. See [`../447-inventory-editor-flight.md`](../447-inventory-editor-flight.md).
| 6 | [`06-eva-pick-up-place.md`](06-eva-pick-up-place.md) | Pick up and place cargo outside; items on the ground | 5; plan 405 reach |
| 7 | [`07-eva-science-kit.md`](07-eva-science-kit.md) | `evaScienceKit` item; "EVA Science" crew-window button | 5; plan 438 |
| 8 | [`08-repair-kits.md`](08-repair-kits.md) | `evaRepairKit` consumed by the plan 430 and 433 repairs | 5; plans 430, 433 |
| 9 | [`09-eva-construction.md`](09-eva-construction.md) | Attach stored parts to a vessel outside, anchors, ground lights (LATER) | 6 to 8 |
| 10 | [`10-performance-and-verification.md`](10-performance-and-verification.md) | Budgets, cross-step test matrix | all |

**Steps 6 to 8: DONE (plan 451, 2026-10-21).** A person outside takes a lying item (a part action "Take" on its part, within reach, refused with the slot reason when full) and puts one down (a click on a cell of their own window, `inv.place:`); a placed item is a one-part Debris-typed landed craft, so it saves, loads and draws like any vessel and adds nothing to another craft. The "EVA Science" button is in the crew window, disabled with "needs an EVA science kit" until the person carries the kit (the kerbal's `evaScience` module now reads `requiresInventoryPart` and `requiresEVASituation`; the run yields the experiment's 25 `[C]`, the kit is not used up `[H]`, one setting, `EvaScienceKitsUsedPerRun`). A repair now needs and uses up repair kits (`needs 1 repair kit, carrying 0` after the level and reach gates; one kit per repair `[H]`, `RepairKitCost` for a size rule, `RepairKitsRequired` off for a game with no kits). Not done: dropping an item from a height or onto a moving vessel (a placed item is pinned where the person stands), a physics body for it, the `repair1`/`repair2` sound is named by the session (`LastRepairEffect`) but not yet played by the head, item icons. See [`../451-inventory-kits-pickup.md`](../451-inventory-kits-pickup.md).

**Step 10: DONE (plan 460, 2026-10-21).** Inventory adds no work to a physics step (the same flight, 6.06 vs 6.29 ms on the 600-part craft, with and without content), a window refresh is 15 to 20 us, and the person's per-frame item questions are cached on the module text (45 us to 0.4 us). The cross-step matrix names the test class for every step. Step 9 (EVA construction) stays LATER. See [`../460-inventory-performance.md`](../460-inventory-performance.md).

**Step 9: DONE for stack-node parts (plan 1460, 2026-11-04).** EVA construction mode from the public wiki's rules: engineers only, 10 m reach, a lift limit of 60 kg times 9.81 over the local gravity (plus 60 kg for each other person outside within reach, none in space), the root and a part that holds another cannot be moved. A carried storable part attaches to a free stack node, a part comes off into the pack, a part moves to another node of the same craft or another. Crew window button and part-window actions; harness `science -science-script construction`. Surface mounts: plan 1463. Not done: the editor's gizmo, ground parts (anchor, lights, deployed science). See [`../1460-eva-construction.md`](../1460-eva-construction.md).

Steps 1 to 5 are a shippable milestone (slots, editor, save, kerbal items). Steps 7 and 8 are independent after 5.

## 5. Cross-cutting dependencies

- **Crew window (plan 438).** Buttons for a person outside live in `CrewPanel`; step 7 adds one, gated like the existing ones (disabled with the reason as the tooltip).
- **Repair (plans 430, 433).** `ActionRepairPart` and the `CrewTraits` level gates exist; step 8 adds the kit as a cost, not a new gate.
- **Chute and jetpack (plans 358, 395).** Today the EVA kerbal has both built in; step 5 makes them the two default items with the same behaviour while carried.
- **Mass (plan 015).** Stored mass is read per step; mass properties include or exclude the inventory per owner observation 3.

## 6. Owner observations needed (all `[H]` until supplied)

1. Unit of `packedVolume` and `packedVolumeLimit`; what `packedVolume = -1` means exactly (not storable?).
2. Editor UI: where the slots show, drag and stack-split behaviour, what a part with an inventory shows in its info.
3. Does a stored item's mass add to the vessel's mass and CoM; does it change drag?
4. Pick-up and place controls outside: key, reach, how a placed item looks and behaves on the ground, in water, in orbit.
5. How many science or repair kits one use consumes, and how a repair uses its stack (the cfg text says more than one repair kit may be needed for especially large parts).
6. What EVA Science does when performed: report text, once per situation or repeatable, the `Supplies` cost of 5 on reset, which situations.
7. A saved `.sfs` fragment with a kerbal carrying a science kit and a repair kit, and a container with a stack above 1 (gives the `STOREDPART` form with `quantity > 1`).
8. Which parts can be attached in EVA construction, and the rules (step 9).
