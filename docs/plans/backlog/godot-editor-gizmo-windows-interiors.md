# Godot vessel editor, part C: offset gizmo, part windows, interiors (stub, planned as 276)

**Goal.** Finish the Godot editor (plan 274 built placement, symmetry, save, load and launch) with the parts of the Unity editor that are about polish: the offset and rotate gizmo (`EditorOffsetGizmo`, the Move and Rotate tools), the editor part windows (`EditorPartWindow`: deploy state, thrust limit, resource fill, action buttons) and the building interiors (`EditorInteriorLoader`; the Godot editor draws a plain floor).

**Diagnosis so far.**
- The gizmo's rules (clamped local offset, `EditorAssemblyDraft.TryApplyLocalDelta` with `OffsetLimitMetres`, symmetry broadcast of a move) are in the draft; the handle picking and the drag are Unity-side and need a Godot view like `Ui/DeltaVHandle`.
- Editor part windows can build on `sim/Presentation/PartWindowModel` and the Godot `Ui/PartWindow` (plan 268); the editor rows (launch settings) are the missing model.
- Interiors: `EditorInteriorLoader` is 783 lines of scene loading from the install's prefab data; the Godot space centre already builds facility meshes (`FacilityTreeBuild`, plan 262), which is the place to start.
- Done when: a part moved with the gizmo in Godot stores the same offset the Unity gizmo stores for the same drag; a part window changes a launch setting that the launched craft honours; the building is drawn behind the craft.
