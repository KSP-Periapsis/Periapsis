# 1433-local-move-gizmo.md — move and rotate handles follow the part, with a local/absolute toggle

**Status:** DONE (2026-11-03).
**Branch:** `1433-local-move-gizmo`
**Fixes:** owner request 2026-11-03: the move handles should be oriented with the part.

## Problem
The Move gizmo's arrows were pinned to the assembly's axes whatever the part's turn; the Rotate rings already used the part's own axes. The original has a local/absolute toggle (F) for its gizmos.

## Solution
- `EditorAssemblyDraft.GizmoLocalAxes` (default true, owner's choice) and `ToggleGizmoLocalAxes`.
- `EditorGizmoRules.MoveAxis(rotation, axis, local)` and `RingAxis(rotation, axis, local)`; `EditorGizmoDrag.Begin(..., local = true)` takes the drag line from them. Absolute keeps the old assembly axes (move X, Y, -Z; ring X, Y, Z). The delta still goes through `TryApplyLocalDelta`, so symmetry twins and flipped Radial twins (plans 638/653) follow exactly as before.
- Input action `editor.toggle_gizmo_axes` (F, remappable, editor context); an "Axes: Local/Absolute" button with the hotkey in the symmetry bar is the indicator.
- `EditorGizmo` orients arrows and rings with the draft's setting.

## Tests
`EditorGizmoRulesTests` (axes of a turned part, local drag along a turned and a half-turned twin, absolute unchanged); `InputActionCatalogTests` count 98. Harness `-harness editor-gizmo` (axes-local/absolute pictures and drags on a turned sibling), plus `-sym638 nudge` and the symmetry checks.
