# 460: inventory step 10, performance budgets and the cross-step matrix

**Status:** DONE 2026-10-21 (owner pre-approved, asleep). Godot head only. Roadmap step: [`inventory/10-performance-and-verification.md`](inventory/10-performance-and-verification.md). Step 09 (EVA construction) stays LATER.

## Problem

Steps 1 to 8 (plans 446, 447, 451, 452) shipped inventories, but nothing had measured what they cost per physics step and per UI refresh, and the step doc's test matrix was a list of intentions.

## Outcome

**Measured** (`tests/Periapsis.Sim.Tests/InventoryPerf460Tests.cs`, install-backed, `sim/` optimised; the 600-part reading needs `PERIAPSIS_BENCH_CRAFT=<path of CPU Test 600 v23_5.craft>`, never committed):

| Reading | 600-part craft (no containers: it carries no inventory content) | 121 parts, 120 containers each holding 2 repair kits |
|---|---|---|
| Physics step, with content / the same craft with the content stripped (interleaved, 200 steps each) | 6.06 / 6.29 ms (no difference) | 1.17 / 1.26 ms (no difference) |
| Step rewrites `InventoryStates` | never: the dictionary is the same object after 100 steps | never |
| One container's slots row (a window refresh) | 18.6 us | 15.4 us |
| Every container's row (never asked for in one frame) | 13.7 us (1 container) | 2.0 ms (121 containers, 16 us each) |
| Person's `CarriedRow` | 18 us | 22 us |
| Person's `EvaHasItem` / `CarriedCount`, asked every frame by the EVA action rows, the crew window and the repair and science gates | **0.38 / 0.34 us** (was 45 / 50 us) | 0.32 / 0.32 us |

- **Per step: zero.** `WorldVessel.InventoryStates` is a field of the vessel record, null for a craft with no content, and carried untouched by a step; only a topology change (split, dock, undock) filters it (`KeepForParts`), as for `LightStates`. A craft that stores items flies exactly like the same craft with the content stripped (position and velocity equal to 1e-9 after 150 steps; stored mass is not counted, owner observation 3 `[H]`).
- **Per UI refresh: over budget in one place, fixed.** The person's "what do I carry" questions parsed the module text on every call (45 us, four to six calls a frame outside). `DemoFreePlaySession.PersonCounts` now keeps the item counts and re-parses only when the person's module text is a new string (a change always writes one, `SaveHolder`), 0.4 us. A test empties the slots and checks the answers follow.
- **Totals are cached per container** (`ItemInventory.Version`; `Totals_follow_every_change_through_the_cache`, plan 446), the largest install container has 24 slots, a full recompute is trivial. The editor slots row is built by `PartWindowModel.BuildInventoryRow` for the selected part only, the flight row by `InventoryRowOf` for each open part window only.
- **World items (step 6)** are ordinary one-part vessels, not a simulation of their own: they cost what any landed vessel costs and are loaded only near the player. No separate cap was added; the number lying around is the player's.

**Not an inventory cost, found while measuring:** `GetAvailableActions` for the person outside with the 600-part craft beside them takes 5.9 ms (0.29 ms with the 121-part craft); `EvaHasItem` is 0.4 us of it. Recorded in `known-bugs.md`.

## Cross-step test matrix (what proves each row, all passing)

| Step | Proof |
|---|---|
| 1 Data | `InventoryData446Tests` (both modules, flags, unread keys) and `ItemInventory446Tests.Install_kits_stack_per_their_config_and_every_container_loads_its_defaults`: 33 of 33 containers built from the install, every default pack fits |
| 2 Model | `ItemInventory446Tests`: limits, refusal order, stacks, move/merge/swap/split, transfer conserves counts, `Random_operations_never_exceed_a_limit_and_never_lose_an_item`, totals through the cache |
| 3 Save | `StoredParts446Tests`, `ItemInventory446Tests` (flight save with unknown fields, split, dock merge, a world with no inventory writes no key); the install census in plan 446: 3,700 of 3,700 `STOREDPART` nodes, 295 files |
| 4 Editor | `InventoryEditorFlight447Tests`: drag in/out/between, refusal reasons, item cost in the craft cost, craft write and load, locked items; harness `-harness editor-inventory` (drag, launch, flight window) |
| 5 Flight | `InventoryEditorFlight447Tests`: launch defaults, transfer with the reason, jetpack and chute follow the items, boarding keeps them, out of reach refused, roster node |
| 6 Pick up and place | `InventoryKits451Tests`: place and take conserve counts, reach and full refusals, a placed item saves and loads at the same pose |
| 7 Science kit | `InventoryKits451Tests` (button needs the kit, 25 Mits, follows the kit at once); plan 438 regression in `EvaSuit395Tests` and `CrewExperience408Tests`; harness `-harness science -science-script kits` |
| 8 Repair kits | `InventoryKits451Tests`: no kit refused, a stack of 2 leaves 1, two-kit cost refused with one held, level and reach gates first; the plan 430 and 433 repair tests (`PartBreakage430Tests`) in the same run; the harness script above |
| 10 (this plan) | `InventoryPerf460Tests`: zero state work per step and the flight is identical with and without stored items, a save mid-outing returns every container and the person's slots, the person's answers follow a change through the cache, two timing readings |
| 9 Construction | defined when scheduled |

The stock-craft invariant (a craft with no inventory content launches unchanged): `InventoryStates` is null after launch and after 100 steps, the flight save writes no inventory key, and a craft whose content is stripped flies identically.

## Tests

`dotnet test Periapsis.sln` (Data and Sim lines), the inventory classes above, and the two harness scenarios run once at completion (low quality, silent, temporary saves).

## Not done

Owner acceptance: section 6 of the roadmap README is not answered; its items stay `[H]` and are listed there. Step 9.
