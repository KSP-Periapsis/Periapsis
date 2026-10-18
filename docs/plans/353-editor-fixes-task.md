# 353 task - editor fixes

Read `docs/plans/353-editor-fixes.md`, `AGENTS.md`, plans 276, 303, 309, 317, 319, 327, 335, 346. Branch `353-editor-fixes`. Godot head and shared `sim/`, `data/` (Unity frozen).

## Blocks

1. `data/Parts/PartTextureMap` (read a part's `MODEL` texture lines, resolve through them); `TextureCache.Get(.., map)`, `ModelBuilder.Build(.., textureMap)`, `EditorPartModels` and `VesselNodes` pass it.
2. `sim/Presentation/PartPreviewRules` and `PartPreviewRenderer.HolderTransform`.
3. `EditorSurfaceAttach`: `IsOnRoundHull` in `Resolve`, `FlattenEdgeNormal`, `FlatAxisOf`, `FlushRoll`, `FlushEdgeRotation`, the node-relative mesh centre in `GhostPose`; `EditorPlacementController` passes the plate axes and flattens the edge normal.
4. `EditorPlacement.FindStackCandidate(.., project)` (screen distance, nearest over all parents); the controller's `ProjectToScreen`.
5. `EditorPlacementController.SurfaceHitUnderCursor(includeParked)` for the pick paths.
6. `EditorSymmetry` (`RadialOpposite` with `nodeDirLocal`, `ReflectedRotation`, `ReflectAcrossPair`), `EditorSymmetryCopies` (`CarryToSibling`, new parameters), `EditorPlacement.KeepsForwardWhenMirrored` and `SurfaceNodeDirection`.
7. `EditorScene.SetSelection`, `Version`, `OutlineName`; `VesselEditor.RefreshSelectionOutline`; `EditorPartModels.Meshes` skips outlines.
8. `sim/Craft/EditorCentreOfLift`; `EditorScene` CoL marker; `VesselEditor.ShowCentreOfLift` and `PhysicsConfig`; the CoL button; `Boot.Hub` passes the install's physics config.
9. Harness scenario `editor-fixes` (`EditorCheck.Fixes.cs`, registered in `BootFlow` and `EditorCheck`); `EditorCheck.Catalogue` names the parts that have no preview.
10. Tests: `EditorFixes353Tests` (Sim), `PartTextureMap353Tests` (Data).
11. Docs: the plan, this file, `godot/README.md`, `docs/03` section 3.3, `docs/00-project-plan.md`, `known-bugs.md`.

## Run

```
godot --path godot [--resolution 1600x900 for editor-gizmo] -- -install <install> -saves <tmp> -content-settings <tmp> -game-settings <tmp> -out <dir> -harness editor-fixes
```

Also run after the change: `editor`, `editor-nodes`, `editor-symmetry`, `editor-gizmo` (1600 x 900), `editor-catalogue` (known failures above), then `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set.
