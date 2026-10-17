# 335-editor-ghosts.md - Godot editor: parked parts take no snap and show no nodes, clearer ghosts, skinned meshes drawn by their bones

**Status:** DONE (2026-10-17). Godot head (Unity frozen, ADR-017); shared rules in `sim/Craft` and `data/Model`. **Branch:** `335-editor-ghosts`

## Owner bugs and causes

1. **Ghost parts still snap.** "Ghost parts" are the parts the draft keeps but draws see-through because they are not connected to the root (`IsConnectedToRoot` false; `ParkedTransparency`). Plan 319 did not miss a path and 327 did not undo it: plan 319 wrote the opposite rule down ("real parts, not ghosts, and remain valid targets") and only excluded the held part's own ghosts. So every path still took a parked part as a parent: the stack search (`EditorPlacement.FindStackCandidate` walked every draft entry), the surface mount (the cursor ray cast against every placed mesh) and the commit (`EditorPlacement.Commit` attached to whatever parent the candidate named). Now a parked part is a parent on none of them: `FindStackCandidate` skips it; `SurfaceHitUnderCursor` casts only against connected parts (`PlacedMeshes(include)`); `Commit` drops a candidate whose parent is not connected and places the part free (a head that asks anyway gets a free placement, never an attachment).
2. **Node markers on ghosts.** `ShowNodeMarkers` skips parked parts (the same connected check); the held part's own nodes still show.
3. **Ghosts too faint.** `ParkedTransparency` 0.55 to 0.35 (65 % opaque; the held part's ghost already was), and both carry a light blue wash (`MaterialOverlay`, unshaded alpha 0.16, `EditorScene.GhostTint`) over their own lit materials, so they are lit like any part and read as ghosts by the tint.
4. **Claw cover beside the part.** `GrapplingArm.mu` (Advanced Grabbing Unit, both sizes) and `smallClaw.mu` draw their cover (`OuterSleeve1`, a tag-9 skinned mesh) as a plain mesh at its carrier object's transform. A skinned mesh is drawn by its bones: vertex = sum of weight x bone x bind pose x vertex, and the carrier's own transform plays no part. The carrier sits (0, -35.96, 35.87) off the bone-derived place (0.51 m after the 0.01 scale), which is the offset in the picture. `ModelBuilder` ignored the skin because the loader skipped the bone weights and bind poses.

## Fix

- `data/Model`: `MeshData.Skin` (`SkinData`: bone names, four (bone, weight) pairs per vertex, one 4x4 bind pose per bone) read from tag 9 (docs/02 section 8.12). Correction recorded there: the 32 bytes are four (int index, float weight) pairs, not four weights then four indices; the first reading gave bone indices that were float bit patterns.
- `godot/Scripts/SkinNodes.cs`: one node under the clone root holds the model's skinned meshes (bones found by object name once the tree exists) and re-skins a mesh on the frame any of its bones or its carrier moved, so a clip that drives the bones carries the mesh. The bind pose in the import frame is F.B.F^-1 (the same conjugation as the node transforms). A mesh with a bone missing keeps the plain pose. `PERIAPSIS_NO_SKIN=1` turns it off (diagnostic, for before/after pictures). `ModelBuilder` shares its vertex conversions with it.
- **Other parts, census of all 702 models** (a probe over the install; `SkinData335Tests` asserts the parse): 29 skinned meshes in 12 files. At the stored pose the bone-derived place equals the carrier's for the tail fin flags, heat shield, turbojet and the launch clamp hose (0 to 0.0008 m); it differs for the Advanced Grabbing Unit and Jr. (0.51 / 0.25 m), the relay dish's `Sphere001` (1.0 m), the seismic sensor's foils (0.8 m), `MiniDrill` (0.98 m) and the radial drill (1.6 m, and 91 m for its drill head, which is only right once its clip pose is applied). The catalogue pictures `editor-skin-*.png` of the six parts, before (`PERIAPSIS_NO_SKIN=1`) and after: before, the claws' covers beside them, the dish under a big yellow disc, the drills turned and apart, the sensor scattered; after, the claws closed, the dish a closed cylinder, the drills assembled, the sensor on its feet.

## Not done

- `FXModuleLookAtConstraint` (the claw's pistons and sleeves aiming at each other while it is armed) is implemented in neither head; the closed claw is right without it.
- Non-skinned animated parts were not re-measured: their rest pose against the clip is docs/21 section 5's census and plan 265's deploy rule.

## Outcome

Harness `editor-nodes` (extended): with a free tank in the build, a part held on its node picks no candidate, a radial part held over its hull picks no candidate, no marker sits on its nodes, the marker count equals the connected parts' free nodes plus the held part's, and the parked tank's instance transparency is 0.35. Unit tests: `EditorPlacementTests` (two new), `SkinData335Tests`. See the task doc.
