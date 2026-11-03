# 1433 task

1. `GizmoLocalAxes` on the draft; `MoveAxis`/`RingAxis` overloads and `Begin(..., local)` in `EditorGizmoRules.cs`.
2. `EditorGizmo` follow and begin use the setting; `editor.toggle_gizmo_axes` (F) in `InputActionCatalog`, key handler in `VesselEditor`, "Axes" button in `SymmetryBar`.
3. Unit tests; harness gizmo steps (`editor-gizmo-axes-local.png`, `-absolute.png`).
4. Quick tier, targeted tests, `-sym638 nudge`, symmetry checks, `godot/` build with 0 warnings.
