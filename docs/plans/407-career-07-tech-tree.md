# 407-career-07-tech-tree.md - The tech tree and part research (career step 07)

**Status:** DONE (2026-10-20). Godot head (Unity frozen, ADR-017); rules in `sim/` and `data/`. **Branch:** `407-career-07`. Implements [`career/07-tech-tree.md`](career/07-tech-tree.md); the roadmap is [`career/README.md`](career/README.md). Builds on plan 406 (the ledger, `ScienceModeGate`, `IScienceBalance`), 405, 404 ([`docs/33`](../33-science-data.md)), the hub's research building (plan 252) and the editor's parts grid (plan 317). Career step 01 (game modes, `CareerState`, plan 402) is built in parallel and had not landed when this was written: this step touches none of its files and meets it through the same seams as plan 406 (`ScienceModeGate` for the mode, the ledger for the balance).

## Goal

A science or career game starts with the first technology only. The player spends science points in the research building to buy technologies; a bought technology makes its parts available. The editor's parts grid lists only available parts (the rest behind a toggle, greyed with a lock), a craft that holds a locked part cannot launch and says which parts and which technologies, and sandbox has every part and no tree. The research and the points save and load together.

## Problem

- `TechTree.cfg` is not read; `PartDefinition` carries no `TechRequired`, `cost` or `entryCost`.
- Every part is always available; the editor grid and the launch ignore the mode.
- The research building opens only the archive (plan 406); there is nothing to spend science on.

## Solution

**Data** (`data/Science/TechTreeCatalogue.cs`, [`docs/34`](../34-tech-tree.md)). `TechNode` (every key of an `RDNode`: id, title, description resolved through the dictionary, cost, `hideEmpty`, `nodeName`, `anyToUnlock`, icon, position, scale, the `Parent` links with their sides) and the catalogue (nodes, children, roots, start nodes, depth, leaves, problems and unread keys, both empty over the install). `PartDefinition` gains `TechRequired`, `Cost` and `EntryCost`. **Census** (63 nodes, 81 links, one root, 39 `anyToUnlock`, 19 nodes with several parents, depth 8; every one of the 505 parts that has a node resolves, 2 are `Unresearcheable`, 9 name none; two nodes unlock no part and are exactly the two the file marks `hideEmpty`): `docs/34`.

**Rules** (`sim/Career/`, a new folder, namespace `Periapsis.Sim.Career`). `TechState` (researched nodes, purchased parts, change event, config-node codec); `TechRules` (status, `Check`, `TryResearch`: parents by `anyToUnlock` `[P]`, the balance against the cost, spend exactly the cost); `PartAvailability` (the one predicate: sandbox true; science and career the node researched; no `TechRequired` always; an unknown node or `Unresearcheable` never; `EntryGate` is the career hook for the entry cost, empty until funds exist) with `LockOf`, `LockedAmong` and the launch refusal text. `ScienceLedger.TrySpend` spends from the balance and from the launch mark, so a revert never refunds research.

**Session** (`DemoFreePlaySession.Tech.cs`, `TechTreeModel`). `TechTree`, `Tech`, `PartAvailability`, `ResearchNode` (with a message), `UnlockAllTech` and `AddSciencePoints` (the cheats), `BuildTechTree` (nodes, links, statuses, affordability, part counts) and `BuildTechNodeDetail` (the panel), `LockedPartsInCraftText` and `LaunchRefusalForCraftFile`, `TechNodeHidden`. The bootstrap loads the tree and hands the part catalogue over. **Save:** a `PERIAPSIS_TECH` node at file scope in a save point (`World.TechState`, kept current by the session; `FlightResume` loads it) and the game's `tech.cfg`; `revert` leaves research as it is. A game with no file begins with the start node.

**Godot.** `Ui/TechTreeCanvas` (the tree as a node graph at the positions from the data, pan by drag, zoom by wheel about the pointer, tiles outside the view not painted, links lit from researched parents, status colours); `Ui/TechTreeWindow` (movable window sized to the screen: headline with the balance, the canvas, a side panel with title, cost, description, the any/all rule, parents, the Research button with the reason it is disabled, the node's parts with rendered pictures, mass, cost and entry cost, an Archive button for plan 406's window); `Ui/TechIcons` (the install's `RDicon_` textures through the texture catalogue); `Ui/TechStore` (`tech.cfg`); the hub's research building opens the window (`HubClickKind.OpenTechTree`; sandbox gets a notice); the editor's `CataloguePanel` takes the availability (available parts only; "Show locked parts" adds the rest greyed with a lock and a tooltip naming the technology; a click on one picks nothing; empty categories dimmed); `VesselEditor` flags a loaded craft with locked parts, shows "N locked" in its status line and refuses Launch with the parts named; the hub's craft picker refuses likewise with a notice and a message; debug window: "Add 100 science" and "Unlock all technologies".

## Decisions

- **Locked parts are hidden by default** with a toggle that greys them (the step doc says greyed with a lock plus an "available only" filter; the original's behaviour is `[OBS]`, so both are offered and the default is the one that shows the player only what they can use).
- **Nodes the file marks `hideEmpty` that unlock no part are not shown** (two nodes, both leaves) `[P]`.
- **Part-by-part purchase (entry cost) is a hook only**, as the brief says: `PartAvailability.EntryGate` and `TechState.PurchasedParts` exist, the funds do not (step 02).
- **`anyToUnlock`** is read as any-one-parent when True, all when False `[P]`.

## Not done on purpose

The entry-cost purchase and funds (step 02); the research building's level limiting node costs (step 03); contract and strategy effects on science (steps 09, 12); a Unity head; folding `tech.cfg` into `career.json` and `TechState` into step 01's `CareerState` (the types are plain and ready; do it when 01 lands).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Science/TechTreeCatalogue.cs`, `data/Parts/PartDefinition.cs` | New / modify | The tree; `TechRequired`, `Cost`, `EntryCost` |
| `sim/Career/TechState.cs`, `TechRules.cs` | New | State, rules, availability |
| `sim/Science/ScienceArchive.cs` | Modify | `TrySpend` |
| `sim/Presentation/DemoFreePlaySession.Tech.cs`, `TechTreeModel.cs`, `FlightSessionBootstrap.cs`, `FlightResume.cs`, `HubFacilityRules.cs`, `sim/World/World.cs` | New / modify | Session, models, save node, hub click |
| `godot/Scripts/Ui/TechTree*.cs`, `TechIcons.cs`, `TechStore.cs`, `CataloguePanel.cs`, `DebugWindow.cs` | New / modify | Window, canvas, icons, store, grid gating, cheats |
| `godot/Scripts/Editor/VesselEditor.cs`, `EditorCheck.Tech.cs`, `EditorCheck.cs`, `Boot/BootFlow.cs`, `Hub/*`, `Boot.cs`, `Boot.Debug.cs` | New / modify | Editor flags and refusal, hub, harness scenario `tech` |
| tests | New | `TechTree407Tests` (Data), `Tech407Tests` (Sim) |
| `docs/34-tech-tree.md`, `docs/00-project-plan.md`, `docs/plans/career/README.md`, `godot/README.md` | New / modify | Decode, checklist, step marked done |

## Verification

Data (`TechTree407Tests`): the install's 63 nodes, 81 links, one root, costs, 39 any-to-unlock, no problem or unread key, every node reachable, every title resolved, the part census (505 resolve, 2 marker, 9 none, 0 unknown, two empty nodes), a made-up tree with a missing parent. Sim (`Tech407Tests`): a hand-built tree with any and all parents (too few points, exact cost, a parent missing, balance 957 after 5 + 8 + 10 + 20 from 1000), sandbox, the launch mark, the state's text and a damaged file, availability per mode with the career hook, the launch refusal text; on the install a new science game has 22 of 483 parts, research with 4, 5 and 2 points through the session, the model (61 nodes, 79 links), the stock craft refused with its 21 parts named (20 once Basic Rocketry is researched) and let through after unlocking everything, the save and a resume, a revert leaving the research. Harness `tech` at 1600x900 and 1280x720 through real mouse events: sandbox notice and full grid, the tree window and its icons, a click on a tile, Research with no points and with the cost, the wheel, the editor's filtered grid, the toggle, a locked tile, the flagged craft, both launch refusals, and the launch after everything is researched.

## Outcome

- **Built as planned.** The tree, the state and rules, the one availability predicate, the session wiring and save, the research window, the gated editor grid, the launch refusal and the cheats. Numbers in [`docs/34`](../34-tech-tree.md).
- **A data finding changed what is shown.** The two nodes that unlock no part (`nanolathing`, `experimentalMotors`) are exactly the two the file marks `hideEmpty = True`, so the screen shows 61 nodes and 79 links and refuses to research the two; the file's 63 and 81 are what the catalogue holds.
- **A craft the install ships cannot launch in a new science game** (the stock Kerbal X needs 21 locked parts), which is the point of the rule; sandbox is untouched.
- **Full run:** `dotnet test Periapsis.sln` prints two `Passed!` lines: Data 1331, Sim 3647 (with `PERIAPSIS_KSP_INSTALL` set; install-backed tests ran). New: `TechTree407Tests` (4) and `Tech407Tests` (12).
- **Harness:** `tech` passes at 1600x900 and 1280x720; `hub` passes at 1600x900; `editor-catalogue` fails only on the three protective nose cones whose previews never render (known-bugs, plan 353), as before.
- **Not touched: step 01's files.** When 01 lands, wire `GameModeRules.HasScience` into `ScienceModeGate`, move `TechState` into `CareerState` and `tech.cfg` into `career.json`.
- **Owner observations still needed:** `docs/34` section 8.
