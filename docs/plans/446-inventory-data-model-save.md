# 446: inventory steps 1 to 3 (data reader, model, save format)

**Status:** DONE 2026-10-20 (owner pre-approved, asleep). Roadmap: [`inventory/README.md`](inventory/README.md), steps [01](inventory/01-data-reader.md), [02](inventory/02-inventory-model.md), [03](inventory/03-save-format.md). Godot head only; nothing visible changes.

## Problem

Parts and kerbals have inventory slots in the original; the engine has no model of them, reads none of the config keys and drops the saved items.

## Outcome

- `data/Parts/InventoryModuleData.cs`: `InventoryModuleData` and `CargoPartData` readers (every unread key is listed; none on the install), `InventoryParts` module lookups.
- `data/Inventory/`: `StoredPart` (typed fields over the verbatim `STOREDPART` node, rewritten in place only where changed) and `InventoryModuleState` (the whole `ModuleInventoryPart` or roster `INVENTORY` node, items rewritten, everything else kept).
- `sim/Inventory/`: `ItemInventory` (add with stacking, remove, move, merge, swap, split, transfer; refusal reasons; cached totals), `InventoryCatalogue`, `InventoryLimits`, `InventoryStateCodec`.
- `WorldVessel.InventoryStates` (part id to module text), saved as `PERIAPSIS_INVENTORY_STATES`, carried through `KeepForParts`, the dock merge and the undock split like `ScienceStates`. A world with no inventory writes no new key.

Measured on the install: see the README outcome (33 of 33 containers, 371 cargo modules, 3,700 of 3,700 `STOREDPART` nodes in 84 files, 0 unknown fields, 0 round-trip mismatches).

## Findings and decisions

- Roster correction: the saved items are in `KERBAL` > `INVENTORY` (1,850 nodes), not in a module. Both forms are one reader.
- Refusal order is `[H]`: not storable, volume, mass, slots.
- The EVA `inventory = ...` pair is derived and kept as read (`[H]`); the step that moves items outside decides what it says.
- `TailSplit` (a synthetic path that never carried any per-part map) is left as it is; `DecouplerSplit`, the undock split and the dock merge carry the inventories.

## Not done (later steps)

Editor draft and `.craft` write keep the module (step 4); the roster's per-person inventory feeds the crew state (step 5).

## Tests

`InventoryData446Tests`, `StoredParts446Tests` (Data); `ItemInventory446Tests` (Sim).
