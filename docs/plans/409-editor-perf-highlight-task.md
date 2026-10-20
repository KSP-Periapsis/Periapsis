# 409 task: editor performance with a 600-part craft, translucent thin highlights, sky, and four small fixes

Read `docs/plans/409-editor-perf-highlight.md`, AGENTS.md and plans 391, 401, 353, 381, 393, 383. Branch `409-editor-perf`. Shared `sim/` and the Godot head (Unity frozen).

1. Harness `editor-perf` (`godot/Scripts/Editor/EditorCheck.Perf.cs`) and `ed.*` profiler scopes in the editor's `_Process` calls; measure before changing anything.
2. `sim/Craft/VersionedList.cs`, `EditorAssemblyDraft.Version`, `EditorDraftState` owner/version fast path; tests `EditorDraftVersion409Tests`.
3. Godot: action-groups panel only when visible and changed; hover outline keeps the cursor seen; `MeshRayCast.StateEpoch` and `EditorScene.RayEpoch`; rigid ghost (`SetGhostRigid`, `MoveRigidGhost`).
4. Outline shader translucent and 3 px; editor day sky; hub camera target static; New Game flag click check and hardening; difficulty list wheel step.
5. Run: `editor-perf` before and after, `editor-tools`, `editor-light`, `camera` (before and after the hub fix), `modes` at 1280x720 and 1920x1080; sim for all targets and godot; targeted tests, then full `dotnet test` once.
