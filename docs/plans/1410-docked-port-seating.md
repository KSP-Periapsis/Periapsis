# 1410: Docked ports sit face to face at their docking nodes

**Status:** done. **Branch:** `1410-docked-port-seating`.

## Problem

Owner (2026-11-02): "when docking, the docking ports seem to overlap a tad much."

## Diagnosis

`DockingMagnet.MergeTargetIntoHost` snapped the two halves so the two port **part origins** coincided (a port's position was `part.LocalPose.Position`, its axis always the part's +Y). A port's docking node is not at its origin: the stock Clamp-O-Tron's `node_stack_top` is 0.283 m up, the Jr 0.147 m, the Sr 0.29 m. Two docked ports therefore overlapped by twice that (0.57 m for the Clamp-O-Tron pair).

A second flaw behind the same assumption: the inline port (`dockingPortLateral`) and the Mk2 port face **sideways** in the part frame (their `dockingNode` transform's forward is the part's -Z, the stack nodes along Y are for stacking only), and the shielded port (`dockingPort1`) has no stack node at the port at all. All were treated as +Y ports at the origin.

## Fix

- `DockingNodeData` (data): the node of every `ModuleDockingNode` part in the part's own frame (position, unit axis). From the stack node the module's `referenceAttachNode` names when it has one (`top` on the Clamp-O-Tron, Jr and Sr); else from the model transform `nodeTransformName` (default `dockingNode`): its position through the chain of TRS transforms from the model root and its forward (local +Z) through the chain of rotations. `[P]`: the transform rule is Unity's, validated against the three config nodes (1.5, 7.6 and 1.2 mm apart).
- `DockingMagnet.PortsOn(parts, nodeOf)` puts each port at its node, axis along the node's axis, both carried through the part's flip (plan 638) and pose. `MergeTargetIntoHost` takes the same `nodeOf`, so the snap joins node to node; `World.DockNodeOf` carries it (set by the session from the catalogue and install; null = old origin/+Y behaviour, which the synthetic-catalogue tests keep). The session's magnet, proximity, target-port and `PortFacingAttitude` reads use it too, so the magnet pulls node to node and a port target aims at the node.
- The `docking` harness scenario also takes a close shot after the dock.

## Numbers (install-backed `DockingPortSeatingTests.DockedStockPortPairs_SitNodeToNode`, 36 port pairs)

Distance between the two docking nodes after the dock: 294 to 1250 mm before (the pair's mismatch), **0.000 mm** after, every pair.

Drawn mesh overlap along the port axis (plain axial ports: Clamp-O-Tron, Jr, Sr; mesh reach = support point of the model along the node axis):

| pair | before | after |
|---|---|---|
| Clamp-O-Tron + Clamp-O-Tron | 567.4 mm | 1.6 mm |
| Jr + Jr | 298.2 mm | 3.4 mm |
| Sr + Sr | 583.8 mm | 3.8 mm |
| Jr + Sr | 441.0 mm | 3.6 mm |
| worst of the 9 plain pairs | 583.8 mm | 3.8 mm |

The remaining 1.6 to 3.8 mm is the model's lip standing past the node. The shielded port's closed petals reach 0.2 m past its node (they fold away to dock); the inline and Mk2 ports sit in a body that reaches past their node plane, so a whole-model reach says nothing about their mating face: only their node gap (0) is asserted.

## Undock

Unchanged: the plan 1407 hold (`_undockHoldIndices`) measures the best port pair, now node to node, so it still holds until the halves are out of the magnet's range; the 1380 push is along the port axis the node gives (the same +Y for the axial ports; sideways for the inline and Mk2 ports, as their node faces). `-harness docking` passes every step including `undocked` (2 vessels, 5.08 m apart).

## Tests

`DockingPortSeatingTests` (renamed from `UndockStockPorts1407Tests`): undock impulse of every stock port; every stock port has a node and config and model agree where both exist; the 36-pair seating measurement above.
