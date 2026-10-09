# 101 task — only objects with a renderer are drawn

Read `docs/plans/101-renderer-required.md`, `AGENTS.md` (C# 9 under `unity/`; no trademarks in project text;
corpus tests return early when `KspCorpus.InstallRoot == null`), `docs/02-mu-model-container.md` §8.8–§8.12.

Read: `data/Model/ModelExtract.cs` (`MeshData`, `ObjectNode.MaterialIndices`), `data/Model/MuMeshExtractor.cs`
(`case 9`, `TryReadSkinnedMesh`, where tag-8 material indices are attached), `unity/Assets/Periapsis/Scripts/
PartLoader.cs` `BuildObjectHierarchy` (collider vs visual split) and `SelectRendererMaterials`. Existing corpus tests
over all `.mu` files to copy the walking style from (grep `tests/Periapsis.Data.Tests` for `MuMeshExtractor.ExtractFile`).

## Block 1 — data + census

1. `MeshData.IsSkinned` (bool, constructor parameter defaulting to false), true for meshes read through tag 9.
2. `tests/Periapsis.Data.Tests/RendererPresence101Tests.cs`: walk every `GameData/**/*.mu`; for each object with at
   least one non-collision mesh count: has tag-8 renderer (`MaterialIndices != null`); else skinned (any `IsSkinned`
   mesh); else neither. Print the totals and, for "neither", the non-`col` object names grouped by file, excluding
   paths containing `Internal` / `Spaces`. Assert the totals are self-consistent (sum = objects with a visual mesh) and
   that no object both lacks tag 8 and has a skinned mesh *and* a non-skinned visual mesh (if that happens, print it and
   do not assert; report it).
3. `dotnet test Periapsis.sln` green. **Stop and report the census output before Block 2** — it decides whether the
   rule is safe.

## Block 2 — loader (only after the census is reviewed)

- `PartLoader.BuildObjectHierarchy`: a visual mesh gets a `MeshFilter` + `MeshRenderer` only when the node has
  material indices (tag 8) or the mesh is skinned. Otherwise keep a `MeshFilter` only if something needs it (grep for
  uses of non-rendered meshes, e.g. lookups by name); say what you chose.
- `docs/02`: a short [P] subsection under §8.8 with the census numbers.
- Offline compile with the scratch csproj
  (`<scratchpad>\unitycheck\unitycheck.csproj`)
  after `powershell -File unity/sync-plugins.ps1`.

Do not commit. Do not open the Unity Editor.

## Acceptance

- [x] `IsSkinned`; census test prints counts; `dotnet test` green
- [x] Loader rule; offline compile 0 errors
- [x] docs/02 subsection
- [x] Live checks (reviewer)
