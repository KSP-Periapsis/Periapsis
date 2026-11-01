# 921 A stack neighbour does not hide a part's attach nodes

**Fixes:** known-bugs "Editor: a part blocks its own attach nodes" (replaced by the open mirror-fill entry).

## Problem

Owner, 2026-10-31 and 2026-11-01: with one engine on an engine plate's bottom node, the engine's mesh hid the plate's other bottom nodes (they are close together) from the view-ray test of plan 754 (`EditorPlacementController.NodeVisible`), and a tank above a stack separator hid the separator's node. A node should be blocked by a part on that node, not by a neighbour's mesh.

## Change

`NodeVisible` leaves out of the blocking meshes the parts joined to the node's owner by a stack node (its parent and its children whose join is not a surface mount). A part lying on the owner's side (surface mount) still hides what is behind it (plan 754's `-p754 nodes` checks pass). A part one step further away still hides a node: this is the owner's "one part away" idea read the other way, the nodes of the part beyond a neighbour were not made visible through two parts; only the contact neighbour is transparent. Offering the node of the part on the far side of a separator is already the case when that node is free, and it is occupied (by the separator) otherwise.

## Check

`editor-fixes` (also `-mounts-only 1`): `AddNodePlate921` (a quad coupler plate with one engine on bottom node 1, an engine in hand): 5 free nodes, 5 marked; `AddNodeNeighbour921` (tank with a small tank under it): 2 free, 2 marked. `-p754 nodes` and the full `editor-fixes` pass. Not shown: the raw view ray did not reach another node through the engine in the harness camera (it cannot go below the floor, and from the side the ray grazes the engine's top face), so these counts guard against a regression but did not fail before the change; the case needs the owner's confirmation in the game.

## Not done

Mirror/radial copies filling the plate's other nodes: left as a known-bugs entry.
