# 319-editor-placement.md — Godot editor: attach-node markers while holding, no snapping to ghosts, radial decouplers snappable

**Status:** DONE (2026-10-16). Godot head only (Unity frozen, ADR-017). **Branch:** `319-editor-placement`

## Goal

While a part is held in the Godot VAB/SPH, every free attach node of the placed parts and the held part's own nodes show as markers (compatible ones highlighted); the held part and its symmetry copies are never snap targets; and a radial decoupler is a valid snap target like any other part.

## Problem (owner reports)

1. With a part held and one already placed no attach nodes were visible; the single marker only appeared after the part snapped.
2. Parts snapped to "ghosted" parts (the held part's symmetry copies, the preview ghosts).
3. A part held over a radial decoupler snapped to the tank below it. Plan 275 had added a rule (copied from a Unity bug the owner has since fixed) that a part with no collision mesh loses a surface hit to any part that has one.

## Solution

- **Markers (`EditorScene.SetNodeMarkers`, `EditorPlacementController.ShowNodeMarkers`).** Every frame of a hover: a sphere per free stack node of every placed part (`draft.IsNodeOccupied`), and per node of the held part at the ghost's pose. Compatibility is the shared rule: a placed node is green when `EditorPlacement.EvaluateStackMate(held, parent, node)` is legal, dim (`UiTheme.TextDim`) otherwise; a held node is green when it is the mating node of some legal free node (for `node_attach`: when `EditorSurfaceAttach.EvaluateMount` lets it lie on some placed part), the accent otherwise. Unshaded, drawn in the alpha pass at priority 20 with no depth test (the ghost is see-through and sorts after opaque, so an opaque-pass marker was covered by it), scaled by the camera's distance (0.65 % of it, 1.35x for compatible ones) so the radius is 6 to 9 px at 1600x900 at any zoom. Hidden by `Clear()` when nothing is held.
- **No snapping to ghosts.** Ghosts live under the scene's `Ghosts` root and were never in the placed holders, so the stack search (draft entries) and the cursor ray (placed meshes) could not reach them; the rule is now explicit and tested: `EditorScene.IsGhost(node)`, the hit test casts only against placed meshes that are not ghost meshes, and the harness holds a part with two symmetry copies over 100 random cursor points and asserts the chosen parent is never a ghost. Parts the draft keeps but draws see-through because they are not connected to the root (`ParkedTransparency`) are real parts, not ghosts, and remain valid targets.
- **Radial decouplers snappable.** `SurfaceHitUnderCursor` takes the nearest drawn triangle of any placed part; `EditorPartModels.HasMeshCollider`, the `_boxOnly` set and the collision-mesh walk are deleted. The decoupler has no stack nodes (`attachRules = 0,1,0,1,0`: surface only), so its valid target is its surface (`node_attach`), which `EvaluateMount` accepts.

## Outcome

See the task doc for the report. Harness `editor-nodes` (new, `EditorCheck.Nodes.cs`): markers within 2 px of the projected node positions, compatible flags equal to the independently evaluated rule, radius 6 to 9 px at camera distances 9 and 24, markers gone after Escape, 100 random hovers with ghosts never the parent and every surface mount on the nearest drawn part, a part dropped on the decoupler attaching to it. `editor`'s booster step now expects the decoupler as the parent.

## Open

- The `editor` build no longer matches the Unity baseline file's parents for the three boosters (they sit on their decouplers now, not the tank); the Unity head is frozen, so the `-compare` baseline is not regenerated.
