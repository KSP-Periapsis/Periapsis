# 593-surface-attach-colliders.md — a part mounted on a tank's domed end lies flat on the collider

**Status:** DONE (2026-10-24). Godot head, vessel editor.
**Branch:** `593-surface-attach-colliders`
**Fixes:** owner report 2026-10-24: "Tanks have a domed top, but when placing parts on it, it should act flat; having them follow the dome is just annoying."

## Problem and cause

The editor's surface mount ray-cast the drawn triangles (plans 274, 541), so a part on a tank's rounded end cap took the dome's slope. The original attaches against the part's collision meshes (`.mu` tag-25 meshes, or a renderer-less mesh on an object with a mesh collider), and a tank's is a plain cylinder with flat ends. The editor's part models dropped every collision mesh when built.

## Solution

- `ModelBuilder.BuildColliders` (set only by `EditorPartModels`): each collision mesh stays as a hidden `MeshInstance3D` (meta `mu_collider`) at its object's place. Hidden, so `MeshBoundsLocal`, `EditorPartModels.Meshes`, picking, outlines and the craft bounds never see it; flight does not build them.
- `EditorPartModels.Colliders(holder)` lists them; `MeshRayCast` treats one as there when the object it hangs from is shown.
- `EditorPlacementController.EvaluateSurface`: the part under the cursor is still found on the drawn mesh (picking, hover unchanged). Its hit point and normal, and the rule's two probes (`EditorSurfaceAttach.Resolve`), then come from the part's collision mesh when it has one and the collider hit **stands for** the drawn one: at or beyond it along the ray (a collider in front is an invisible wall, plan 541, or a closed hull over an open bay, plans 549/557), within 0.12 m of it, and facing within about 53 degrees of it. Otherwise the drawn hit stays.
- Why the two limits: the structural wing's collider is a simplified hull 0.19 m inside the drawn tip and trailing edge with bevelled faces. Without them an elevon stood off the visible edge (plan 353's sweep failed: normal dot 0.49, elevon 69 % outside the wing). The tank's dome stands only 0.03 m over its flat end.
- Parts without a collision mesh, the bay inner walls (credited to the bay, drawn) and radial-first antennas (plan 528) are unchanged.

## Outcome

`-harness editor-fixes` (new `EditorCheck.Collider.cs`), `fuelTank` as root, a `sensorThermometer` in hand, install `<install>`:

| | before (drawn dome) | after (collider) |
|---|---|---|
| mount normal dot the tank axis, 0.3 m off the axis on the top end | 0.9923 | 1.0000 |
| mount height along the axis | 0.978 | 0.9816 (the collider's end, 0.9816) |
| side hit, normal dot the axis | | -2e-16 (radial) |

The drawn dome tops out at 1.009, 0.028 m over the collider end. The wing face sweep, the elevon and `editor-nodes` (bay inner nodes, plans 549/557) and `editor-attach` pass as before; the remaining `editor-fixes` failures (symmetry height and children, plan 585's) are identical on `origin/main`. Screenshot: `<scratchpad>/o593h/editor-collider-593-top.png`.

## File changes

| File | Change |
|---|---|
| `godot/Scripts/ModelBuilder.cs` | `BuildColliders`, hidden collision-mesh nodes |
| `godot/Scripts/MeshRayCast.cs` | a collider node counts as shown when its object is |
| `godot/Scripts/Editor/EditorPartModels.cs` | builds with colliders, `Colliders` |
| `godot/Scripts/Editor/EditorPlacementController.cs` | surface hit and probes on the collider |
| `godot/Scripts/Editor/EditorCheck.Collider.cs` (new), `EditorCheck.Fixes.cs` | the checks above |
