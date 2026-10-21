# Inventory step 10: performance and verification

**Status:** DONE (plan 460, 2026-10-21). Roadmap: [`README.md`](README.md). Depends on all. Measured: a step costs the same with and without stored items (6.06 vs 6.29 ms on the 600-part craft, 1.17 vs 1.26 ms with 120 containers; `InventoryStates` is never rewritten by a step), a slots row is 15 to 20 us, and the person's item questions fell from 45 to 0.4 us by caching on the module text. The matrix below is filled in [`../460-inventory-performance.md`](../460-inventory-performance.md) with the test class that proves each row. Step 9 is still LATER; owner observations (README section 6) are still `[H]`.

## Goal

Inventories cost nothing per step on craft without items, and the whole feature is verified across steps in one matrix.

## Budgets

- A vessel with no inventory content: zero added work per step (sparse map, like `LightStates`).
- Totals (volume, mass) cached per inventory and recomputed on change only; the largest container in the install has 24 slots (`CargoStorageUnit` `[C]`), so a full recompute is trivial.
- World items (step 6): at most a fixed number simulated near the player, resting items asleep; the cap is chosen in the plan with a measurement.
- Editor: the slots row builds only for a selected part.

## Cross-step test matrix

| Area | Tests |
|---|---|
| Data (1) | Census: 33 inventory and 371 cargo files, key histograms, zero unknown keys |
| Model (2) | Limits, stacks, move conserves counts, random-operation property test |
| Save (3) | 84 of 84 install files round trip; 3,700 of 3,700 `STOREDPART` nodes parse |
| Editor (4) | Drag, refusal reasons, cost readout, draft save |
| Flight (5) | Spawn defaults, transfer, jetpack/chute dependency, resume |
| Pick up and place (6) | Conserved counts, reach and full refusals, persistence |
| Science kit (7) | Button gating, run, plan 438 regression |
| Repair kits (8) | Refusals, consumption, plan 430/433 regression |
| Construction (9) | Defined when scheduled |

Harness scenarios (low graphics, silent, temporary saves per `AGENTS.md`): editor drag then launch; EVA with kit then science; EVA repair with a stack of 2; save and resume mid-EVA. The stock-craft invariant: a craft with no inventory content launches bit-identically to before.

## Owner acceptance

Section 6 of the README closed or each unanswered item marked `[H]` in the shipped plan.
