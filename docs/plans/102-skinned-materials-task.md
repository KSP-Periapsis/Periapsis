# 102 task — skinned meshes use their own material

Read `docs/plans/102-skinned-materials.md` (measurement and decision), `AGENTS.md`, `docs/02-mu-model-container.md`
§8.12 and §8.8.1, and `docs/04-specification-standard.md` (how a correction is recorded: in place, with why the
earlier reading failed).

Read: `data/Model/MuMeshExtractor.cs` (`case 9`, `TryReadSkinnedMesh`, `TryReadMeshPayload`, how tag 8's indices reach
`ObjectNode.MaterialIndices`), `data/Model/ModelExtract.cs` (`MeshData.MaterialIndices`, `IsSkinned`),
`unity/Assets/Periapsis/Scripts/PartLoader.cs` (`SelectRendererMaterials`, `BuildObjectHierarchy`),
`tests/Periapsis.Data.Tests/RendererPresence101Tests.cs` (corpus-walk style).

## Block 1 — data

- `TryReadSkinnedMesh`: read `uint32 count`, then `count` × `uint32` material indices, then the 24-byte bounds and the
  rest as today. Pass the indices into the skinned `MeshData` (`MaterialIndices`). Guard: a count above, say, 64 is a
  parse error, not a loop.
- Test `SkinnedMaterials102Tests.cs` (corpus-guarded): for every tag-9 mesh, `MaterialIndices` has exactly one entry
  below the file's material count; print the per-object list (file, object, index, material name) and the
  distribution (29 objects: index 0 ×19, 1 ×9, 2 ×1; the plan first said 21/7/1, a hand miscount). Existing corpus tests must still pass unchanged.

## Block 2 — loader + docs

- `PartLoader`: when the node has no tag-8 indices and its visual mesh is skinned with `MaterialIndices`, select from
  those; keep the whole-array fallback only when neither exists, and log it once per part name.
- docs/02 §8.12: replace "`uint32 × 2` — 1, 1 throughout" with the count + indices layout [P], the 29-object
  distribution and the table's pairings in brief, and a line saying why the earlier reading failed (both words happened
  to be 1 in the chunks first examined). Keep §8.12's other content.
- Offline compile check (scratch csproj
  `<scratchpad>\unitycheck\unitycheck.csproj`,
  after `powershell -File unity/sync-plugins.ps1`).

`dotnet test Periapsis.sln` green. Do not commit; do not open the Unity Editor. Report changes, test counts, the
printed distribution and the compile result.

## Acceptance

- [x] Tag-9 indices read; 29 of 29 in range; existing corpus parse unchanged
- [x] Loader uses them; offline compile 0 errors
- [x] docs/02 §8.12 corrected in place
- [x] Live: clamp hose has one material (reviewer)
