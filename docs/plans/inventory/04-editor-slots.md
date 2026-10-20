# Inventory step 4: editor slots and drag

**Status:** DONE (plan 447, 2026-10-20). Roadmap: [`README.md`](README.md). Depends on steps 2 and 3; plans 380 (part-window rows) and 375.

## Goal

In the editor, a part with an inventory shows its slots in the part window; the player drags cargo items from the part list into slots, between slots and between parts, and out again. Limits are shown and enforced; the draft saves with the contents.

## What is known

- Slot count and volume limits per part `[C]` (README section 2); item volumes and stack sizes `[C]`.
- Cargo items are parts with `category = Cargo` `[C]` (`Parts/Cargo/*`, `subcategory = 0`); the editor catalogue already lists categories.
- The original UI (layout, drag gestures, stack split, a lock) is not in the bytes: `[H]`, owner observation 2.

## Design

- **Catalogue.** A Cargo category and storable items offered in it; a stored item is not placed on the craft (no attach node: `attachRules = 0,0,0,0,0` on the kits `[C]`).
- **Part window.** A slots row (plan 380 row pattern): N slot cells, used and limit volume ("40 of 100" `[H]` wording), cells show icon, quantity.
- **Drag.** Drag from the cargo list or another cell to a cell; hover shows the refusal reason (step 2) as tooltip, never a silent drop. Drag out to the list removes.
- **Draft.** `EditorAssemblyDraft` entry carries the inventory; `EditorAssemblyDraftCraftWriter` writes it (step 3). Mirror/symmetry copies empty inventories (`[H]`).
- **Default contents.** A part with `DEFAULTPARTS` starts with them.
- **Cost and mass.** Item cost joins the craft cost (`cost` in each cfg `[C]`: chute 10, jetpack 25, repair kit 75, science kit 150); mass per owner observation 3.
- **Career gating.** Items follow `TechRequired` and `entryCost` like parts (`start`, `spaceExploration`, `miniaturization`, `specializedConstruction` `[C]`).

## Checks

1. A pod with 1 slot and volume 50 accepts a 10 item and refuses a second (slot) with the reason shown; a 3-slot, 60-volume unit accepts three 20-volume items and refuses a 25.
2. Drag in, save, reload: slots equal.
3. Cost readout includes items (hand-worked: pod plus one science kit adds 150).
4. Harness: editor scenario drags a repair kit into a pod, launches, the item is present in flight (step 5).

## Risks

- UI shape guessed: kept behind the plan 380 row; owner reviews against the original.
