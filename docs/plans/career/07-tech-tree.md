# Career 07: the tech tree

**Size:** L. **Depends on:** 06 (and 03 for the R&D level gate). **Ships:** nodes bought with science, parts locked until unlocked, the editor showing locked parts, and the R&D tech screen.

## Goal

Science and career start with the first node(s) only. The player spends science points to unlock nodes; unlocking a node makes its parts available. In the editor the catalogue shows locked parts (greyed with the node name) or hides them per the original's behaviour, and refuses to launch craft containing locked parts (a loaded craft with locked parts is flagged).

## What exists to build on

`GameData/Squad/Resources/TechTree.cfg` (`docs/25` section 5); part cfg `TechRequired` and `entryCost`; the editor catalogue (plans 017d, 317), `PartCatalogueQuery`; step 06's science balance; `PartAvailability` predicate (README rule 7).

## Data to decode

- `RDNode` entries in `TechTree.cfg`: `id`, `title`, `description`, `cost` (science), `hideEmpty`, `nodeName`, `anyToUnlock`, `icon`, `pos` (x y z, tree layout), `scale`, nested `Parent` (`parentID`, `lineFrom`, `lineTo`, with an arrow flag). Census: node count, cost distribution, roots, max depth, orphan nodes (denominators).
- `TechRequired` on each part (parsed already or not; confirm), and `entryCost` (the extra funds a part costs to unlock in career **[C data; use rule `[P]`]**).
- The node icons (`icon` names) map to textures in the install's UI atlas; check that the icon list exists in assets (`assetprobe`), else draw labelled tiles.
- Starting nodes: the root node (usually `start`) plus any a difficulty preset grants **[OBS]**.
- Whether `anyToUnlock` means any one parent suffices (the original: true on most nodes). `[P]`.

## New shared sim rules

- `TechTree` catalogue, `TechState` (unlocked set, in `CareerState`), `UnlockNode(id)`: needs one or all parents per `anyToUnlock`, needs science >= cost; spends the points. In career, a part that is in an unlocked node still needs its `entryCost` paid as funds to be used **[OBS: confirm the original's flow; it offers a "purchase" per part in the tree]**.
- `PartAvailability.IsAvailable(part)`: sandbox true; science: node unlocked; career: node unlocked and entry cost paid. Parts with no `TechRequired` are always available (or never; `[P]` always).
- Variants and sub-part availability follow the base part.
- Launch validation: refuses craft with unavailable parts, naming them; stock sample craft that contain locked parts show a warning on load.
- R&D level cap on the highest node tier (a building level, step 03 limits which node costs can be bought **[OBS]**).
- Cheat: unlock all.

## UI

R&D screen from the hub: pan-and-zoom tree of nodes drawn from `pos`, lines from `Parent`, node states (unlocked, researchable, locked), a side panel with the node's parts (each with cost, mass, a description from the catalogue), the Research button and the balance. Editor: locked parts shown greyed with a lock icon and the node name in the tooltip; a filter for "available only". Hub: science balance everywhere science is shown.

## Save format

`career.json`: `techNodes` (list of unlocked ids), `purchasedParts` (names; career only). Revert: does not revert (the tree is bought outside flight) but the science spent in a flight does not exist, so no conflict.

## Verification

Unit: parse the whole tree (denominators, zero orphans, every part's `TechRequired` names an existing node: count the exceptions, e.g. parts with none), unlock rules (parent needed, not enough science, `anyToUnlock`), availability per mode, launch validation. Harness: new science game; start craft with no locked parts launches; add a locked part in the editor (rejected); give science via cheat, unlock the node, the part is accepted. Screenshot both window sizes of the tree.

## Risks

The tree layout is large; draw only what is on screen. The `TechRequired` values for modded or unavailable expansion parts do not exist in this install (counted in the part census). Part counts per node matter: report any node with no parts.

## Owner observations needed

Starting nodes per mode; entry-cost flow in career (is a node's part purchase separate); R&D level effect on node costs, if any.
