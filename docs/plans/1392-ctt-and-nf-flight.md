# Plan 1392: Community Tech Tree check and Near Future flight check

**Branch:** `1392-ctt-and-nf-flight`
**Builds on:** plan 1387 (census, item 1 of `backlog/mod-support-queue.md`, open item F0), plan 1388 (F0 catalogue half), plan 625 (patched tech tree).

## Problem

1. Plan 1387 queued a check of the Community Tech Tree (data only: ModuleManager patches of the stock `TechTree` plus 210 part patches gated on it). Nothing was run.
2. Plan 1388 cycled all 391 Near Future parts through the editor but never flew one: the 281 parts that declare stock modules only were not spawned and burned.
3. Plan 1388 reported 52 B9-switched Launch Vehicles parts where the plan 1387 census said 49.

## Method and numbers

Modded copy: stock plus Near Future (all packs), B9PartSwitch, CommunityResourcePack, DeployableEngines, DynamicBatteryStorage, SystemHeat, WildBlue and
**CommunityTechTree** (CKAN; the mod's `Tree/CommunityTechTree.cfg` patches the stock tree with `@TechTree { @RDNode:HAS[#id[...]] ... }`, adds `RDNode`s and moves nodes; CC-BY-NC-SA, never shipped).
Public source of the mod's behaviour: its GitHub repository and wiki (https://github.com/ChrisAdderley/CommunityTechTree, https://github.com/ChrisAdderley/CommunityTechTree/wiki). `ModTechTreeTests` (new).

### A. Community Tech Tree: no code gap found

| Check | Stock | With CTT |
|---|---|---|
| `TechTreeCatalogue.FromDatabase` nodes | 63 | **145** (82 added) |
| Parent links | 81 | **177** (one stock node, `commandModules`, gains a parent through the patch) |
| Roots | `start` | `start` |
| Reader problems, unread keys | 0, 0 | **0, 0** |
| Patch statements (606), executed / gate closed | | 299 / 307 (the CTT-gated statements, about 214 by a text count over the pack folders, all have their gate open now) |
| Parts, `TechRequired` resolved / `Unresearcheable` / no node named | | **896** / 2 / 9 (flag and 8 `kerbalEVA*` bodies; they have no `TechRequired` in the stock either) |
| Parts whose `TechRequired` names a node unresolved | | **0 of 907** |
| Parts that sit on a node CTT adds | | 159 (8 folders) |

The existing machinery already covers how a mod replaces or extends a tree: the database applies the mod's patches to the stock `TechTree` node before `TechTreeCatalogue.FromDatabase` reads the
`RDNode`s (plan 625). No special case for the mod was added or needed.

R&D screen (`-harness tech` against the copy, 1600x900): `RESEARCH AND DEVELOPMENT`, "1 of 144 technologies researched" (the 145 nodes less one hidden empty node), a tree about twice the stock width
with the new columns. The picture is `tech-tree-fit.png` of that run. The harness's own count assertions (the stock 63/61/79) fail on the modded copy by design; they are stock counts.

### B. Near Future parts in flight (`ModNearFutureFlightTests`, new)

Crafts are built as stacks with `EditorAssemblyDraft.Attach` on the parts' own nodes, written as `.craft`, spawned on the pad (`SpawnOnPad`), run 1 s idle then at full throttle with a stage press.
Expected values come from the part configs after patching, not from the sim: thrust `maxThrust * IspAtm / IspVac` (the original's rule), full-throttle flow `maxThrust / (IspVac g0)`, wet mass from part masses plus resource amounts times densities.

| Craft | Wet mass (expected / sim) | Thrust (expected / sim) | Flow (expected / sim) | Result |
|---|---|---|---|---|
| `mk1pod_v2` + `nflv-fueltank-5-4` (B9 tank) + `nflv-engine-rs84-1` | 46,300 / 46,340 kg | 1,235 / 1,240 kN | 419.9 / 419.9 kg/s | climbs 308 m in 6 s |
| `mk1pod_v2` + `nfex-fueltank-stack-medium-1` + `nflv-engine-m1d-1` | 2,585 / 2,625 kg | 91.3 / 91.3 kN | 33.18 / 33.18 kg/s | climbs 457 m in 6 s |
| `nfex-probe-chfr-1` + `battery-125` + `xenon-125-1` + `ionXenon-0625-3` | 3,970 kg | air throttles an ion engine (3.85 kN x 192 / 19,200 = 38 N at 1 atm; sim 79 N at the pad's 0.98 atm, smooth Isp curve) | 0.0204 / 0.0204 kg/s | charge used 4,000 units = 1,956 x xenon units burnt (config ratio) within 10 % |

Not flown: a solar panel's deployed output (needs the deploy action in a sunlit session); the NF engines with unsupported modules (`ModuleAdvancedLookAtConstraint`, `ModuleB9DisableTransform`) are not in the "A" set.

### C. 52 against 49

Plan 1388's harness counted a part as B9 when any module name starts with `ModuleB9` (52 of 78 Launch Vehicles parts); the plan 1387 census counted `ModuleB9PartSwitch` (49). The three extra parts are
`nflv-rcs-integrated-3x-1`, `nflv-rcs-integrated-4x-1` and `nflv-rcs-integrated-4x-2`, which carry `ModuleB9DisableTransform` and no part switch. Both numbers are right for their method; no B9 code was
changed (plan 1390 owns it). Pinned by `The_two_B9_counts_of_Launch_Vehicles_differ_by_the_parts_with_only_another_B9_module`.

## Outcome

No source change under `sim/`, `data/` or `godot/`. New tests `ModTechTreeTests` (1) and `ModNearFutureFlightTests` (4 cases, install tier, modded copy only; they return early elsewhere). Plan 1387's follow-up table and
`backlog/mod-support-queue.md` updated (item 1 removed).
