# 036b-unity-mesh-reader.md — Unity `Mesh` (`classId 43`) in production

> **Status: planned.** Milestone **b** of `docs/plans/036-facility-geometry.md`. Read that umbrella plan
> first — its cross-cutting decisions bind here. Pure parser work: no rendering, nothing visible changes.
> Depends on **036a** for `AssetWorkspace` (the supplementary builtin-file corpus) and file-backed open
> (the `.resS` seek-reads); can otherwise be built in parallel with it.

## Goal

`Periapsis.Data` can read any Unity `Mesh` object out of a `SerializedFile` and hand back neutral vertex
and index buffers — positions, normals, tangents, colours, UV channels, per-submesh triangle indices —
whether the vertex block is inline or streamed into a `.resS`, and whether the mesh is plain or
compressed. Validated over the **whole** corpus rather than over the facility meshes someone happened to
try.

The spec already exists and is already corpus-clean: `docs/20-unity-mesh-format.md` consumes **2,156 of
2,156** `Mesh` objects (96,763,236 bytes) with the parse landing exactly on each object's end, and
validates the decode against an oracle independent of itself — decoded positions reproduce each mesh's
stored `m_LocalAABB` **bit-identically on 2,155 of 2,156**. This milestone's job is to make that result a
property of the shipping data layer, re-runnable with one command, rather than of a research probe
outside the solution.

## Problem

There is **zero** production code for `classId 43`. `docs/17` §6 established that the ground facilities'
geometry is inline `Mesh` objects and not the `.mu` container every vehicle part uses — **0 of 702** `.mu`
files is a facility model, **0 of 337** distinct facility mesh names matches any `.mu` basename — so the
existing `data/Model/MuMeshExtractor.cs` path cannot reach them at all.

The working implementation exists, but in the wrong place: `docs/analysis-tools/assetprobe/Mesh.cs` (1,135 lines,
net10.0, console modes, outside `Periapsis.sln`). It is a research instrument. Nothing in `dotnet test`
covers it, nothing in `tools/Validate` re-runs it, and it cannot be referenced from `data/` or from Unity.

Four things in the format are actively hostile to a straightforward port, and all four are documented:

1. **There is no stored stride, no stream table and no channel mask.** Stream layout is *derived* from the
   channel array — each stream's stride is Σ `dimension × sizeof(format)` over its channels, and the next
   stream begins at the next **16-byte** boundary (`docs/20` §5). 617 meshes use three streams, so the
   alignment rule is genuinely exercised rather than assumed.
2. **The obvious reading of `m_CompressedMesh` is wrong for this corpus, by 20 bytes per mesh.** `docs/20`
   §8.1 records the failure: the public-description layout sums to 144 bytes empty, the real one is
   **164**, and both packed-vector kinds carry a trailing `m_BitSize` byte. The block is all zeros on
   2,155 of 2,156 meshes, so the error has no local symptom — it surfaces five fields later disguised as a
   corrupt array length.
3. **The high nibble of `ChannelInfo.dimension` is a flag field, not part of the dimension.** Non-zero on
   103 of 9,643 channel entries, always value `3`, always the `Normal` slot, always on a streamed mesh.
   Reading the byte whole gives a dimension of 52 and breaks the stride arithmetic instantly (§5, §12
   item 1).
4. **Three units are easy to conflate**: `m_IndexBuffer.size` is a **byte** count, `SubMesh.firstByte` is a
   **byte** offset, `SubMesh.indexCount` is a **count of indices** (§4).

And a netstandard2.1 constraint the probe does not have: **`System.Half` does not exist** on
netstandard2.1. `Float16` occurs on 325 channel entries and must be decoded by hand.

## Solution

### Two layers, because "parsed" and "decoded" are different claims

`docs/20` §2 makes the point that exact byte consumption is *necessary but not sufficient* — `CLAUDE.md`
records an earlier case in the model container where a rule consumed 467 files exactly while being
structurally wrong. The reader is split so the two claims are separately testable:

- **`data/Scene/SceneMesh.cs` — the structural parse.** Walks the layout in §2 field by field and asserts
  it lands exactly on the object's end. Yields the submesh table, the channel array, the raw index bytes,
  the raw vertex block (inline or streamed), `m_LocalAABB`, `m_MeshCompression`, `m_MeshUsageFlags`, the
  two metrics floats, the skinning arrays and the `StreamingInfo` trailer. No interpretation of vertex
  contents yet.
- **`data/Scene/SceneMeshGeometry.cs` — the decode.** Turns the channel array into per-slot vertex arrays
  and the index bytes into per-submesh index arrays. This is where the derived-stride arithmetic, the
  format unpacking and the compressed path live.

The geometry type keeps **every** decoded channel keyed by its slot, losslessly, including the ones the
neutral DTO cannot carry. A separate conversion maps it into `data/Model/MeshData` and **reports what it
dropped with a count** — the opposite of `unity/.../Cache/MeshCache.cs`, which silently discards tangents,
uv1 and colours because its format has no fields for them.

### Derived stream layout

Per `docs/20` §5:

- `ChannelInfo` is 4 bytes — `stream`, `offset`, `format`, `dimension`. A channel's **array index** is its
  semantic slot; `dimension == 0` means absent, occupying its 4 bytes and contributing nothing.
- Mask `dimension` to its **low nibble** for the component count; carry the high nibble through unmodified
  without interpreting it (§12 item 1 — its meaning is not established, and 103 instances of one value
  cannot separate the candidate readings).
- Element size by `format`: **0** `Float32` = 4, **1** `Float16` = 2, **2** `UNorm8` = 1, **10** `UInt32`
  = 4 — `[C]`, these four are what the corpus exercises. Formats 3–9 and 11 do not occur; their sizes are
  `[P]`, so implement them from the spec's table and mark them untested rather than leaving a hole.
- Stream stride = Σ `dimension × sizeof(format)` over that stream's channels; stream block =
  `m_VertexCount × stride`; `offset(s+1) = align16(offset(s) + block(s))`.
- **The falsification test is exact, not approximate**: the predicted total block length must equal the
  stored `m_DataSize.size` (or `m_StreamData.size` when streamed) — **2,155 of 2,155**, difference
  histogram a single bucket at 0.

`Float16` decode is hand-written (sign/exponent/mantissa, with subnormals), because `System.Half` is
unavailable on netstandard2.1. `UNorm8` is `value / 255f`. That hand-written half is worth a unit test
against known bit patterns — it is the one piece of arithmetic in this milestone with no corpus oracle
behind it.

### Streamed vertex data

When `m_StreamData.path` is non-empty, `m_DataSize` is length 0 inline and the vertex block lives in an
external `.resS` — the same mechanism `docs/14` §7.3/§7.4 decoded for `Texture2D`, with `path` a plain
relative filename resolved against the directory the `.assets` file lives in. **103 of 2,155** meshes with
vertex data are streamed.

Read it by **seek**, not by loading the stream file — `.resS` payloads are large and the whole point of
036a's file-backed open was to stop materialising big files. The three checks come straight from §6: the
file exists, `offset + size` is within its on-disk length, and `size` equals the block length predicted
from this object's own channel array — **103 of 103** on all three.

**The index buffer is never streamed in this corpus** (§6, `[C]`): all 103 streamed meshes carry a
non-empty inline `m_IndexBuffer`. A loader must not assume the stream holds indices too — so the reader
reads indices from the inline block unconditionally and *reports* if it ever finds that empty on a
streamed mesh, rather than silently going looking in the `.resS`.

### Index buffer and submeshes

Index width is 2 bytes when `m_IndexFormat == 0` and 4 when `== 1`. `m_IndexFormat` is **0 on 2,156 of
2,156**, so the 32-bit branch is `[P]` — implement it (it is a handful of lines and self-consistent:
`m_IndexBuffer.size` stays a byte count, `firstByte` stays a byte offset) and label it untested.

Indices are **absolute** vertex indices in this corpus, not relative to `firstVertex` — §4's
index-inside-its-own-submesh-window check settles it, since the relative reading would put submesh 1's
indices below its own window immediately. `baseVertex` is **0 on all 3,472** submeshes, so whether a
non-zero value is added at draw time is **not determined** (§12 item 3): read it, carry it, do not apply
it, and say so in a comment.

### `m_LocalAABB` as the oracle

The decisive test, and the reason the decode is trustworthy rather than merely consistent. `m_LocalAABB`
was computed by the authoring tool, not by this parse, so if the channel decode is right the component-wise
min/max of the decoded positions must reproduce it. Error is reported **relative to the decoded box's
diagonal** so it is scale-free across meshes spanning sub-metre props to a 9 km terrain patch.

| Relative error | Meshes |
|---|---|
| exactly 0 — all six floats bit-identical | **2,155 of 2,156** |
| ≤ 1e-5 | **2,156 of 2,156** |
| > 1e-3 | **0** |
| worst observed | 2.790e-6 — the one compressed mesh |

"Bit-identical" is asserted by comparing `BitConverter.SingleToInt32Bits` patterns as integers, **not** by
`==` on floats — `CLAUDE.md`'s no-float-equality rule, and the integer form is what "bit-identical"
actually means here. The tolerance rows use an epsilon.

There is a second, cheaper oracle in §3 worth implementing as a diagnostic: for a **single-submesh** mesh,
`m_LocalAABB` must be bit-identical to submesh 0's own AABB, so those 24 bytes can be located by exact
forward scan with no assumption about what lies between. Applied corpus-wide it finds them at **+164 on
1,719 of 1,719** with **0** ambiguous — and it is what caught §8's error. Keeping it as a test means the
next person who breaks the compressed-mesh block gets told exactly where, instead of five fields later.

### The compressed path

**1 of 2,156** meshes is compressed (`terrain_g` in `sharedassets10.assets`, `m_MeshCompression == 2`), and
it is not a facility mesh — but the corpus-wide claim is 2,156 of 2,156, so it is in scope. Per §8.3:

```
PackedFloatVector:  uint32 numItems ; float32 range ; float32 start ;
                    int32 data.size ; byte x size ; align ; byte bitSize ; align      -- 20 bytes empty
PackedIntVector:    uint32 numItems ;
                    int32 data.size ; byte x size ; align ; byte bitSize ; align      -- 12 bytes empty
CompressedMesh:     Vertices, UV, Normals, Tangents        (PackedFloatVector)
                    Weights, NormalSigns, TangentSigns     (PackedIntVector)
                    FloatColors                            (PackedFloatVector)
                    BoneIndices, Triangles                 (PackedIntVector)
                    uint32 m_UVInfo
```

5 × 20 + 5 × 12 + 4 = **164**. Note the trailing `m_BitSize` on **both** vector kinds — that is the whole
correction. Empty-block size must be asserted against 164 on the 2,155 plain meshes, which is an
independent check on the layout that costs nothing.

The one compressed mesh's every `numItems` ties to a number stored elsewhere in the same object (§8.3's
table — `Vertices` 7,311 = 3 × the submesh's `vertexCount`; `Triangles` 13,719 = the submesh's own
`indexCount` exactly). Assert those ties; they are what makes the dequantisation trustworthy. Its bounding
box agrees to **2.790e-6 relative**, an artefact of quantisation arithmetic and not of structure, so the
tolerance for the compressed path is the ≤1e-5 row, not the bit-identical row.

`m_UVInfo` is a single observed value (`5`) and `docs/20` §12 item 2 is explicit that a field observed once
must not have its bits theorised about. Read it, expose it, interpret nothing.

### Vertex colour, and the DTO gap

`docs/20` §5 records `Color` (`UNorm8 × 4`) on **125** meshes. `data/Model/MeshData` has slots for
positions, normals, tangents, uv0 and uv1 — **no colour**. This milestone adds an optional interleaved
`float[]? Colors` (xyzw, `vertexCount × 4`) to `MeshData` and uploads it in
`unity/.../PartLoader.ConvertMeshDataListToUnityMesh` when present. The addition is optional and
additive: the `.mu` pipeline never sets it and nothing there changes behaviour.

The corpus also carries `TexCoord2`–`TexCoord7` (12 / 2 / 1 / 1 / 1 / 1 meshes) and `BlendWeight` /
`BlendIndices` (73 / 540). These stay in `SceneMeshGeometry` and are **reported as dropped** by the
`MeshData` conversion, with counts. Silent channel loss is the specific defect this design avoids.

### A `tools/Validate` module

`tools/Validate` covers `cfg`/`craft`/`sfs`/`loadmeta`/`tex-ref`/`mu`/`mu-mesh`/`mu-obj` against `--root`,
but has **no** `SerializedFile` or `Mesh`-43 module. This milestone adds one — `mesh-43` — reporting files
scanned, `Mesh` objects, bytes accounted, parse failures, unknown constructs, and each oracle's
numerator/denominator, in the harness's existing `--json` / `--strict` / `--max-errors` shape
(`docs/13-validation-harness.md`).

This is not busywork. It is what turns "the spec says 2,156 of 2,156" into a claim anyone can re-run
against their own install in one command, and it is the guard against umbrella risk R3 — the port drifting
from the probe. The probe stays as the research instrument; the harness becomes the regression gate.

### Deliberately not in this milestone

- No facility roster, no hierarchy walking, no `MeshFilter` consumption — 036c.
- No rendering, no Unity `Mesh` construction — 036d.
- No materials — 036e. `MeshRenderer` (`classId 23`) is not read here.
- **No skinning.** `docs/20` §11 is explicit that the bind-pose and bone arrays are decoded *structurally*
  but never *interpreted*, and §12 item 7 records that `m_BindPose` element order (row- vs column-major)
  is **not determined** by this corpus. The arrays are read and retained; nothing poses a mesh.
- No blend shapes. All four blend-shape arrays are empty on **2,156 of 2,156** (§11), so their internal
  layout is `[P]`. Read the counts, skip the (empty) arrays, and comment that the strides are untested.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Scene/SceneMesh.cs` | New | The structural parse (`docs/20` §2–§4, §8) |
| `data/Scene/SceneMeshGeometry.cs` | New | Channel/stride/stream derivation, unpacking, per-slot arrays, `MeshData` conversion with dropped-channel reporting (`docs/20` §5–§6) |
| `data/Scene/SceneMeshStream.cs` | New | `.resS` seek-read for streamed vertex blocks (`docs/14` §7.4, `docs/20` §6) |
| `data/Scene/HalfFloat.cs` | New | Hand-written `Float16` → `float`, because `System.Half` is absent on netstandard2.1 |
| `data/Model/ModelExtract.cs` | Modify | Optional `Colors` array on `MeshData` |
| `unity/.../PartLoader.cs` | Modify | Upload colours in `ConvertMeshDataListToUnityMesh` when present |
| `tools/Validate/Program.cs` + new module | Modify/New | `mesh-43` corpus mode |
| `tests/Periapsis.Data.Tests/SceneMeshTests.cs` | New | Structural parse: exact consumption, empty compressed block = 164, index/submesh invariants |
| `tests/Periapsis.Data.Tests/SceneMeshGeometryTests.cs` | New | Stride arithmetic, the `m_LocalAABB` oracle, streamed resolution, dropped-channel counts |
| `tests/Periapsis.Data.Tests/HalfFloatTests.cs` | New | Known bit patterns, including subnormals |
| `docs/00-project-plan.md` | Modify | Record the milestone with its numbers |

## Implementation Order

1. **`HalfFloat`** and its bit-pattern tests — no corpus oracle covers it, so it gets a real unit test.
2. **`SceneMesh` structural parse**, asserting exact consumption on every object. Nothing else is
   trustworthy until the slop histogram is a single bucket at 0.
3. **The empty `m_CompressedMesh` = 164 assertion**, and the single-submesh AABB forward-scan diagnostic.
   Do these before the full compressed decode: they are the two measurements that caught §8's error, and
   they will catch the same mistake in the port.
4. **`SceneMeshGeometry`** — channel array, derived strides, stream offsets, inline unpacking, and the
   `m_LocalAABB` oracle over the inline meshes.
5. **`SceneMeshStream`** — `.resS` seek-read, then re-run the oracle including the 103 streamed meshes.
6. **The compressed decode** for the one compressed mesh, with §8.3's `numItems` ties asserted.
7. **Index buffer** — 16-bit path, submesh tiling, index-in-window; 32-bit branch implemented and labelled.
8. **`MeshData` colours** and the dropped-channel report; the Unity upload.
9. **`tools/Validate` `mesh-43` module**, then run it end to end against an install.
10. Full `dotnet test`, `unity/sync-plugins.ps1` (both `data/` and `unity/` changed).

## Verification

Every figure below is a published corpus number from `docs/20` §13, reproduced by production code. Any
mismatch is a defect in the port or in the spec, and is reported rather than adjusted.

| Check | Expected | Source |
|---|---|---|
| `Mesh` objects across the 39-file corpus | **2,156**, 96,763,236 bytes | §13 |
| Files containing at least one `Mesh` | **19 of 39** | §13 |
| Largest holding: `sharedassets9.assets` | **1,162** objects, 63,787,224 bytes — matching `docs/17` §6 exactly by a different route | §1, §13 |
| Parses without a structural error | **2,156 of 2,156** | §2 |
| Parse ends exactly on the object's end (slop histogram) | single bucket at **0**, **2,156 of 2,156** | §2 |
| Empty `m_CompressedMesh` block size | **164** bytes on **2,155 of 2,155** plain meshes | §8.2 |
| `m_LocalAABB` offset past `m_VertexData`, single-submesh meshes, by forward scan | **+164 on 1,719 of 1,719**, **0** ambiguous | §8.2 |
| Predicted vertex-block length == stored, exactly | **2,155 of 2,155**, difference histogram single bucket at 0 | §5 |
| Total vertices / triangles decoded | 1,954,997 / 1,973,586 | §13 |
| Submeshes, all `topology == 0`, all `baseVertex == 0` | **3,472** | §13 |
| Union of submesh AABBs reproduces `m_LocalAABB` (rel. ≤ 1e-5) | **2,156 of 2,156** | §3 |
| Submesh vertex ranges cover `[0, m_VertexCount)` | **2,155 of 2,155** | §13 |
| Submeshes tile the index buffer exactly | **2,155 of 2,155** | §4 |
| `indexCount % 3 == 0` on triangle submeshes | **2,156 of 2,156** | §4 |
| Every index `< m_VertexCount` | **2,155 of 2,155** | §4 |
| Every index inside its **own** submesh's vertex window | **2,155 of 2,155** | §4 |
| Streamed meshes: file exists / bounds ok / size exact | **103 / 103 / 103 of 103** | §6 |
| `m_LocalAABB` oracle bit-identical (integer bit comparison) | **2,155 of 2,156** | §7 |
| `m_LocalAABB` oracle within 1e-5 relative | **2,156 of 2,156** | §7 |
| Worst relative error | 2.790e-6, the one compressed mesh | §7 |
| `m_MeshCompression` histogram | `0` × **2,155**, `2` × **1** | §13 |
| `m_IndexFormat` histogram | `0` × **2,156** | §13 |
| Compressed mesh: block consumed exactly | **52,136** bytes | §8.3 |
| Compressed mesh `numItems` ties | `Vertices` 7,311 = 3 × 2,437; `Triangles` **13,719** = the submesh's own `indexCount` | §8.3 |
| Channel entries with a non-zero dimension high nibble | **103 of 9,643**, all value `3`, all `Normal`, all streamed | §5, §12 item 1 |
| Stream counts per mesh | **1** on 1,538, **3** on 617, **0** on the one compressed mesh | §5 |
| Supplementary corpus: `<data>/Resources/unity default resources` | **13 of 13** on every check | §9.3 |
| Facility meshes named in §10 | `VAB_lev1` 12,190 vertices / 8,748 triangles / 27 submeshes / stride 48, box reproduced **exactly**; `runway_lev1_polySurface4` 4,094 / 4,525 / 3 / stride 56 | §10 |
| **Unexplained anomalies** | **0** | §13 |

### Named-mesh assertions

`docs/20` §10's table is the check that this produces *buildings*, not just numbers. Assert the vertex,
triangle and submesh counts and the reproduced bounding box for the ten meshes §10 names, and assert the
dimension sanity checks §10 draws from them: the tier-1 assembly building's box is **72.6 × 70.4 × 57.7 m**
centred on its own origin; `runway_lev1_polySurface4` is **190 m wide × 2,745 m long × 25 m tall**; the
consecutive `runway1`…`runway7` segments are each ~37.8 m wide, essentially flat (half-extent in `y` of
2.6e-5 to 5.6e-5 m), with `m_LocalAABB` centres marching down `z` (+988, +740, +395, +49, −296, −641,
−998). Bounding-box **dimensions** are measurements, not content — they are what the spec already
publishes, and no geometry is written anywhere.

**These are exempt from umbrella decision 10, and the reason matters.** Decision 10 discards `docs/17`'s
*coordinate* findings — placements and composed positions derived under an axis convention. Everything
asserted here is a different kind of quantity: vertex, triangle and submesh **counts**, and bounding boxes
read straight out of `m_LocalAABB`, which the authoring tool stored and which this parse reproduces
**bit-identically on 2,155 of 2,156**. It is also from `docs/20`, the spec `4198fc8` added and validated at
zero anomalies on 2026-09-12, not from the 2026-08-17 research decision 10 distrusts. A box that is
reproduced bit-for-bit from the asset's own stored field is an oracle, not a transcription — which is
exactly why 036d can use it as an independent answer.

### Regression

| Check | Expected |
|---|---|
| `dotnet test Periapsis.sln` | green; the `.mu` pipeline unregressed by the `MeshData` change |
| Existing `.mu` mesh extraction and `MeshObjExport` tests | unchanged — the new `Colors` parameter is optional and never set by that path |
| `tools/Validate --profile m1-gate` | still passes; the new module is additive |
| Build warnings | none introduced, on either `net8.0` or `netstandard2.1` |
| Unity compile harness | clean at `LangVersion 9` after the `PartLoader` change |
| `unity/sync-plugins.ps1` | both DLLs rebuild |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| §8's 20-byte error is re-introduced by a port that follows public descriptions instead of the spec | **High** — it produced a plausible parse with no local symptom | Implementation step 3 asserts the empty block is **164** and re-runs the forward-scan locator *before* the compressed decode is written. Both measurements are in the spec precisely because they caught it once |
| Hand-written `Float16` decode is wrong on subnormals or signed zero | Medium | `HalfFloatTests` against known bit patterns; 325 channel entries depend on it and the `m_LocalAABB` oracle would catch a systematic error but not a rare-case one |
| Stride arithmetic silently wrong for the 3-stream meshes | Medium | The predicted-vs-stored block length check is exact and covers all 2,155; 617 meshes exercise the alignment rule |
| `.resS` seek-reads become a throughput bottleneck under 036c's parallel load | Medium | Measure in 036c, not here. Reads are one contiguous slice per mesh; if it binds, the fix is a per-worker handle, which 036a's design already permits |
| Dropping `TexCoord2`–`TexCoord7` loses something a facility mesh needs | Low | Dropped channels are counted and reported, so the loss is visible rather than silent. `docs/20` §5 puts them on 18 meshes corpus-wide |
| The compressed path has exactly one instance to test against | Low | Assert its `numItems` ties to independently stored numbers (§8.3) rather than only its bounding box, and record in the test's doc comment that the denominator is 1 |
| Unexercised branches (32-bit indices, `baseVertex != 0`, non-triangle topology, baked collision blobs) rot | Low | `docs/20` §11 gives the occurrence counts — **0** for each. Implement the cheap ones, label the rest untested in XML docs, and do not invent behaviour |
| `tools/Validate` module runtime over 96 MB of mesh objects | Low | It is an opt-in corpus command, not part of `dotnet test`. Report elapsed time so a regression is visible |

## Future Enhancements

1. Skinning: settle `m_BindPose` element order by the measurement `docs/20` §12 item 7 already names —
   compose a bind pose against the bone `Transform` chain and require it to land on `m_LocalAABB`.
2. A `scenefile` corpus mode in `tools/Validate` covering 036a's tail and externals figures too.
3. Tangent-space reconstruction for meshes whose `Tangent` slot is absent, if 036e's shaders need it.
4. Write the §12 item 1 high-nibble question back to the spec if a broader corpus ever supplies a second
   value.
