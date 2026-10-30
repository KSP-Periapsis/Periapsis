# 754 task: editor placement batch

Read `docs/plans/754-editor-placement-batch.md` first. Five bugs, one branch.

1. `sim/Craft/EditorSurfaceAttach.cs` (`Resolve`: free round-hull normal squared to radial), `sim/Craft/EditorPlacement.cs` (`FindStackCandidate`: optional node-visibility function).
2. `data/Parts/PartInitRotation.cs` (new), `data/Parts/AttachmentNode.cs` (`ParseAll`: surface node direction for a part with an `initRotation`).
3. `godot/Scripts/Editor/EditorPlacementController.cs` (`NodeVisible`, `SurfaceNearerThanNode`, `FreeHoverPosition` on the camera-facing plane through the root, the widened collider rule, marker counts for the harness), `godot/Scripts/Editor/EditorPartModels.cs` (`IsTank`: ore, the jettison valve).
4. Harness: `godot/Scripts/Editor/EditorCheck.Placement754.cs` (new) with the `-p754` arguments, hooked from `EditorCheck.cs` and `EditorCheck.Fixes.cs`.
5. Tests: `FreeNormal754Tests` (Sim), `PartInitRotation754Tests` (Data).
6. Docs: `godot/README.md` (editor plane sentence, harness note), `docs/00-project-plan.md` item 139, delete the five entries from `docs/plans/known-bugs.md`.
7. Acceptance: `dotnet build godot/Periapsis.Godot.csproj` 0 warnings; `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set prints two `Passed!` lines; `-harness editor-fixes -p754 nodes|plane|leg` no failures, `free` and `ends` no failures on the listed tanks (see the plan's Outcome for the one known miss); the unchanged `editor-fixes` run has the failures `origin/main` has.
