# 038b-static-batch-windows — Task

> **Status: done.** Static-batch submesh windows. level12's 24 windows tile its 31-submesh mesh exactly.

Read `docs/plans/038-editor-interiors.md` first, especially the **038a measurement** section — its
numbers are the baseline you must not regress. Then read `docs/14-planetary-scene-data.md` §7.19.3,
which is the specification this milestone implements.

**This milestone is `data/` and `tests/` only. Do not touch `unity/Assets/`.** No code in this doc is
prescriptive — read the actual files. **Stop before committing.**

## The rule, from `docs/14` §7.19.3

A renderer whose `m_StaticBatchInfo.subMeshCount != 0` draws **only** the window
`[firstSubMesh, firstSubMesh + subMeshCount)` of a mesh it shares with other renderers, and its
material index `i` binds to submesh `firstSubMesh + i`. For an unbatched renderer `firstSubMesh` is 0
and `subMeshCount` is 0, and the mapping degenerates to the identity — which is what every existing
consumer already assumes.

The spec's own falsification results, which your implementation must not contradict:

- 51 of 51 batched renderers have `m_Materials.size == subMeshCount`
- 51 of 51 have `firstSubMesh + subMeshCount <= the mesh's own submesh count`
- "fewer materials than submeshes" occurs **0 of 3,341** times in the corpus

## Problem

038a carries `StaticBatchWindow` onto `ObjectNode` but nothing acts on it. `level12`'s 24 batched
nodes all reference the same combined in-file mesh (`pathId 1`, 31 submeshes), so each of the 24
currently carries the **entire** building mesh. Built as-is, that is 24 copies of the whole interior
stacked on each other.

## Context to read first

- `data/Scene/FacilityModelExtractor.cs` — `BuildNode`, where the window is captured and where the
  mesh is attached to the node.
- `data/Model/ModelExtract.cs` — `MeshData`, `SubmeshData`, `ObjectNode.StaticBatchWindow`. Note
  `MeshData.MaterialIndices`, which is how material binding is already expressed.
- `data/Scene/SceneMeshGeometry.cs` and `SceneMesh.cs` — how a mesh is decoded into `MeshData` and
  how submeshes come out.
- `data/Scene/SceneMeshRenderer.cs` — the parsed window.
- `data/Scene/EditorInteriorCatalogue.cs` — the 038a entry point your tests will use.

## Blocks

### Block 1 — Apply the window

Where a node has a non-null `StaticBatchWindow` with `SubMeshCount != 0`, the `MeshData` attached to
that node must contain **only** that window's submeshes, and its material indices must reflect the
`i → firstSubMesh + i` binding so the existing material pipeline paints them correctly.

Decide deliberately between slicing the decoded mesh per node and decoding once then projecting a
view per node, and **say in a comment why**. The shared mesh is decoded once and cached
(`_meshCache`) — do not undo that. 24 nodes sharing one 31-submesh mesh should decode the vertex data
once, not 24 times.

Vertex data is shared across the whole combined mesh; only the index sets are per-submesh. Whether
you also narrow the vertex arrays per window is your call — but if you do, indices must be remapped
consistently, and if you don't, say so, because a downstream reader will wonder.

### Block 2 — Guard the degenerate and hostile cases

- `SubMeshCount == 0` must behave exactly as before. This is the hub's path and it must not move.
- A window running past the mesh's submesh count must not throw and must not silently truncate into
  something plausible-looking. The spec says this never happens (51 of 51 in range) — so if it
  happens, it is a decode failure and must be **reported**, per `05` §5, not absorbed.
- More materials than submeshes occurs (6 known cases in `sharedassets9`); fewer never does. Bind
  what exists; do not invent.

### Block 3 — The durable measurement 038a skipped

038a's figures came from an out-of-tree scratch probe and are therefore not reproducible. Fix that
here: make the per-scene numbers assertable under `dotnet test` — total nodes kept, MeshFilter count,
the four resolution counters, distinct meshes, and batched-renderer count, for **all six** interior
scenes.

The two figures that matter most, because they are cross-checks against independent sources rather
than self-consistency:

- **186 of 186 references resolve, 0 null, 0 dangling** across the six scenes
- **51 batched renderers total** (24 + 15 + 0 + 2 + 8 + 2), matching `docs/14` §7.19.3

### Block 4 — Prove the slicing, don't assert it loosely

A test that says "the node has some submeshes" proves nothing. Prove the partition:

- For `level12`'s shared mesh, the 24 windows must **tile** it — every submesh of the combined mesh
  is claimed by at most one renderer, and no window runs past the end. Assert the tiling, with the
  denominator.
- Total submeshes drawn across the batched nodes of a scene must equal the sum of their
  `SubMeshCount`s, and each node's submesh count must equal its own `SubMeshCount`.
- Assert the hub path is unchanged: a `sharedassets9` facility prefab extracts identically to before,
  submesh-for-submesh.

## Done when

- [x] `dotnet test` green across the solution. Report the actual counts, and note that
  `FacilityTextureDecoderTests.MaterialTextureProperties_IndexIntoEntryTexturePptrs` is a known
  pre-existing failure on `main` — if anything *else* fails, that is yours.
- [x] Block 3's numbers reproduce 038a's table exactly. **If any number differs, do not adjust the table
  to match your code** — investigate which is wrong and report the discrepancy.
- [x] 038's "Gap carried into 038b" note is removed and replaced with where the numbers now live.
- [x] No file under `unity/Assets/` changed.

Then **stop and report**. Do not commit.

**Outcome.** Delivered. The reported "baseline is wrong" discrepancy was two different
metrics being compared (distinct mesh objects vs distinct mesh names); the baseline was
correct and both are now asserted separately.
