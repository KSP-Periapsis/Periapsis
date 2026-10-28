# 710 Node click menu, and the pinned plan for approaches and landings

**Fixes:** backlog stub `node-click-menu` (deleted; owner request 2026-10-27) and the leftover named in plan 705's Outcome (the closest-approach and landing predictions moved during a burn).

## Problem
1. A click on a manoeuvre node's dot only selected it; the menu (Delete, Execute) came from a right click. The owner asked for a click menu with Warp to node, Edit node and Delete node.
2. Plan 705 pinned the planned path of the first node while it is burned, but `MapTargetApproaches` (`DemoFreePlaySession.Target.cs`) and the landing aids (`Landing.cs`) still folded the plan from the live vessel.

## Measurements
`PlannedPathDuringBurn705Tests` burns a node 150 s ahead from a 100 km orbit and reads the prediction every 5th step (761 readings):
| Reading | Before | After |
|---|---|---|
| Planned landing time (retrograde 820 m/s node) | 351.8 to 362.2 s (10.4 s drift) | 362.2 to 362.3 s |
| Planned closest approach to the moon (prograde 820 m/s node) | 10 491 594 to 10 547 943 m (56 km) | 10 547 098 to 10 547 943 m (0.8 km, 0.008 %) |

## Change
1. `DemoFreePlaySession.Target.cs` and `Landing.cs` pass `PinnedBurnPlannedState` to `GetChainedStates`, so both follow the same fixed post-burn state as the map's planned path.
2. `NodeContextMenu` has Warp to node, Edit node, Delete node and Execute (Execute stays from plan 270). `ManoeuvreEditor` raises `ContextMenuRequested` on the release of a left click on a dot as well as on a right click (a drag still retimes).
3. Warp to node: `DemoFreePlaySession.ManoeuvreBurnStartUt(node)` (the burn start the node stop of `ClampWarpRate` already used, now one helper) is the warp target, so the warp ends `WarpStopLeadSeconds` (5 s) before the burn starts (node time less half the burn estimate), as the original's warp to manoeuvre leaves time to turn the craft. Disabled when the burn starts within that lead. Edit node raises `MapView.NodePlaced` (the host opens the manoeuvre panel with the node selected).

## Tests
`PlannedPathDuringBurn705Tests` (landing within 2 s, approach within 0.1 %); `-harness map` with `PERIAPSIS_MAP_PHASE=nodemenu` (`MapCheck.NodeMenu.cs`): left click on the dot opens the menu, Edit node asks for the panel, Warp to node ends 4.98 s before the burn start after running above 1x, Delete node removes the node; `node-menu.png`. `-harness manoeuvre` still passes.
