# 447: inventory steps 4 and 5 (editor slots, flight and EVA inventory)

**Status:** DONE 2026-10-20 (owner pre-approved, asleep). Roadmap: [`inventory/README.md`](inventory/README.md), steps [04](inventory/04-editor-slots.md) and [05](inventory/05-flight-and-eva-inventory.md). Godot head only.

## Problem

Steps 1 to 3 (plan 446) gave the model and the save format, but nothing showed slots, nothing wrote them into a `.craft`, and a person outside still had a built-in chute and jetpack.

## Outcome

Editor (step 4):
- `PartLaunchSettings.InventoryModule` (the module as config text; null is the part's start, an emptied container is a module with no items). The craft writer emits the module, the loader reads it (only when it holds items or the part has `DEFAULTPARTS`).
- `sim/Inventory/EditorInventory` (open a container from text or from `DEFAULTPARTS`, refusal wording, "2 of 3 slots, volume 40 of 100", item cost) and `PartWindowModel.Inventory` row with the actions `editor.inv.add:`, `addto:`, `move:`, `remove:`, `xfer:` (symmetry copies share contents; moving between copies is refused). `PartWindowModel.DropActionId` is the one rule for what a drop asks for.
- Cost: stored items add their cfg `cost` to the dry cost (draft, craft text, flying vessel). Gating: an item follows `PartAvailability` (tech node and entry cost); a locked item is dim with the reason and refused by the action.
- Godot: a slots section in the part window built from the UI kit (`InventorySlotButton`, `InventoryDropZone`): click an offered item to add, drag it (or a tile of the part list) onto a slot, drag between slots and between two parts' windows, drag a stack onto the strip or the part list to remove it. Refusals reach the editor's status line.
- Launch: `ApplyCraftInventory` turns each part's module into `WorldVessel.InventoryStates`.

Flight (step 5):
- `CrewMember.Inventory` reads the roster's `INVENTORY` node; going outside seeds the person's two slots from it, else from the person part's `DEFAULTPARTS` (`evaChute`, `evaJetpack`); boarding writes them back (`RosterInventory.ToRosterNode`, the `inventory` pair rewritten as the item names `[H]`).
- The jetpack and chute follow the items: without `evaJetpack` the switch is refused (and a pack that leaves is switched off), without `evaChute` it cannot open, and an open chute cannot be moved out. A session with no part catalogue keeps the built-in behaviour (no separate flag needed).
- `DemoFreePlaySession.TransferItem`, `MoveItemWithin`, `StoreEvaItems` and the `inv.move:` / `inv.xfer:` / `inv.storeall` actions; one end must be the person, the other within plan 405's reach. The container's part window shows "You carry" beside its slots and a "Store carried items" button.

## Not done

- A stored item's mass is not added to the vessel's mass or CoM (owner observation 3, `[H]`); the window shows the stored mass.
- Cells show text, not part icons.
- Slot-split gesture, a lock, and the original's exact layout are guesses (`[H]`, owner observation 2).
- The roster is only updated on boarding; a person who is lost keeps their old roster items.
- Pick up and place, kits' use: steps 6 to 9.

## Tests

`InventoryEditorFlight447Tests` (Sim, 18; the flight ones read the install). Harness `-harness editor-inventory` (`EditorCheck.Inventory.cs`).
