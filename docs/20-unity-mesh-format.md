# Unity `Mesh` Objects — the on-disk geometry format inside `SerializedFile`

> **Numbering note.** This document is `20`, not `19`, and the gap is deliberate. `19` is taken in the
> product repository's mirror of these specs by `19-camera-and-origin-contracts.md`, an
> implementation-phase-only document with no counterpart here (the split is described in `KSP/CLAUDE.md`).
> That document is cited from plan documents and from product source as a bare `` `19` ``, so renumbering it
> would silently change the meaning of existing prose. This one was hours old when the collision surfaced, so
> it moved instead. Numbers stay consistent across both repositories.

**Status:** draft 1 — **complete and corpus-validated for every `Mesh` object in the reference install.**
The object layout is specified field by field and consumes **2156 of 2156** `Mesh` objects with the parse
landing *exactly* on each object's own end — zero slop, zero parse failures, zero unknown constructs, zero
unconsumed bytes. Vertex positions, the vertex-channel packing, the index buffer and the submesh table are
decoded, and the decode is validated against a geometric oracle that is independent of the parse: the min/max
of the decoded positions reproduces each mesh's own stored `m_LocalAABB` **bit-identically on 2155 of 2156**
(§7), the one exception being the corpus's single compressed mesh, which agrees to a relative 2.79 × 10⁻⁶ —
an artefact of quantisation arithmetic, not of structure (§8.3). Submesh ranges tile the index buffer exactly
on **2155 of 2155**, the union of the per-submesh bounding boxes reproduces the whole-mesh box on **2156 of
2156**, and `vertexCount × stride` equals the stored vertex-block length on **2155 of 2155**. Externally
streamed vertex data resolves, bounds-checks and size-checks at **103 of 103**. **The correction this document
carries is in §8**: the obvious reading of the packed-vector structs — the one a reader would take from public
documentation — is *wrong* for this corpus by 20 bytes per mesh, and two independent corpus measurements are
what fixed it. **Boundaries, stated plainly:** `1 of 2156` meshes uses the compressed representation (§8);
blend shapes, 32-bit indices, non-triangle topology, non-zero `baseVertex` and baked collision blobs are
**confirmed in position by exact byte consumption but carry no data anywhere in this corpus**, so their
internal layouts are `[P]`, not `[C]` (§11). This closes `17-ksc-facility-data.md` §6's open item: the ground
facilities' geometry is now readable.
**Derived from:** the same corpus as `14-planetary-scene-data.md` — the 39 files directly under
`KSP_x64_Data/` that are not `.resS`/`.resource` payload files (`globalgamemanagers`,
`globalgamemanagers.assets`, `level0`–`level17`, `resources.assets`, `sharedassets0.assets`–
`sharedassets17.assets`) — which hold **2156** `Mesh` objects totalling **96,763,236** bytes, plus the
`.resS` streams those objects reference. Reference install, Steam build `03190`. A supplementary corpus,
reported separately and never mixed into the counts above, is Unity's own shipped
`KSP_x64_Data/Resources/unity default resources` (§9.3).
**Deliberately not consulted:** the game's own asset-loading, mesh-building or rendering code. Every field
offset claimed below was derived from the bytes of the shipped data files and validated by exact byte
consumption over the whole corpus. `Mesh` is a **Unity engine** class, not a game-authored one, so — exactly
as `14` §7.3/§7.5/§7.9 treat `Texture2D`/`GameObject`/`Transform` and `16` §3.1 treats `Keyframe` — public
knowledge of its rough shape was a legitimate *starting hypothesis and nothing more*; §8 is the section where
that hypothesis was measured against the corpus and found wrong, which is the clearest available demonstration
that the layout below is this corpus's, not a transcription. §9 additionally cross-checks the finished decoder
against an unrelated third-party Unity reader used strictly as a **black box** — output compared, source never
read — under `CONTRIBUTING.md` §2's own distinction: "Comparing observable behaviour is legitimate. Reading it
to find out how to write something is not."

Confidence labels as in `04-specification-standard.md`. Object, asset and field names are **data literals**
quoted verbatim per `06-terminology.md` §2; role names are used in prose.

---

## 1. Role, and the gap this closes

`17-ksc-facility-data.md` §6 established, as an exhaustive `[C]` negative result, that the ground facilities
are **not** built from the `.mu` model container of `02`: **0 of 702** `.mu` files in the reference install is
a facility model, and **0 of 337** distinct facility `Mesh` names matches any `.mu` basename. Their geometry is
inline Unity `Mesh` objects (`classId 43`) in the same `SerializedFile`s — **578** resolved `m_Mesh` references
across the 33 tier prefabs, **22,283,948** bytes. That section closed with the plainest statement in the
document: *"the `.mu` reader is not a path to the ground facilities. Rendering them requires reading Unity
`Mesh` objects out of `SerializedFile`, which is a different and currently unspecified format."*

This document specifies that format. `17` §6 read only `m_Name`; everything from the submesh table down is new
here.

**Independent corroboration of `17` §6's arithmetic, recorded because this document's tool computes it by a
different route.** `17` §6 reported 1,162 `Mesh` objects in `sharedassets9.assets` totalling 63,787,224 bytes,
counted while walking facility prefabs. This document's `mesh` mode counts `Mesh` objects straight off the
object table with no prefab traversal at all, and gets **1,162 objects, 63,787,224 bytes** — identical to the
byte. Two unrelated paths to the same number is worth more than either alone.

This document depends on and does not restate: `14` §3–§5 (header, type table, object table — the per-object
`byteSize` used throughout below as the primary oracle comes from §5), `14` §2 (the aligned-string encoding),
`14` §7.3's `StreamingInfo` trailer and `14` §7.4's `.resS` resolution rule, and `14` §7.5's `PPtr` shape.

---

## 2. Object layout **[C]**

A `Mesh` object's span runs from `dataOffset + byteOffset` for `byteSize` bytes (`14` §5). Every field below is
little-endian (`14` §2/§3). "align" means advance to the next 4-byte boundary; an aligned string is `14` §2's
`int32` length prefix, ASCII payload, then align.

```
string      m_Name                      -- aligned string; NamedObject's first field (14 §7)

int32       m_SubMeshes.size
  x size:   SubMesh                     -- 48 bytes each, §3

            BlendShapeData m_Shapes:    -- §11: present, always empty in this corpus
  int32       vertices.size
    x size:   40 bytes each             -- Vector3f vertex, Vector3f normal, Vector3f tangent, uint32 index
  int32       shapes.size
    x size:   12 bytes each             -- uint32 firstVertex, uint32 vertexCount, bool hasNormals, bool hasTangents, align
  int32       channels.size
    x size:   aligned string name, then 12 bytes (uint32 nameHash, int32 frameIndex, int32 frameCount)
  int32       fullWeights.size
    x size:   float32 each

int32       m_BindPose.size
  x size:   64 bytes each               -- a 4x4 float32 matrix; stride exercised on 617 meshes (§11).
                                        -- Element order within the matrix is NOT established here: nothing
                                        -- in this corpus distinguishes row- from column-major (§12 item 8).
int32       m_BoneNameHashes.size
  x size:   uint32 each
uint32      m_RootBoneNameHash
int32       m_BonesAABB.size
  x size:   24 bytes each               -- MinMaxAABB: Vector3f min, Vector3f max
int32       m_VariableBoneCountWeights.size
  x size:   uint32 each

byte        m_MeshCompression           -- 0 on 2155 of 2156; 2 on the one compressed mesh (§8)
byte        m_IsReadable
byte        m_KeepVertices
byte        m_KeepIndices
            align

int32       m_IndexFormat               -- 0 = 16-bit indices, 1 = 32-bit; 0 on 2156 of 2156 (§11)
int32       m_IndexBuffer.size          -- IN BYTES, not in indices
byte        x size                      -- the raw index bytes, §4
            align

            VertexData m_VertexData:    -- §5
  uint32      m_VertexCount
  int32       m_Channels.size
    x size:   4 bytes each              -- byte stream, byte offset, byte format, byte dimension
  int32       m_DataSize.size           -- 0 when the block is streamed (§6)
  byte        x size
              align

            CompressedMesh m_CompressedMesh   -- §8; 164 bytes when empty, which it is on 2155 of 2156

AABB        m_LocalAABB                 -- Vector3f m_Center then Vector3f m_Extent, 24 bytes, §7
int32       m_MeshUsageFlags

int32       m_BakedConvexCollisionMesh.size
byte        x size ; align
int32       m_BakedTriangleCollisionMesh.size
byte        x size ; align

float32     m_MeshMetrics[0]
float32     m_MeshMetrics[1]

            StreamingInfo m_StreamData: -- identical shape to Texture2D's, 14 §7.3
  uint32      offset
  uint32      size
  string      path                      -- aligned string; empty when the vertex block is inline
```

**The acceptance-bar result, and the falsification test behind the `[C]`.** A wrong field size or a missing
alignment shifts every subsequent field, and the final aligned string then decodes as an implausible length —
which is exactly how §8's error was caught. Reading all 2156 `Mesh` objects with the layout above and
comparing the parse end against the object table's own `byteOffset + byteSize`:

| Check | Result |
|---|---|
| Parses without a structural decode error | **2156 of 2156** |
| `objEnd − parseEnd` histogram | a single bucket at **0**, **2156 of 2156** — no tolerance needed at all |

This is the same standard `14` §7.5 reached for `GameObject` (exact, not merely within `14` §5's 7-byte
inter-object padding tolerance), and it is a strong test precisely because the trailing `m_StreamData.path`
is a length-prefixed string: a layout off by any amount would have to land on a plausible length *and* finish
at the byte boundary, on every one of 2156 objects.

Exact consumption is necessary but **not sufficient** — `CLAUDE.md` records an earlier case in the model
container where a rule consumed 467 files exactly while being structurally wrong. §3, §4, §5 and §7 are the
content checks that close that gap here, each testing a different part of the layout by a condition that byte
arithmetic alone cannot satisfy.

---

## 3. The submesh record is 48 bytes, and its contents prove it **[C]**

```
+0    uint32   firstByte      -- byte offset into m_IndexBuffer, NOT an index number
+4    uint32   indexCount     -- number of indices, not bytes
+8    int32    topology       -- 0 = triangle list; 0 on all 3472 submeshes in this corpus
+12   uint32   baseVertex     -- 0 on all 3472 (§11)
+16   uint32   firstVertex
+20   uint32   vertexCount
+24   Vector3f localAABB.m_Center
+36   Vector3f localAABB.m_Extent
```

The 48-byte stride is fixed by exact consumption (§2), but the *field order* inside it is established
independently, by three conditions that a mis-ordered record could not satisfy:

| Check | Result |
|---|---|
| Union of the per-submesh boxes reproduces the mesh's own `m_LocalAABB` (rel. ≤ 1e-5) | **2156 of 2156** |
| Submesh `[firstVertex, firstVertex + vertexCount)` ranges cover `[0, m_VertexCount)` with no gap | **2155 of 2155** |
| `firstByte`/`indexCount` tile the index buffer exactly (§4) | **2155 of 2155** |

The first of these is the strongest, because it ties two *separately stored* quantities together: the 24 AABB
bytes at `+24` are per-submesh and sit near the *top* of the object, `m_LocalAABB` sits five sections further
down past the index and vertex blocks, and **both are read, neither is computed** by this parser. 3,472
submeshes across 2,156 meshes agreeing is not something a wrong offset produces.

**This same relation is the oracle §8 uses to measure a region whose contents are otherwise opaque**, and it is
worth naming as a general technique: for a single-submesh mesh, `m_LocalAABB` *must* be bit-identical to
submesh 0's own AABB, so those 24 bytes can be located anywhere in the object by bit-exact forward scan,
entirely independently of the parse. Applied across the corpus it found them at a single offset with no spread
(§8.2) — and, applied as a falsification test, matched at more than one candidate offset in **0 of 1,719**
located cases.

---

## 4. Index buffer and submesh tiling **[C]**

`m_IndexBuffer.size` is a **byte** count; `SubMesh.firstByte` is a **byte** offset into it; `SubMesh.indexCount`
is a **count of indices**. Index width is 2 bytes when `m_IndexFormat == 0` and 4 when it is `1`. Mixing those
three units up is the obvious way to misread this structure, and the tiling check below is what catches it.

| Check | Result |
|---|---|
| Sorted by `firstByte`, submeshes start at 0, abut with no gap and no overlap, and the last ends exactly at `m_IndexBuffer.size` | **2155 of 2155** |
| `indexCount % 3 == 0` for every `topology == 0` submesh | **2156 of 2156** |
| Every decoded index `< m_VertexCount` | **2155 of 2155** |
| …and inside its **own** submesh's `[firstVertex, firstVertex + vertexCount)` | **2155 of 2155** |

The denominator 2155 rather than 2156 throughout is the one compressed mesh, whose indices live elsewhere
(§8); it is counted in the divisibility row because its submesh record is read the same way.

The last row is the sharper of the two bounds checks and was added deliberately: "every index is below the
vertex count" is satisfiable by accident on a small mesh, whereas "every index of submesh *i* falls inside
submesh *i*'s own declared vertex window" ties the index stream to the submesh table. It holds without
exception, which also settles that index values are **absolute** vertex indices in this corpus rather than
being relative to `firstVertex` — the relative reading would put submesh 1's indices below its own window
immediately.

**`baseVertex` is 0 on all 3,472 submeshes**, so whether a non-zero `baseVertex` is added to stored indices is
**not determined by this corpus** (§11, §12).

---

## 5. `m_VertexData`: channels, formats, streams and strides **[C]**

There is **no** stored stride, no stored stream table and no channel mask. Everything about the vertex block's
memory layout is derived from the channel array:

```
ChannelInfo, 4 bytes:
  +0  byte  stream        -- which interleaved stream this channel lives in
  +1  byte  offset        -- byte offset within that stream's per-vertex stride
  +2  byte  format        -- VertexAttributeFormat
  +3  byte  dimension     -- low nibble = component count; high nibble = flags (see below)
```

A channel's array **index** is its semantic slot; `dimension == 0` means "channel absent" and such entries
occupy their 4 bytes but contribute nothing.

**Element sizes by `format`** — `[C]` for the four values this corpus exercises, `[P]` for the rest:

| `format` | Name | Bytes/component | Occurrences |
|---|---|---|---|
| 0 | `Float32` | 4 | 8,576 |
| 1 | `Float16` | 2 | 325 |
| 2 | `UNorm8` | 1 | 125 |
| 10 | `UInt32` | 4 | 617 |

Values 3–9 and 11 (`SNorm8`, `UNorm16`, `SNorm16`, `UInt8`, `SInt8`, `UInt16`, `SInt16`, `SInt32`) do not occur
anywhere in this corpus and their sizes are therefore `[P]` — consistent, untested here.

**Stream packing rule.** Streams are laid out consecutively inside the vertex block. Stream *s*'s per-vertex
stride is the sum of `dimension × sizeof(format)` over the channels assigned to it; its block is
`m_VertexCount × stride` bytes; **the next stream begins at the next 16-byte boundary**.

```
offset(0) = 0
offset(s+1) = align16( offset(s) + m_VertexCount * stride(s) )
```

**This is the arithmetic falsification test, and it is exact, not approximate.** Predicting the total block
length from the channel array alone and comparing against the *stored* `m_DataSize.size` (or, for streamed
meshes, `m_StreamData.size`):

| Check | Result |
|---|---|
| Predicted block length == stored block length, **exactly** | **2155 of 2155** |
| `stored − predicted` histogram | a single bucket at **0** |

A wrong format size, a wrong dimension reading, a missing 16-byte stream alignment, or a wrong channel-to-
stream assignment each changes the predicted total, and 617 of these meshes use **three** streams — so the
inter-stream alignment rule is exercised, not assumed. The single-bucket histogram is what makes this `[C]`
rather than `[P]`.

**The high nibble of the dimension byte is a flag field, not part of the dimension, and the corpus proves
it.** It is non-zero on **103 of 9,643** channel entries; every one of those 103 is the `Normal` slot, on a
mesh whose vertex block is externally streamed, with nibble value `3`. Reading the byte whole would give a
dimension of 52 and break the stride arithmetic instantly; masking to the low nibble gives 4 and the stride
arithmetic above passes at 2155 of 2155, including all 103. What the flag *means* is not established (§12).

**Channel slot occupancy across the corpus.** Slot indices are Unity's public `VertexAttribute` order; the
labels below are `[P]` (the ordering is not derived from this corpus), but the `Position` label is `[C]` —
slot 0 is `Float32 × 3` on **2155 of 2155** meshes with vertex data, and decoding slot 0 as positions
reproduces every mesh's stored bounding box (§7), which nothing else would.

| Slot | Format × dim | Meshes |
|---|---|---|
| 0 `Position` | `Float32` × 3 | 2155 |
| 1 `Normal` | `Float32` × 3 / `Float16` × 4 | 2052 / 103 |
| 2 `Tangent` | `Float32` × 4 / `Float16` × 4 | 2051 / 102 |
| 3 `Color` | `UNorm8` × 4 | 125 |
| 4 `TexCoord0` | `Float32` × 2 / `Float16` × 2 | 2008 / 120 |
| 5 `TexCoord1` | `Float32` × 2 | 215 |
| 6 `TexCoord2` | `Float32` × 2 | 12 |
| 7–11 `TexCoord3`–`TexCoord7` | `Float32` × 2 | 2 / 1 / 1 / 1 / 1 |
| 12 `BlendWeight` | `Float32` × 4 / `Float32` × 2 | 73 / 4 |
| 13 `BlendIndices` | `UInt32` × 1 / × 4 / × 2 | 540 / 73 / 4 |

Stream counts per mesh: **1** on 1,538 meshes, **3** on 617, **0** on the one compressed mesh.

---

## 6. Streamed vertex data, and what the stream does *not* contain **[C]**

When `m_StreamData.path` is non-empty, `m_VertexData.m_DataSize` is length 0 inline and the vertex block lives
in an external `.resS` — the same mechanism `14` §7.3/§7.4 decoded for `Texture2D`, with the same `uint32
offset / uint32 size / aligned string path` trailer and the same resolution rule (`path` is a plain relative
filename resolved against the directory the `.assets` file lives in, e.g.
`path="sharedassets2.assets.resS"`).

**103 of 2155** meshes with vertex data are streamed; 2,052 are inline.

| Check, over all 103 streamed meshes | Result |
|---|---|
| Referenced stream file exists at the resolved path | **103 of 103** (0 missing) |
| `offset + size` within the actual on-disk length of that file | **103 of 103** |
| `size` == the vertex-block length predicted from the channel array (§5), **exactly** | **103 of 103** |

The third row is the one that matters and it is a stronger result than the `Texture2D` equivalent, because it
needs no format tables: the predicted length comes from this object's own channel array, and an exact match on
every instance means the stream boundary is understood, not merely plausible.

**The index buffer is never streamed in this corpus — `[C]`.** All 103 streamed meshes carry a non-empty inline
`m_IndexBuffer` and satisfy §4's tiling check, and `m_StreamData.size` accounts for the vertex block *alone* on
103 of 103. A loader must not assume the stream holds indices too.

---

## 7. `m_LocalAABB` as an independent geometric oracle **[C]**

Every check so far is arithmetic: byte counts agreeing with byte counts. This one is not, and it is the reason
the `[C]` on §5 is safe.

`m_LocalAABB` stores the mesh's own axis-aligned bounding box — centre and half-extent — **computed by the
authoring tool when the asset was built, not by any parse**. So if the channel decode in §5 is right, the
component-wise min/max of the decoded positions must reproduce it. If the stride, the channel offset, the
stream base or the format size were wrong, the decoded positions would be a different set of floats and the
box would not match. This is the same technique `09-simulation-core.md` §1.5.1 used to close the drag-cube
layout against real mesh geometry, applied here in the opposite direction.

Error is reported relative to the decoded box's diagonal, so it is scale-free across meshes spanning from
sub-metre props to a 9 km terrain patch.

| Relative error | Meshes |
|---|---|
| **exactly 0** — every one of the six floats bit-identical | **2155 of 2156** |
| ≤ 1e-6 | 2155 of 2156 |
| ≤ 1e-5 | **2156 of 2156** |
| > 1e-3 | **0** |
| worst observed | 2.790e-6, `terrain_g` in `sharedassets10.assets` — the one compressed mesh (§8.3) |

**Bit-identical on 2155 of 2156 is the headline.** Not "close", not "within tolerance": the decoded minimum and
maximum reproduce the stored floats exactly, because they *are* the same float32 values the authoring tool saw.
Meshes with decodable positions: **2156 of 2156**, none skipped.

---

## 8. `m_CompressedMesh` — where public documentation is wrong for this corpus

### 8.1 The correction, recorded in place

An early draft of this document read `m_CompressedMesh` as ten packed vectors plus a `uint32`, with
`PackedFloatVector` as `{uint32 numItems, float range, float start, byte[] data}` and `PackedIntVector` as
`{uint32 numItems, byte[] data, byte bitSize, align}` — the reading a competent implementer would take from
public descriptions of the Unity struct. Empty, that sums to 144 bytes.

**That was wrong, and it was wrong on every mesh in the corpus.** It landed exactly 20 bytes short of the real
`m_LocalAABB`, which the parser then read out of the tail of the preceding block: on the mesh used to find it,
`m_LocalAABB.m_Extent` decoded as `(0, 0, 8.27685e-05)` where `8.27685e-05` is recognisably submesh 0's
*centre.x* — five zero floats too early.

**Why the reasoning failed, which is the part worth recording:** the block is all zeros on 2,155 of the 2,156
meshes, so nothing inside it can be checked by inspection, and a structure description that is *nearly* right
produces a block of the wrong size with no visible symptom at the point of the error. The failure only surfaces
several fields later, disguised as a corrupt array length. This is the mirror image of the trap `05` §6 warns
about: not a hypothesis that fits a sample and breaks on breadth, but one that breaks everywhere while looking
like a different problem.

### 8.2 Measurement one: the block's true size, without reading the block

§3's oracle applies directly. For a single-submesh mesh, `m_LocalAABB` must be bit-identical to submesh 0's own
AABB, so those 24 bytes can be located by exact forward scan from the end of `m_VertexData` — with no
assumption whatsoever about what lies between. Restricting to single-submesh meshes with a non-degenerate box
(a degenerate all-zero box would match anywhere, so those are excluded rather than counted):

| Result | |
|---|---|
| Candidate meshes | 1,720 |
| AABB located by forward scan | **1,719 of 1,720** (the 1 is the compressed mesh, beyond the scan window) |
| Scans matching at more than one offset | **0** |
| Offset of `m_LocalAABB` past the end of `m_VertexData` | **+164, on 1,719 of 1,719 — a single value, no spread** |

164, not 144.

### 8.3 Measurement two: the one compressed mesh, which has real data in every field

**`1 of 2156` meshes in this corpus is compressed** — `terrain_g` in `sharedassets10.assets`,
`m_MeshCompression == 2`. It is the only object where these vectors are not zero, and it settles the structure
outright. Walking it as ten packed vectors then a `uint32`, with a trailing `m_BitSize` byte **on both vector
kinds**:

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

5 × 20 + 5 × 12 + 4 = **164** — which is measurement 8.2's number, arrived at by a completely different route.
Two independent measurements landing on the same value is the falsification test this section rests on.

The walk consumes that mesh's **52,136-byte** block **exactly**, and every count it produces ties to a number
stored elsewhere in the same object, which no wrong reading would arrange:

| Vector | `numItems` | ties to | `bitSize` | `data.size` |
|---|---|---|---|---|
| `Vertices` | 7,311 | = 3 × 2,437, the submesh's `vertexCount` | 16 | 14,622 = ⌈7311 × 16 / 8⌉ |
| `UV` | 4,874 | = 2 × 2,437 | 10 | 6,093 = ⌈4874 × 10 / 8⌉ |
| `Normals` | 4,874 | = 2 × 2,437 (two components; sign carried separately) | 8 | 4,874 |
| `Tangents` | 4,874 | = 2 × 2,437 | 8 | 4,874 |
| `NormalSigns` | 2,437 | = `vertexCount` | 1 | 305 = ⌈2437 / 8⌉ |
| `TangentSigns` | 4,874 | = 2 × 2,437 | 1 | 610 |
| `Triangles` | **13,719** | = the submesh's own `indexCount`, exactly | 12 | 20,579 = ⌈13719 × 12 / 8⌉ |
| `Weights`, `FloatColors`, `BoneIndices` | 0 | — | 0 | 0 |

| Check | Result |
|---|---|
| `Triangles.numItems` == sum of submesh `indexCount` | **1 of 1** |
| `Vertices.numItems` == 3 × sum of submesh `vertexCount` | **1 of 1** |
| every vector: `data.size == ⌈numItems × bitSize / 8⌉` | **1 of 1** |
| block size histogram across the corpus | **164 bytes × 2155**, **52,136 bytes × 1** |
| structural walk's empty-block size == §8.2's independently measured 164 | **2155 of 2155** |

The last row is the one to read twice. §8.2 measured 164 without looking inside the block at all; §8.3 derives
164 from a structure recovered by walking a block whose contents are *not* zero. The tool computes both and
reports their agreement, so the coincidence is checked on every mesh rather than asserted once.

**Values are bit-packed LSB-first**, `bitSize` bits per item, spanning byte boundaries; a float item
dequantises as `start + range × raw / (2^bitSize − 1)`. Decoding positions this way and applying §7's oracle
gives a relative error of **2.790e-6** — consistent with 16-bit quantisation of a 9,600-unit range and
*inconsistent* with any structural error, which would not land inside a quantisation step. §9.2 pins this
down further: an independent reader recovers the same 13,719 indices bit-for-bit, and the same positions to
within a single float32 ULP at the magnitudes involved — 0 of 7,311 values differ by as much as one
quantisation step.

`m_UVInfo` is `5` on the single instance available. **One sample cannot establish a bitfield's meaning**, so it
is `[H]` and left open (§12) — `05` §6's "check whether a field varies before theorising about what its bits
mean" cuts directly against guessing here.

**Honest coverage statement.** 2,155 of 2,156 meshes (99.95 %) use the plain vertex-array representation and
are read by §5's rules. **1** uses the compressed representation and is read by this section's. Both are
decoded and both pass the bounding-box oracle; there is no part of this corpus the format rules above do not
cover.

---

## 9. Cross-check against an independent implementation

§2–§8 stand on corpus-internal evidence alone. This section adds a supplementary oracle: a third-party,
MIT-licensed, public implementation of Unity's own serialization (UnityPy) driven **strictly as a black box** —
run over the same objects, its output compared against this document's decoder's. Its source was not read, and
no layout claim above comes from it; deleting this section would not weaken §2–§8. The provenance basis is
`CONTRIBUTING.md` §2's own distinction, drawn there for a far more sensitive artefact: *"It is a **testing**
asset. Comparing observable behaviour is legitimate. Reading it to find out how to write something is not."*
AssetRipper was deliberately **not** used even as a black box, because it is GPL-3.0 and the product repository
is Apache-2.0.

Both sides reduce a mesh's decoded positions and indices to a 64-bit FNV-1a hash over **raw float32 bits** and
raw index values — an exact comparison with no decimal formatting in the path, and one that keeps geometry in
memory rather than on disk or on this page (`CLAUDE.md` rule 6).

### 9.1 Result, whole corpus **[C]**

| Check | Result |
|---|---|
| `Mesh` objects with a digest row on both sides | **2156 of 2156** |
| Vertex count **and** index count agree | **2156 of 2156** |
| Index hash agrees (bit-exact) | **2156 of 2156** |
| Position hash agrees (bit-exact float32) | **2155 of 2156** |

**A denominator note, because the raw run prints a larger one.** The third-party reader enumerates **2,169**
`Mesh` objects when pointed at `KSP_x64_Data/`, not 2,156, because its directory loader recurses into the
`Resources/` subdirectory; the extra 13 are exactly §9.3's builtin meshes, which are not part of `14`'s
39-file corpus. Every one of the 13 was identified and accounted for rather than left as an unexplained
surplus — restricted to the corpus proper the comparison is 2,156 against 2,156 with nothing unmatched on
either side.

### 9.2 The one disagreement, characterised rather than rounded away

The single position-hash mismatch is `terrain_g` — the compressed mesh of §8.3, and only its positions; its
**13,719 indices agree bit-for-bit**, which independently confirms the `PackedIntVector` bit-unpacking at
`bitSize = 12`. Measuring the position difference directly:

| Measurement | Value |
|---|---|
| Values compared | 7,311 |
| Values differing at all | 6,727 |
| Maximum absolute difference | 4.877e-4, over a stored `range` of 9,600 — **5.08e-8 relative** |
| Values differing by more than one quantisation step (0.1465) | **0 of 7,311** |

Both decoders therefore recover the **same quantised integers** and differ only in the floating-point
association order of the dequantisation. This is a real finding for an implementer: **the dequantisation
expression's evaluation order is not determined by the data**, so bit-exact agreement with any other reader on
compressed positions is neither achievable nor required, and a test suite must compare within a quantisation
step rather than exactly. Nothing structural is in dispute.

### 9.3 Supplementary corpus: Unity's own shipped resource file **[C]**

`KSP_x64_Data/Resources/unity default resources` is a `SerializedFile` outside `14`'s 39-file corpus — Unity's
own engine assets, shipped with the player, not game data. It is **not** counted anywhere above. Running the
same rules over it is a useful generalisation check, because its meshes were authored by a different pipeline:

| Check | Result |
|---|---|
| `Mesh` objects | 13 (153,308 bytes) |
| Parse lands exactly on the object's end | **13 of 13** |
| Submesh tiling / index bounds / stride arithmetic | **13 of 13** each |
| `m_LocalAABB` oracle, bit-identical | **13 of 13** |
| Independent-reader agreement: counts, position hash, index hash | **13 of 13** each |

### 9.4 A by-product: `17` §6's external mesh references, corroborated — **[P]**

`17` §6 observed that some facility `MeshFilter`s reference meshes in *other* files, and hypothesised at `[P]`
that these are engine-builtin primitives, leaving it open because confirming it needs the `SerializedFile`
externals table. The 13 objects in §9.3 make a partial check possible without that table. Across the whole
corpus:

> **Update — the externals table was decoded in parallel with this document, and it settles the facility
> subset against the hypothesis.** `14` §7.17 now specifies the table (1-based indexing, proved by exhaustive
> fit over 13,919 external references), so `14` §8 item 8 is no longer open and the caution below is no longer
> the last word. Resolved, `17` §6's 37 facility references are **4 genuine builtins** (`Sphere` ×3, `Quad`
> ×1, from `Library/unity default resources`) and **33 authored meshes** in `sharedassets0.assets` — including
> `obj_tower` at 165,380 bytes, and a research-complex mesh reused 15 times. `17` §6 records that correction in
> place. **This section's refusal to promote `[P]` to `[C]` on a `pathId` coincidence was therefore not
> excess caution — it was right**, and in the one subset where resolution is now possible the coincidence
> reading turns out to be wrong for 33 of 37. The corpus-wide table below is left exactly as measured, still
> `[P]`, because resolving all 406 through the externals table is now unblocked but has not been run.

| | |
|---|---|
| `MeshFilter` components | 3,480 |
| `m_Mesh` in-file / null / cross-file | 3,040 / 34 / **406** |
| Distinct cross-file `(m_FileID, m_PathID)` pairs | 184 |
| Cross-file references whose `m_PathID` also names a `Mesh` in `unity default resources` | **92 of 406** |

Those 92 land on exactly four of the builtin meshes — `Plane` (66 references), `Sphere` (21), `Cube` (3),
`Quad` (2) — reached through **five different `m_FileID` values** (`2`, `3`, `4`, `5`, `7`), which is what you
would expect if each referencing file's externals table lists the same builtin resource file at a different
index. The builtin file's `Mesh` `pathId`s occupy `10200..10213`, a band no in-file object in this corpus uses.

**This remains `[P]`, not `[C]`**, and the reason is worth stating rather than glossing: a `pathId` coincidence
is not a resolution. Without the externals table, "`m_FileID = 3` means this file" is unproven, and the other
**314 of 406** cross-file references point at low `pathId`s that are ordinary cross-`.assets` references, not
builtins. `05` §6's "stored names may be fossils" warning generalises to stored *ids*: matching numbers are
evidence, not proof.

---

## 10. Worked demonstration: ground-facility geometry **[C]**

The point of this document is that `17` §6's blocker is gone, so here is that claim exercised on named
facility meshes reached exactly as `17` §6 reached them — `MeshFilter.m_Mesh` from the tier prefabs, in
`sharedassets9.assets`. `VABLevel1`'s subtree, for instance, has 14 descendant nodes, 4 `MeshFilter`s and
4 distinct meshes (`VAB_lev1`, `occlusion_vab_main`, `occlusion_vab_base`, `VAB_lev2_groundplane`), all
resolving in-file.

| `Mesh` `m_Name` | `byteSize` | Vertices | Triangles | Submeshes | Stride | Stored box reproduced |
|---|---|---|---|---|---|---|
| `VAB_lev1` | 639,256 | 12,190 | 8,748 | 27 | 48 | **exactly** |
| `VAB_lev3` | 887,396 | 14,446 | 12,875 | 17 | 56 | **exactly** |
| `VAB_lev3_wrecked` | 1,040,120 | 20,025 | 12,981 | 14 | 48 | **exactly** |
| `VAB_lev2_groundplane` | 17,532 | 303 | 429 | 1 | 48 | **exactly** |
| `occlusion_vab_main` | 31,396 | 602 | 348 | 1 | 48 | **exactly** |
| `occlusion_vab_base` | 3,544 | 60 | 42 | 1 | 48 | **exactly** |
| `runway_lev1_polySurface4` | 256,928 | 4,094 | 4,525 | 3 | 56 | **exactly** |
| `runway1` | 16,500 | 294 | 307 | 4 | 48 | **exactly** |
| `launchpad_shoulders` | 20,488 | 390 | 218 | 2 | 48 | **exactly** |
| `launchpad_ramps` | 19,500 | 372 | 198 | 2 | 48 | **exactly** |

"Stored box reproduced **exactly**" means the decoded min/max reproduced all six floats of `m_LocalAABB`
bit-identically — relative error 0.000e+00 in every row, not merely within tolerance.

The resulting dimensions are a sanity check in their own right, and they pass the "is this a building?" test
`17` §5.3 sets up for the space-centre-local frame, where facilities sit on a plateau at `y = 24.8` m: the
tier-1 assembly building's box is 72.6 × 70.4 × 57.7 m and sits centred on its own origin; its wrecked
tier-3 variant is 236 × 90.6 × 224 m; `runway_lev1_polySurface4` is 190 m wide by 2,745 m long by 25 m tall —
a runway-shaped object at runway scale, in metres, in the same frame `17` §5.3 measured. The consecutive
`runway1`…`runway7` segments are each ~37.8 m wide, essentially flat (half-extent in `y` of 2.6e-5 to 5.6e-5 m),
152 m long for the first and 345–369 m for the rest, with `m_LocalAABB` centres marching down the `z` axis
(`+988`, `+740`, `+395`, `+49`, `−296`, `−641`, `−998`) — a runway cut into along-axis tiles. Geometry that
means something, not numbers that merely parse.

---

## 11. What this corpus does **not** exercise

Everything in §2's layout is confirmed *in position* by exact byte consumption on 2156 of 2156 objects. That is
not the same as confirming a section's *internal* layout, which requires it to carry data. Measured directly:

| Layout section | Meshes carrying non-empty content |
|---|---|
| `m_Shapes.vertices` / `.shapes` / `.channels` / `.fullWeights` (blend shapes) | **0** / 0 / 0 / 0 |
| `m_BindPose` — 64-byte matrix stride | **617** |
| `m_BoneNameHashes` | **617** |
| `m_BonesAABB` — 24-byte `MinMaxAABB` stride | **617** |
| `m_VariableBoneCountWeights` | **0** |
| `m_IndexFormat == 1` (32-bit indices) | **0** |
| A submesh with `baseVertex != 0` | **0** |
| A submesh with `topology != 0` | **0** |
| `m_BakedConvexCollisionMesh` | **0** |
| `m_BakedTriangleCollisionMesh` | **0** |
| `m_CompressedMesh` | **1** |
| `m_StreamData.path` non-empty | **103** |
| More than one vertex stream | **617** |

**Read this table as the boundary of the `[C]` claims.** The skinning arrays are genuinely exercised — 617
meshes, three arrays each, and any wrong stride among them would break the exact-consumption result — so their
strides are `[C]`. The blend-shape sub-structure, the 32-bit index path, the `baseVertex` semantics, the
non-triangle topologies and the baked collision blobs are **`[P]`: correct in position, untested in content.**
An implementation that meets this corpus will not exercise them either, but one that loads user-authored or
third-party assets may, and this is where it would break first.

`m_MeshUsageFlags`, `m_MeshMetrics[0..1]`, `m_IsReadable`, `m_KeepVertices` and `m_KeepIndices` are read and
skipped: their positions are confirmed, their meanings are not established here.

`m_BindPose` matrices, bone weights and the skinning transform pipeline are **decoded structurally but not
interpreted** — this document specifies how to *read* a skinned mesh's arrays, not how to *skin* with them.

---

## 12. Open questions

1. **The high nibble of `ChannelInfo.dimension`.** Non-zero on 103 of 9,643 channel entries, always value `3`,
   always the `Normal` slot, always on an externally streamed mesh. The correlation with streaming is exact,
   which is suggestive, but 103 instances of a single value cannot separate "a streaming-related flag" from "a
   normals-specific flag" from "a coincidence of one authoring path". *What would settle it:* a corpus with a
   second value, or a mesh where the two conditions come apart — neither exists here. A loader must mask to the
   low nibble (proven necessary in §5) and carry the high nibble through unmodified.

2. **`m_CompressedMesh.m_UVInfo`.** One instance, value `5`. Presumably a bitfield describing which UV channels
   the packed `UV` vector holds and at what dimension, but `05` §6 is explicit that a field observed once must
   not have its bits theorised about. *What would settle it:* more compressed meshes — which this install does
   not contain. Data analysis cannot close this; it needs a different corpus.

3. **`SubMesh.baseVertex` semantics.** 0 on all 3,472 submeshes, so whether it is added to stored indices at
   draw time is undetermined. §4 shows indices are absolute within the mesh *in this corpus*, which is exactly
   what `baseVertex == 0` predicts under either reading. *What would settle it:* a mesh with a non-zero
   `baseVertex` (none here), or behavioural observation.

4. **Blend-shape sub-structure.** The four arrays are always empty (§11), so the 40-byte `BlendShapeVertex` and
   12-byte `MeshBlendShape` strides and the channel record's string-then-12-bytes shape are `[P]`. *What would
   settle it:* an asset with blend shapes; none is shipped.

5. **32-bit index buffers.** `m_IndexFormat` is `0` on 2156 of 2156. The `== 1` branch is `[P]`: it is the
   reading under which `m_IndexBuffer.size` stays a byte count and `firstByte` stays a byte offset, which is
   self-consistent, but it is untested. *What would settle it:* a mesh above 65,535 vertices; the largest here
   is well below that.

6. **Baked collision blobs.** Both arrays are empty on 2156 of 2156, so the format has no content to inspect
   and this document says nothing about it beyond its position. Colliders in this corpus reference meshes
   (`17` §8.3); the physics engine's cooked representation is simply not shipped.

7. **`m_BindPose` element order.** The 64-byte stride is `[C]` (617 meshes, exact consumption), but whether
   each matrix is stored row-major or column-major is **not** determined: this document decodes skinning
   arrays structurally and never multiplies by one, so no corpus check discriminates. *What would settle it:*
   composing a bind pose against the `Transform` chain of the same mesh's bone hierarchy (`14` §7.9) and
   requiring the result to land on the mesh's own `m_LocalAABB` — the same oracle §7 uses, applied one level
   up. That is a well-defined next measurement, not a design decision.
   **Closed 2026-10-18 for the crew figure (`30` §3, plan 348) and checked again on the facility flags (`17` §8.5, plan 398): row-major, the translation in the last column.** The facility prefabs'
   rest hierarchy is not their bind pose, so that oracle cannot be run on them; the matrices are rigid and their translation reaches the bone on 128 of 128 bones.

8. **Which file each cross-file `m_MeshFilter.m_Mesh` reference resolves to.** §9.4 narrows 92 of 406 to
   builtin primitives by `pathId` coincidence, at `[P]`. *What would settle it:* the `SerializedFile`
   externals table — **which has since been decoded** (`14` §7.17), closing `14` §8 item 8 and, with it, `17`
   §6/§10's corresponding items, where resolution refuted the builtin reading for 33 of the 37 facility
   references. Running the same resolution across all **406** corpus-wide references is now an unblocked and
   purely mechanical follow-up: join each `(m_FileID, m_PathID)` to its file's externals entry and read the
   target's `m_Name`. Expect it to reclassify a substantial share of the 92, on the facility precedent.

---

## 13. Measurements

All regenerable with the committed tooling (§14) against a reference install.

| Measurement | Value |
|---|---|
| `SerializedFile`s scanned | 39 |
| `Mesh` objects (`classId 43`) | **2,156**, 96,763,236 bytes |
| Files containing at least one `Mesh` | 19 of 39 |
| Largest holding: `sharedassets9.assets` | 1,162 objects, 63,787,224 bytes (matches `17` §6 exactly) |
| Parses without a structural error | **2,156 of 2,156** |
| Parse ends exactly on the object's end (slop histogram single-bucket at 0) | **2,156 of 2,156** |
| Total vertices / triangles decoded | 1,954,997 / 1,973,586 |
| Submeshes | 3,472, all `topology == 0`, all `baseVertex == 0` |
| Union of submesh AABBs reproduces `m_LocalAABB` | **2,156 of 2,156** |
| Submesh vertex ranges cover `[0, m_VertexCount)` | **2,155 of 2,155** |
| Submeshes tile the index buffer exactly | **2,155 of 2,155** |
| `indexCount % 3 == 0` on triangle submeshes | **2,156 of 2,156** |
| Every index `< m_VertexCount` | **2,155 of 2,155** |
| Every index inside its own submesh's vertex window | **2,155 of 2,155** |
| Predicted vertex-block length == stored, exactly | **2,155 of 2,155** |
| Streamed meshes: file exists / bounds ok / size exact | **103 / 103 / 103 of 103** |
| `m_LocalAABB` oracle bit-identical | **2,155 of 2,156** |
| `m_LocalAABB` oracle within 1e-5 relative | **2,156 of 2,156** |
| `m_MeshCompression` histogram | `0` × 2,155 ; `2` × 1 |
| `m_CompressedMesh` block size histogram | 164 B × 2,155 ; 52,136 B × 1 |
| Structural walk's empty-block size == `meshgap`'s independently measured 164 | **2,155 of 2,155** |
| `meshgap`: `m_LocalAABB` offset past `m_VertexData`, single-submesh meshes | **+164 on 1,719 of 1,719**, 0 ambiguous |
| `m_IndexFormat` histogram | `0` (16-bit) × 2,156 |
| Channel entries with non-zero dimension-byte high nibble | 103 of 9,643 |
| Independent-reader agreement: counts / indices / positions | **2,156 / 2,156 / 2,155 of 2,156** |
| Supplementary corpus (`unity default resources`): all checks | **13 of 13** |
| **Unexplained anomalies** | **0** |

---

## 14. Tooling

Modes added to `analysis-tools/assetprobe` for this document, one small file (`Mesh.cs`) plus dispatch, per the
house convention of many single-purpose modes over one monolith (`05` §7). The corpus path is always the first
argument; no install path is hardcoded anywhere (`CONTRIBUTING.md` §4).

```bash
# corpus-wide validation -- every number in §13
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-dir> mesh

# per-mesh field dump and bbox oracle for named meshes -- §10's table
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-dir> meshone sharedassets9.assets VAB_lev

# §8.2's oracle: locate m_LocalAABB without parsing the block before it
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-dir> meshgap [maxScanBytes]

# §9.4: cross-file m_Mesh references, optionally compared against a candidate target file's own pathIds
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-dir> meshextern "<...>/Resources/unity default resources"

# §9's A/B: emit per-mesh digests, then compare against an independent reader
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-dir> meshdigest > digest.tsv
python analysis-tools/meshcrosscheck.py <KSP_x64_Data-dir> digest.tsv
```

`meshcrosscheck.py` needs UnityPy in the active environment; install it **outside** the repository. It reduces
both decoders' output to hashes in memory and prints only counts and agreement statistics.

**No mode writes geometry anywhere**, and no geometry appears in this document beyond counts, bounding-box
dimensions and the summary statistics above — `CLAUDE.md` rule 6 forbids redistributing game content in any
form, and an extracted mesh is game content. Both constraints are deliberate design points of the tooling, not
incidental.
