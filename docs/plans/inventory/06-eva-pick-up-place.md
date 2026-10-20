# Inventory step 6: EVA pick up and place

**Status:** DONE (plan 451, 2026-10-21; a placed item is a one-part Debris craft, see `../451-inventory-kits-pickup.md`). Roadmap: [`README.md`](README.md). Depends on step 5; plan 405 (reach).

## Goal

A person outside picks up a cargo item lying on the ground or on a vessel and puts it in their inventory, and places an item from their inventory on the ground or against a vessel.

## What is known

- Cargo items are parts with a model, `CoMOffset`/`CoLOffset`/`CoPOffset`, drag values and `crashTolerance` (kits 12 and 14) and `attachRules = 0,0,0,0,0` (no attachment) `[C]`: a placed item is a free object, not a vessel part.
- `groundAnchor` and two ground lights use `ModuleGroundPart` (volume 40 for the anchor) and `attachRules = 0,0,1,1,0` on the anchor (surface-attach allowed) `[C]`; those are step 9.
- The controls, the reach, the look of a placed item, its physics, whether a dropped item can be lost: not in the bytes. `[H]`, owner observation 4.

## Design

- **World item.** A small entity (part name, snapshot, position, orientation) in the world, given a rigid body of the cfg mass (kits 0.005, 0.015 t `[C]`), colliders from the model, resting on terrain and vessels; saved in the flight save like a vessel of one part (`[H]`: or as a new `PERIAPSIS_*` node; the choice is made with the reader of step 3).
- **Pick up.** Within reach (plan 405) of an item, a "Take" action in the item's menu moves it to the first fitting slot (step 2) or refuses with the reason.
- **Place.** An inventory cell's "Place" puts the item in front of the person; a placed item can be taken again.
- **Not part of a craft.** A placed item never joins mass or drag of a vessel.
- **Loading.** Items exist only near the player (the same load radius as other vessels).

## Checks

1. Take then place restores the inventory and leaves one world item (count conserved).
2. Out of reach refused; full inventory refused with the reason.
3. A placed item rests on flat ground and on a deck (harness scenario, no sinking, no launch).
4. Save and resume: world items persist at the same pose.

## Risks

- Physics of small objects (jitter, tunnelling): cap simulated bodies and sleep resting ones (step 10).
