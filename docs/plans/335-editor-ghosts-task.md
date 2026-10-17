# 335 task - parked parts, ghost look, skinned meshes

Read `docs/plans/335-editor-ghosts.md`, `AGENTS.md`, plans 319, 325, 327, 330. Branch `335-editor-ghosts`. Godot head only.

## Blocks

1. `EditorPlacement.FindStackCandidate` skips unconnected entries; `Commit` drops an unconnected candidate; `EditorPlacementController` surface casts and node markers use connected parts only.
2. `EditorScene`: `ParkedTransparency` 0.35 and the `GhostTint` overlay.
3. `MeshData.Skin` and the tag-9 reader; `SkinNodes`; `ModelBuilder` hooks; docs/02 section 8.12 correction.
4. Tests: `EditorPlacementTests` (parked part not a candidate, commit places free), `SkinData335Tests`; harness `editor-nodes` sections 5 and 6.
5. Finish: `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set (two `Passed!` lines), `editor-nodes`.
