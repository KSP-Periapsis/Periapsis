# 1427: AN/DN and inclination for the orbit after a manoeuvre node

**Status:** done. **Owner request (2026-11-02):** with a target, show the relative AN/DN markers and the relative inclination between the post-node orbit and the target's orbit (live while the node is dragged); without a target, the post-node orbit's AN/DN against the equator with its inclination.

## Change
- `OrbitLines.AddPlannedApsides` now also calls `AddPlannedNodes`, which runs the existing `RelativeNodes.Compute` (plan 739) on the post-node elements (`_ghostStates[i + 1]`). The plane is the target's (`TargetPlaneNormal`, the lookup `AddRelativeNodes` already used, now shared) or, without a target, the equator (`OrbitLines.EquatorNormal`, the pole axis). The markers go in `OrbitLineSet.PlannedMarkers` (kinds `AscendingNode`/`DescendingNode`, `NodeIndex` = the node, label "AN 12°").
- Throttling is inherited: the planned chain is rebuilt on the existing ghost throttle (and the drag budget, plan 385), the markers are a cheap function of its elements.
- A coplanar orbit gives no nodes (`RelativeNodes.Compute` returns null). A node with no Δv adds none (it shares the apsis guard).
- Godot: `MapView` places planned AN/DN with the plan 739 colours and keys `an<node>`/`dn<node>` (`PlannedKey`).
- Tests: `MapPlannedApsides331Tests` (no target: equator nodes and 10° by hand; with a target: nodes on the target plane, label differs from the current orbit's).
- Harness: `PERIAPSIS_MAP_PHASE=markers739 -harness map -site orbit` adds a node and shoots both cases (`map-nodes1427-target.png`, `map-nodes1427-equator.png`, JSON `nodes1427Target`/`nodes1427Equator`).

## Outcome
Quick tier and targeted tests pass; Godot builds with 0 warnings.
