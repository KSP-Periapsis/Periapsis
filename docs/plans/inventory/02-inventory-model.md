# Inventory step 2: the inventory model in `sim/`

**Status:** DONE (plan 446). Roadmap: [`README.md`](README.md). Depends on step 1. Class `ItemInventory` (named so it is not taken for `ResourceInventory`), namespace `Periapsis.Sim.Inventory`. Tests: `ItemInventory446Tests`. Refusal order chosen `[H]`: not storable, volume, mass, then slots, which is what makes the worked examples below read as written (a full two-slot person refuses a third item by volume, not by slots). Over-asking a slot (`TryRemove` of more than it holds) answers `Empty`; a bad slot number answers `NoSuchSlot` (added to the list). A container loaded from a save grows rather than drop an item when it holds more than its slot count.

## Goal

One pure model for "a container with slots": add, remove, move, stack, and the limits, with no Godot and no session dependency.

## What is known

- Limits per container: slot count `[C]`, `packedVolumeLimit` `[C]`, `massLimit` on the kerbal `[C]` (0.065, the same unit as part mass in tonnes: chute 0.004 + jetpack 0.02 = 0.024 is under it `[C]` arithmetic; unit `[H]`).
- Per item: `packedVolume`, `stackableQuantity`, part `mass` (cfg) `[C]`.
- Default kerbal contents: `evaChute`, `evaJetpack` `[C]` (volumes 10 + 17 = 27 of 40).
- A slot holds one item type, stacked up to `stackableQuantity`. The save has `slotIndex`, `quantity`, `stackCapacity` per slot `[C]` (README section 2); that a stack's volume is `quantity x packedVolume` is `[H]` (owner observation 1).
- Whether the volume limit applies to the sum of all slots: `[H]` (the key name suggests it).

## Design

- `Inventory { Slots[]; VolumeLimit; MassLimit? }`, `InventorySlot { PartName, Quantity, StackCapacity, Variant, Snapshot? }`.
- Operations return a refusal reason (plan 408 pattern): `NoFreeSlot`, `VolumeExceeded`, `MassExceeded`, `NotStorable`, `StackFull`, `Empty`.
- `TryAdd(item)` stacks into a matching non-full slot first, then the first free slot; `TryMove(from, to)` for drag; `Split`/`Merge` of a stack `[H]` (UI, observation 2).
- Totals (`UsedVolume`, `StoredMass`) cached and invalidated on change (roadmap step 10 budget).
- Owner of an inventory: part id or person id; `WorldVessel` keeps a sparse map like `LightStates` (see robotics step 2).

## Checks

1. Hand-worked: kerbal with chute and jetpack holds both (27 of 40); a third item of volume 15 is refused `VolumeExceeded`, a second jetpack (17) is refused (44 over 40) `[C]` data, rule `[H]`.
2. A slot count of 1 and a 75-volume cabin take one item of 50 and refuse a second; stacks of 4 kits: 4 fit one slot, a fifth takes a second slot.
3. Move between two containers conserves counts (before = after).
4. Property test: random add/remove/move never exceeds a limit and never loses an item.

## Risks

- Volume rule wrong (observation 1): isolated to one function.
