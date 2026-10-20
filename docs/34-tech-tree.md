# 34 - The tech tree and part availability

Derived from the bytes of the install's `GameData/Squad/Resources/TechTree.cfg` and the part files (`GameData/**/*.cfg`), read through `data/Science/TechTreeCatalogue.cs` and `PartDefinition`. Plan 407 (career step 07). Confidence labels as in `04-specification-standard.md`: `[C]` is a measured fact of the install, `[P]` a reading the data supports but play has not confirmed, `[OBS]` something only an owner observation can settle (none is typed from memory here; each is listed in section 8 and a value in `ScienceTuning`-style tables would carry a `Source` column).

Counts are over this install, with their denominators; the test `TechTree407Tests` asserts them.

## 1. The file

`TechTree.cfg` is one `TechTree` node holding `RDNode` blocks. **63 nodes, 81 `Parent` links, one root** (`start`, cost 0), no unknown keys (0 of 63 nodes) and no link naming a missing node `[C]`.

A node's keys, every one read: `id` (unique, 63 of 63), `title` and `description` (localisation keys, resolved through the dictionary: 63 of 63 resolve), `cost`, `hideEmpty` (True on exactly two nodes, `nanolathing` and `experimentalMotors`, which are also the only two that unlock no part: section 3), `nodeName` (the original's scene-object name, `node<tier>_<id>` on 61 of 63; `scienceTech` is `node6_advScience` and `advMetalworks` is `node6_advMetalWorks`), `anyToUnlock`, `icon`, `pos` (`x,y,z`; z is 0 on all) and `scale` (0.6 on all). A `Parent` block holds `parentID`, `lineFrom` and `lineTo`; the last two are `RIGHT` and `LEFT` on all 81 links `[C]`.

| Measure | Value |
|---|---|
| Nodes / links | 63 / 81 |
| Roots | 1 (`start`) |
| Distinct costs | 0, 5, 15, 18, 20, 45, 90, 160, 300, 550, 1000 |
| Sum of all costs | 18,468 science |
| `anyToUnlock = True` | 39 of 63 |
| Nodes with more than one parent | 19 (17 with `anyToUnlock`, 2 without) |
| Longest chain from the root | 8 steps |
| Leaves (no node hangs from them) | 17 |
| Every node reachable from the root | 63 of 63 |

**Positions.** x runs from -2568 to -952 and y from 711.1 to 1635 in the file's units; the tree is wide (about 1,600 units) and runs left to right, the root at the far left. Two nodes in the same column are at least 51 units apart vertically and two nodes in the same row at least 162 apart horizontally, which fixes how large a tile can be drawn (plan 407 draws 140 by 46 units) `[C]`. The sign of y is not stated by the file: plan 407 draws larger y higher up `[H]` (the layout reads naturally that way: the root at the left, branches spreading up and down); an owner screenshot of the original's screen would settle it.

**Icons.** 62 distinct `icon` names (`RDicon_<name>`) over the 63 nodes. Every icon of a node the screen shows is found by name among the install's texture objects through the texture catalogue (61 found for the 61 nodes shown, 0 missing, measured by the `tech` scenario); nine `RDicon_*` files also exist as loose PNGs under `PartList/SimpleIcons` and are not read. One name keeps the data's own typo (`RDicon_emgineering101`) and the texture has the same spelling `[C]`.

## 2. What unlocks a node `[P]`

The key `anyToUnlock` is read as "one researched parent is enough" when True and "every parent is needed" when False. For a node with one parent the two are the same (43 of 63 nodes; the root has none); they differ for the 19 with several (17 any, 2 all). The step doc and the file's own naming agree, and no stated value contradicts it, but the original's behaviour is `[OBS]` until an owner records one multi-parent node (section 8).

A node can be bought when its parents satisfy that rule and the science balance holds its `cost`; buying spends exactly the cost (`TechRules`, plan 407). A root has no parents to wait for and costs 0, so it is researched from the start.

## 3. Part availability

Every part file's `TechRequired` (516 distinct part names read from `GameData`, the three trees `Squad/Parts`, `Squad/zDeprecated` and `SquadExpansion`; 483 of them are listed in the editor):

| `TechRequired` | Parts | Reading |
|---|---|---|
| a node id of the tree | 505 | the node that unlocks the part; **every id resolves** (0 unknown) `[C]` |
| `Unresearcheable` (the data's spelling) | 2 (the two space-rock bodies, `PotatoRoid` and `PotatoComet`) | no node unlocks it: never available in a science or career game `[P]` |
| absent | 9 (`flag` and the eight `kerbalEVA...` figures) | always available `[P]` |

Parts per node (505 over 61 nodes): the root holds 11, the largest are `advConstruction` 27, `composites` 25 and `advAerodynamics` 21; **two nodes unlock no part**, `nanolathing` (550 science) and `experimentalMotors` (1000), and the file marks exactly those two `hideEmpty = True` `[C]`. Read as the key says `[P]`, a node that is `hideEmpty` and has no part is not shown: plan 407's screen shows 61 nodes and 79 links and refuses to research the two (both are leaves, so nothing hangs from them). Every part that has a node also states an `entryCost` (505 of 505), the funds a career game charges once to use it `[C data]`.

Rules (`PartAvailability`, career README rule 7: a filter, not a fork):

- Sandbox: every part is available, the tree is hidden.
- Science: a part is available when its node is researched.
- Career: the same, and a part whose entry cost is unpaid is not (hook `PartAvailability.EntryGate`, empty until funds exist, step 02). The purchase itself is not built yet; the tree screen shows each part's entry cost beside its funds cost.
- A variant is the part: availability is asked of the base part's name.

A new science game has 22 of the 483 listed parts available (the root's parts plus those that state no node) `[C]`; with every node researched 481 are (the two `Unresearcheable` parts stay out).

## 4. Starting nodes `[P]`

A new game starts with the roots whose cost is 0: `start`. Whether the original grants more in some difficulty presets is `[OBS]`.

## 5. Launching

A craft that names a part that is not available does not launch: the editor's Launch and the hub's craft picker both refuse, naming each locked part once with the node that unlocks it. A craft loaded into the editor with locked parts is flagged on load. A craft file names parts as `<name>_<instance>` with dots for underscores; the shared `CraftDocument.GetPartName` normalises them (and maps the one retired part the data names, plan 207).

## 6. Save format

`PERIAPSIS_TECH` node: `version = 1`, one `node = <id>` per researched node and one `part = <name>` per part whose entry cost is paid (career; empty). It lives in `tech.cfg` beside `science.cfg` in the game's folder (read at flight start, written at every change) and at file scope in a save point, kept current by the session (a quickload puts the points and the research back together). A game with no `tech.cfg` begins with the start nodes; a damaged file does too. Revert does not un-research (the tree is bought outside a flight); the science spent after a launch is taken out of the launch mark too (`ScienceLedger.TrySpend`), so a revert never refunds it.

## 7. Cheats

The debug window (Alt+F12) has, in a science or career game, "Add 100 science" and "Unlock all technologies" (`DemoFreePlaySession.AddSciencePoints`, `UnlockAllTech`). They are the harness's setup as well.

## 8. Owner observations still needed `[OBS]`

1. Whether `anyToUnlock` means any one parent (True) or all (False) in the original; one node with two parents and each setting would settle it.
2. Starting nodes per mode and difficulty (`start` only here).
3. Whether the original hides parts in nodes not yet researched or shows them greyed (plan 407 hides them by default and offers a "Show locked parts" toggle that greys them with a lock; the step doc's wording was greyed with a lock plus an "available only" filter).
4. The entry-cost flow in career (a separate purchase per part after the node is researched).
5. The effect of the research building's level on which nodes can be bought.
6. Whether the two `Unresearcheable` bodies are ever offered (assumed not).
