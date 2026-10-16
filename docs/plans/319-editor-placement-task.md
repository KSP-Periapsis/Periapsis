# 319 task — editor attach-node markers, ghosts, radial decouplers

Read `docs/plans/319-editor-placement.md`, `AGENTS.md` (temp roots, targeted runs while working, full tests and regression once at the end), plans 274, 275, 299, 303, 309 Outcomes. Branch `319-editor-placement`. Unity is frozen: no `unity/` edits.

## Blocks

1. Remove plan 275's no-collision-mesh rule (`HasMeshCollider`, `forMount`); the nearest drawn hit wins.
2. `EditorScene.IsGhost`, ghost-free hit test.
3. Node markers: `NodeMarker`, `SetNodeMarkers`, `ShowNodeMarkers`.
4. Harness: `editor` booster step expects the decoupler; new `editor-nodes`.
5. Finish: `dotnet test Periapsis.sln` (two `Passed!` lines, `PERIAPSIS_KSP_INSTALL` set), `editor`, `editor-staging`, `editor-gizmo` (1600x900), `editor-plane`, `hub`.

## Report

Filled in the final report of the session.
