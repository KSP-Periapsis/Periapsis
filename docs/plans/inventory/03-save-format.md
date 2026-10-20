# Inventory step 3: save format (`.craft`, `.sfs`, Periapsis flight saves)

**Status:** PLAN. Roadmap: [`README.md`](README.md). Depends on step 2. Mostly `[C]`: the install's saves hold 3,700 `STOREDPART` nodes.

## Goal

An inventory survives editor, `.craft`, launch, flight, `.sfs`, split, dock and EVA, and a file written by the original loads with every stored part kept.

## What is known `[C]`

- Part `MODULE` `ModuleInventoryPart` with `isEnabled`, `stagingEnabled`, `EVENTS`, `ACTIONS`, `UPGRADESAPPLIED`, and `STOREDPARTS { STOREDPART { slotIndex, partName, quantity, stackCapacity, variantName, PART {...} } }`; `STACKAMOUNTS {}` appears on some modules (22 nodes).
- EVA kerbals' module also has `inventory = evaChute,evaJetpack` (1,850 of the nodes).
- A `STOREDPART` holds a full `PART` snapshot (name, `cid`, `persistentId`, `mass`, `temp`, modules...), the same shape as a vessel `PART`.
- 84 craft and save files hold the module; empty containers write an empty `STOREDPARTS {}`.
- Not in the bytes: `quantity > 1`, kits (owner observation 7).

## Design

- Reader and writer in the existing craft/save code, field names as above.
- The snapshot is kept verbatim (unknown fields and modules round-trip); a snapshot of a part we know is rebuilt from the catalogue plus the snapshot's module state.
- Fresh `persistentId`/`cid` are not invented on load; a moved item keeps its snapshot.
- Flight: `World.BuildVesselNode` writes the module; EVA kerbals' inventory is written with the person's vessel; `FlightVesselSnapshot` reads it; carried through split, merge, rename, `KeepForParts`.
- A craft with no inventory writes no new nodes where the original writes none (stock-craft invariant).

## Checks

1. Round trip all 84 install files that hold the module, node-for-node (84 of 84).
2. 3,700 of 3,700 `STOREDPART` nodes parse with zero unknown fields.
3. Hand-built: stack of 4 kits writes `quantity = 4`, `stackCapacity = 4` and loads equal (`[H]` until the sample).
4. Save and resume mid-flight with a moved item: same slots.
5. Split and dock: each inventory follows its part (item count before = after).

## Risks

- `quantity > 1` form unseen: the writer follows the key names; fixed when observation 7 arrives (one-file change).
