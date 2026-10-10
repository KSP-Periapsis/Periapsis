# 139-remove-move-traces.md — The editor's per-click move traces are removed

**Status:** DONE (2026-10-10). Cleanup.
**Branch:** `139-remove-move-traces`

The known-bugs entry for the pod-top chute kept the per-click `[Periapsis.Move]` traces in `PlacementController` "until
this is diagnosed". Plan 134 diagnosed and fixed it, so the 12 per-click `Debug.Log` traces and their helper
`UiHitNames` are removed. The one `LogWarning` (gizmo missing) stays.

Live: the editor builds the test craft and `EditorDiagnoseAttach` reads as before, with no console errors.
