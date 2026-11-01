# 1001 Mirror symmetry fills a multi-node part's free nodes

**Fixes:** known-bugs "Editor: mirror/radial copies do not fill the other free nodes of a multi-node part" (removed).

## Change

A stack mount on a single (ungrouped) parent with several mating nodes (an engine plate's bottoms) now puts the symmetry copies on the other free nodes, as the original does. `EditorSymmetryCopies.CollectStackNodes` (sim): the mating nodes are the parent's stack nodes that point the same way and take the same held-part node; for the k-th of the count the primary's node is turned 360 k / count degrees about the axis through the centre of those nodes, and the copy goes on the free mating node nearest the turned node (within a quarter of the ring's radius, else no copy). The copy's pose is the primary turned the same way and seated on that node (`StackGhostPose`). `EditorSymmetryCopy` carries the node pair; the hover (`EditorPlacementController.Hover`) and `CommitSymmetryCopies` use it when the pose-based rule gave no copies and the mount is a stack one. No matching free nodes: no copies, as before (pose-based copies for grouped parents and surface mounts are untouched).

## Check

`editor-fixes` (also `-mounts-only 1`), `AddMirrorPlateNodes1001`: quad coupler plate, `liquidEngine` on bottom node 1: Mirror 2x gives 2 engines on 2 distinct bottom nodes (nearest pair 1.77 m), 4x gives 4 on 4 (nearest 1.25 m); a tank under a plain tank with Mirror 2x gives no copy (2 parts). Full `editor-fixes`, `-reflection sph`, `-geartwin sph` and the quick test tier pass.
