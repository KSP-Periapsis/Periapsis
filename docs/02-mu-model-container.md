# The `.mu` Model Container Format

**Status:** draft 9 — every chunk type in the corpus is decoded; object chunk-list termination (§8.9) plus
mesh-layout corrections from a clean-room reimplementation (§8.2, §8.5, G10–G12) yield **701 of 702 files
(99.9%) byte-exact** under that reader (was 690/702 under the earlier muprobe residual set). Container
framing, header, materials, textures, meshes, animation, skinning and per-vertex arrays all confirmed; tag 8
is variable-length (§8.8.1). File-level **tag 12 is optional** (§5.4). Outstanding: **one** residual file
(`decouplerRadialHDM.mu`, 28-byte gap — §8.9); true parent/child depth for naked continuations still
spot-checked not proven; 13 old shader indices unmapped; tag 8 flag semantics and mesh-header `13` unknown.
**Derived from:** the shipped binary model files only (`GameData/**/*.mu`, 702 files, Steam build 03190).
Draft 9 mesh corrections (multi-submesh index markers, mesh sub-tag 20 = bone-weight payload, zero-vertex
sub-tag 20) were independently rediscovered by a clean-room implementer using only prior drafts of this
document (`clean-room-implement` Round 3) and re-checked against the corpus evidence cited in §8.2 / §8.5.
**Deliberately not consulted:** the game's own model reader. Everything below was obtained by reading the
binary corpus (or by clean-room reimplementation against that corpus). Claims are labelled by confidence;
undecoded regions are named in §10 rather than filled in by guesswork.

Confidence labels used throughout:

- **[C]** confirmed — verified across the corpus or by unambiguous structural evidence
- **[P]** probable — consistent with all observed data, single plausible reading, not exhaustively verified
- **[H]** hypothesis — fits the samples examined, needs verification

---

## 1. Role

`.mu` is the original game's own model container. It holds a transform hierarchy, mesh geometry, materials, texture
references, colliders, particle emitters, and animation data in a single binary file. Part definitions
reference it by the `mesh` key (filename, relative to the part's directory) or the `MODEL/model` key (a
`GameData`-rooted extensionless path) described in document 01.

702 files ship with the base game plus Making History. Sizes run from 547 bytes to 2.1 MB, median 46 KB.

---

## 2. Primitive encodings **[C]**

| Type | Encoding |
|---|---|
| integer | unsigned 32-bit, little-endian |
| float | IEEE-754 single, little-endian |
| string | length-prefixed, ASCII payload, no terminator |

Strings use a **7-bit-encoded variable-length integer prefix** — the low seven bits of each prefix byte
carry length data and the high bit signals continuation. This is the .NET `BinaryWriter.Write(string)` /
`BinaryReader.ReadString` convention. Every string in the shipped corpus is short enough to use a
single-byte prefix, so a one-byte length works in practice, but the multi-byte form must be implemented for
robustness against long strings in modded content.

No alignment or padding is applied anywhere. Strings break four-byte alignment freely, so the file must be
read as a byte stream and cannot be interpreted by fixed-stride scanning.

---

## 3. File header **[C]**

```
magic    : uint32   always 76543 (0x00012AFF)
version  : uint32
name     : string
```

Magic is **constant across all 702 files** with no exceptions.

Six format versions ship simultaneously in a single stock install:

| Version | Files | Notes |
|---|---|---|
| 0 | 6 | oldest surviving assets |
| 1 | 64 | |
| 2 | 31 | |
| 3 | 159 | |
| 4 | 155 | shader referenced by name (§7) |
| 5 | 287 | shader referenced by name (§7) |

A loader must handle **all six**; there is no migration and no single-version subset that covers the game.
This is the format's most important practical property, and the one most likely to be underestimated: the
version field is not vestigial.

---

## 4. Object records **[C]**

Immediately after the header comes the root object. An object record is:

```
name       : string
transform  : 10 floats
chunks     : chunk*
```

The transform is **[C]**:

| Field | Floats | Notes |
|---|---|---|
| position | 3 | local to parent |
| rotation | 4 | quaternion; identity observed as `0,0,0,1`, so ordering is x,y,z,w |
| scale | 3 | local |

Verified on a unit cube whose root transform reads exactly `(0,0,0) (0,0,0,1) (1,1,1)`.

Chunks are introduced by a `uint32` tag. Tag numbering is **shared across all format versions**; what the
version field selects is chunk *payload layout* (§6).

---

## 5. Confirmed chunk types

### 5.1 Tag 24 — GameObject properties **[C]**

```
tag    : string     Unity GameObject tag
layer  : uint32     Unity layer index
```

Appears exactly once per object, immediately after the transform, in every version examined. The tag string
vocabulary across the whole corpus is small:

| Occurrences | Tag |
|---|---|
| 6009 | `Untagged` |
| 57 | `Ladder` |
| 3 | `icon` |

`Ladder` is load-bearing gameplay data — it is how climbable geometry is identified — so a loader must
preserve tag strings rather than discard them as editor metadata. Note the lowercase `icon`, which does not
match Unity's built-in `Icon`; case must be preserved verbatim.

Observed layer values include 0 and 1 (Unity's `Default` and `TransparentFX`) and 21. Layer assignment is
meaningful for FX objects and for rendering-order behaviour.

### 5.2 Tag 0 — child object **[C]**

Payload is a complete object record (§4), recursively. This is how the hierarchy is expressed.

### 5.3 Tag 10 — material table **[C]**

```
count      : uint32
materials  : material[count]
```

Appears at **file level**, after the object tree (not inside an object’s chunk list). Materials are
referenced by index from renderer chunks, so **order within the table is significant**.

### 5.4 Tag 12 — texture table **[C]**

```
count     : uint32
textures  : texture[count]
```

Also **file level**, after the object tree. Each entry is a filename string followed by a `uint32`
**[P — narrowed]**. It is `0` for 1271 of 1341 texture references and `1` for the other 70.
Cross-referenced against which material property (§7.1) actually binds each texture by index, in the 396
files where that link could be verified end to end: every one of 904 checked property-bound texture
references (`_MainTex`, `_BumpMap`, `_Emissive`, `_SpecMap`, `_LightMap`) points at a trailer-`0` entry,
and not one texture confirmed unreferenced by any property in that same set was ever anything but
trailer-`0` either. In short, **every texture this method could confirm as either bound or unbound came
back consistent with "trailer `1` = not referenced by this file's own material property list"** — though
coverage tops out around two-thirds of the corpus (older-scheme materials, versions 0–3, use a different
fixed-index-per-shader layout not cross-referenced here), so this is evidence for the reading, not full
corpus proof. A same-file-name heuristic check (does the filename look like a normal map — `normal`,
`nrm`, `_n.`, `_n_`) is a much weaker, noisier signal on its own (37% of trailer-`1` names match vs 19% of
trailer-`0` names — real but not remotely decisive, since generic sequential names like `model001.mbm`
dominate both groups) and was superseded by the property-binding check above. A plausible reading tying the
two observations together: some shaders locate their normal map by filename convention rather than by an
explicit material property, so a normal map can be `1` (never property-bound) while still being a normal map
by name — not confirmed, since this was not verified against shader source, only against this file format's
own data per the provenance policy (`00` §1.3).

#### File-level table presence and order **[C]**

| Fact | Rule |
|---|---|
| Tag 12 is **optional** | Some stock files have **no** texture table at all (e.g. certain `OverlayMasks/*` helpers, flag mesh helpers, `PotatoComet/Cube.mu`). That means **zero** texture references for the file — **not** a parse error. |
| `count = 0` | Legal if a tag-12 chunk is present with an empty list; same meaning as “no references.” |
| Tag 10 is usual but not a substitute for tag 12 | Materials without a texture table are still valid geometry/material definitions. |
| Order of tag 10 vs tag 12 | In the common case both appear after the object tree with **tag 10 then tag 12**, and the texture table **ends at EOF** (usable as an independent oracle — §10 method note). A loader must not require a fixed interleaving inside the object tree. If only one of the two tables is present, accept the file. |
| Independent extract | Because a well-formed tag-12 payload (when present) runs to EOF, a reader may validate or recover the texture list by fitting `count` + entries to the file end even when a full object walk stalls on residual edge cases (§8.9). That is a recovery tactic, not a substitute for a correct walk in a production loader. |

Filenames are relative to the model's own directory (and may include subdirectories — see `03` §3.1).
Extensions referenced across the corpus:

| References | Extension |
|---|---|
| 714 | `.mbm` |
| 393 | `.png` |
| 234 | `.tga` |

**These extensions are advisory and usually wrong.** Only 19 of 1341 texture references resolve by their
literal stored filename; the rest resolve only after substituting a different extension, overwhelmingly
`.dds`. See document 03 §3 for the resolution rule, which is blocking work for any loader.

---

## 6. Tag numbering is shared across versions **[C — corrects an earlier draft]**

An earlier draft of this document claimed, at confidence `[C]`, that chunk tag numbering shifted between
format versions, on the evidence that different tags appeared to introduce mesh data in different files.
**That was wrong.** It was an artefact of sampling a handful of files and reading whichever tag happened to
come first in each.

A corpus-wide scan of the tag following each object's tag-24 chunk shows the same vocabulary in every
version, with tag 7 dominant throughout:

| Version | tag 7 | tag 0 | tag 25 | tag 1 | tag 28 | others present |
|---|---|---|---|---|---|---|
| 0 | 29 | 8 | 2 | 3 | 6 | 2, 9, 27 |
| 1 | 259 | 93 | 37 | 20 | 19 | 2, 23, 27 |
| 2 | 78 | 41 | 22 | 11 | 21 | 2, 23, 26 |
| 3 | 551 | 202 | 219 | 59 | 133 | 2, 9, 23, 27, 30, 31 |
| 4 | 323 | 185 | 110 | 93 | 41 | 2, 9, 23, 26, 27, 29, 30, 31 |
| 5 | 1257 | 668 | 677 | 482 | — | — |

The tag vocabulary visible in *this* position is a single set: **0, 1, 2, 7, 9, 10, 12, 23, 24, 25, 26, 27,
28, 29, 30, 31**.

**⚠ That is a lower bound, not an enumeration.** This scan only samples the tag immediately following a
tag-24 chunk. Tags **8**, **22** and **32** exist and were missed by it entirely, because they only ever
appear *after another chunk* — tag 22 follows a mesh in 2097 objects, and tag 8 (the renderer) follows tag 22. Any tag reachable only mid-object is
invisible to a scan anchored on one position, so the complete enumeration will come from the exhaustive
loader (§10 item 2), not from this table.

**What the version field actually selects is payload layout, not tag identity.** The one confirmed instance
is the material record (§7): versions 0–3 encode the shader as an integer index, versions 4–5 as a name
string. This was validated across the whole corpus — 258 files parse under the index scheme and 391 under
the named scheme, with the split falling exactly on the version boundary and no file parsing under both.

### 6.1 Measured chunk sizes **[P]**

Object records are locatable by a strong signature — a name string, 40 bytes of transform floats where the
quaternion components lie within ±1.01, then literal `24`, a tag string, and a layer below 32. This locates
**5613 objects** across the corpus and partitions the object tree into chunk spans, whose lengths give
payload sizes:

| Tag | Total chunk size incl. tag | Confidence |
|---|---|---|
| 0 | exactly 4 bytes, **1055 of 1055 occurrences** | **[C]** — payload is the child object itself, which begins immediately |
| 23 | 48 (72 of 83) | [P] |
| 26 | 29 (34 of 55) | [P] — odd size, so contains a string |
| 27 | 37 (44 of 69) | [P] — contains a string |
| 29 | 84 (7 of 12) | [P] |
| 30 | 53 (64 of 86) | [P] — contains a string |
| 31 | 298 (18 of 24) | [P] — large fixed struct, consistent with a particle emitter |
| 1 | 8 (481), 12 (106), 16 (29) | [P] — small counted list, `4 + n×4` |
| 7, 25 | highly variable, large | mesh data (§8) |
| 9 | very large (11 KB – 150 KB) | animation clips |

The tag-0 result is worth stating separately: a span length of exactly 4 in every one of 1055 occurrences is
not a statistical tendency, it is a structural certainty, and it independently validates the
object-header signature used to derive the whole table.

---

## 7. Material records

### 7.1 Versions 4 and 5 — named shader with property list **[C]**

```
name          : string
shaderName    : string
propertyCount : uint32
properties    : property[propertyCount]
```

A property is a name string followed by a type tag and a type-dependent payload:

| Type tag | Payload | Interpretation |
|---|---|---|
| 0 | 4 floats | colour (RGBA) **[C]** |
| 2 | 1 float | scalar, int/enum-flavoured **[P]** — see below |
| 3 | 1 float | scalar **[C]** |
| 4 | uint32 + 2 floats + 2 floats | texture index, then scale and offset **[P]** |

Verified end to end on `Triangle0.mu`, whose material declares nine properties (`_MainTex`, `_BumpMap`,
`_Color`, `_Opacity`, `_RimFalloff`, `_RimColor`, `_TemperatureColor`, `_BurnColor`,
`_UnderwaterFogFactor`) and whose declared `propertyCount` is exactly 9, with texture indices 0 and 1
resolving against a two-entry texture table.

**Type tag 2 occurs 5 times corpus-wide, always on `_FresnelInvert` (once, `KSP/Alpha/Translucent`) or
`_SmoothnessTextureChannel` (four times, Unity's built-in `Standard` shader).** Its payload size was
measured, not assumed: scanning forward from each occurrence for the next byte position that looks like a
plausible property-name string lands at exactly **4 bytes** in all 5 cases — the same payload size as type
3. Both source properties are int/enum-flavoured in Unity's own shader system (`_SmoothnessTextureChannel`
is a `[Enum]` property; `_FresnelInvert` reads as a boolean toggle) despite ShaderLab always storing numeric
properties as a 4-byte float underneath, which is consistent with type 2 being "type 3's payload shape,
tagged for the editor as an int/bool/enum rather than a continuous slider" rather than a structurally
different encoding. Not confirmed against the game's own shader source, per the provenance policy (`00`
§1.3) — inferred from payload size and property-name semantics on the shipped data only.

**Type tag 1 never occurs anywhere in the corpus** — searched across every version-4/5 material property
list found. The earlier "most likely vector or matrix" guess for tags 1 and 2 was speculative and, for tag
1, unconfirmable one way or the other from this corpus; for tag 2 it's now superseded by the measurement
above.

### 7.2 Versions 0 through 3 — shader index **[C]**

Older material records carry a `uint32` shader index where newer ones carry a shader name string, followed by
a fixed payload whose size depends on the index rather than a counted property list. **The version boundary
is exactly 3/4** — all 258 files at versions 0–3 use the index scheme, all 391 parseable files at versions
4–5 use the named scheme.

Payload size is **single-valued per index** across the corpus, which confirms the layout is fixed per shader:

| Index | Payload | Values | Occurrences | Sample material names |
|---|---|---|---|---|
| 1 | 20 B | 5 | 124 | `linearDisplay`, `squareButton`, `circularButton` |
| 2 | 40 B | 10 | 95 | `heading`, `navSphere`, `switchGuard` |
| 3 | 40 B | 10 | 28 | `interior`, `Internal Consoles`, `ASAS` |
| 4 | 60 B | 15 | 36 | `3ArmDial`, `throttle`, `ksp_l_cupola_internal_mat` |
| 5 | 56 B | 14 | 11 | `buttonOn`, `indicatorGreen`, `indicatorOrange` |
| 6 | 76 B | 19 | 19 | `CircularIntakes`, `RampIntake`, `AeroSpike` |
| 7 | 96 B | 24 | 8 | `sasmodule`, `NTR`, `Size3AdvancedEngine` |
| 8 | 24 B | 6 | 5 | `kerbalchair`, `two_nozzle_rocket` |
| 9 | 44 B | 11 | 1 | `assets` |
| 10 | 20 B | 5 | 6 | `Windows Transparent`, `GlassMK3CC`, `flagDecal` |
| 11 | 44 B | 11 | 6 | `window`, `MPL_Glass` |
| 12 | 36 B | 9 | 18 | `ProgradeVector`, `RetrogradeWaypoint` |
| 13 | 36 B | 9 | 4 | `light`, `PlaceholderIVA`, `glow` |
| 15 | 40 B | 10 | 10 | `rocketplume`, `shockDiamond`, `fireball` |

Index 14 does not occur.

**Index 15 is decoded completely [C]**, by reading its bytes directly: a texture slot (index, then 2-float
scale, then 2-float offset), then an RGBA colour, then one scalar — 10 values, 40 bytes. That property
signature (one texture, one colour, one scalar) matches `KSP/Particles/Additive` exactly, and index 15's
materials are all engine plume and fireball effects, so **index 15 ↔ `KSP/Particles/Additive` [P, strong]**.

The same correlation method — match a payload signature against the property sets of the 27 named shaders in
§9, and cross-check against the material names — is the route to the rest of the table. It was not carried
through for the other 13 indices, so those remain mapped by size only, not by name.

---

## 8. Mesh payload **[C, largely solved]**

### 8.1 Header

Measured across **all 2131 tag-7 chunks in the corpus**:

```
[7]              mesh chunk tag
[13]             constant — 2131 of 2131
[vertexCount]    580 distinct values
[submeshCount]   1 for almost all meshes; 2 for a small multi-submesh set
[14]             constant — 2131 of 2131  (first sub-array tag when present)
```

Both `13` and `14` are **invariant across every mesh in the game**, which rules out the earlier draft's
guess that one of them was a vertex channel mask — a mask would vary with channel content. `14` is in fact
the first *sub-array tag* (§8.2); `13` remains unexplained but is structurally inert.

An earlier draft speculated a 14-float fixed stride. Testing strides of 10 through 18 floats against the
requirement that index arrays follow and all indices fall below `vertexCount`, **no fixed stride fits**: the
best (13 floats) validates only 709 of 2124 meshes and leaves inconsistent remainders. The layout is not a
flat stride — it is a tagged sub-array stream (§8.2), and because the arrays are individually optional, no
single stride could ever have fitted.

### 8.2 The payload is a tagged sub-array stream **[C]**

```
[7]  mesh chunk tag
[13] constant
[vertexCount]
[submeshCount]
     sub-arrays, each:  [tag] + payload (see table; depends on vertexCount)
     // until the index section begins
[19] first submesh index marker
     [ indexCount:uint32 ][ indices:uint32[indexCount] ]
     // if submeshCount > 1, each further submesh is introduced by another [19]:
[19] [ indexCount ][ indices ]   // submesh 1
…
```

| Sub-tag | Payload when `vertexCount > 0` | Content |
|---|---|---|
| 14 | `vertexCount × 3` floats | positions — **always present** on normal meshes |
| 15 | `vertexCount × 2` floats | primary UV |
| 16 | `vertexCount × 2` floats | secondary UV |
| 17 | `vertexCount × 3` floats | **normals** (§8.3) |
| 18 | `vertexCount × 4` floats | **tangents** (§8.3) |
| 20 | **same layout as tag-9 bone weights** (§8.2.2) | skin weights + bind data on a few meshes **[C]** |

**Every array except positions is optional** on ordinary meshes. Observed float-array chains (pre-sub-tag-20
era census; still descriptive for the majority):

| Chain | Meshes |
|---|---|
| `14, 15, 17, 18` | 1987 |
| `14, 15, 17` | 69 — no tangents |
| `14, 15, 16, 17, 18` | 61 — with secondary UV |
| `14, 17, 18` | 3 — no UV at all |
| `14, 15, 16, 17` | 1 |

**An earlier draft of this section claimed 2121 of 2131 mesh chunks parse (99.5%), with 10 failures
including “undecoded sub-tag 20” and “invalid index counts.” That was incomplete.** Multi-submesh index
layout (§8.5) and sub-tag 20 (§8.2.2) account for those failures. A clean-room reader implementing the
corrected rules reports whole-file byte-exact parse of **701 of 702** models; the remaining file is not a
mesh-layout failure (§8.9).

### 8.2.1 Correction: an earlier draft had the component counts wrong

The previous draft read sub-array 17 as **4** components and concluded that no normal array existed. That was
wrong, and instructive: the chain's *start* had been verified but the *component count* of its last array
never had. Reading 17 as 4-wide overran by one float per vertex, which swallowed sub-array 18 entirely,
misaligned every statistic computed from it, and made the index arrays unfindable — the failure mode was
**2097 of 2124 meshes reporting an invalid index count**, which is what exposed the error.

The lesson generalises: verifying where an array *begins* says nothing about where it *ends*. Both boundaries
need independent evidence.

### 8.2.2 Mesh sub-tag 20 — bone-weight block, not vertex colour **[C]**

**Earlier drafts [H]:** one non-empty occurrence corpus-wide, “plausibly vertex colour.” **That was wrong.**

On meshes that carry a non-empty sub-tag 20 (confirmed on `TriBitDrill.mu` and consistent with the skinned
layout), the payload after the tag is **the same composition as inside tag 9 after its embedded mesh
sub-arrays** (§8.12):

```
[20]
  vertexCount × 32 bytes     bone weights — 4 float weights + 4 int32 bone indices
  uint32 = 21                constant (purpose unknown; same as tag 9)
  uint32 = boneCount
  boneCount × 64 bytes       bind-pose 4×4 matrices
```

**Evidence [C]:** distance from tag 20 to the first index marker `19` closes exactly under that formula;
weights are often (1,0,0,0) on bone 0 for simple cases; trailing `21` / `boneCount` / matrices then `[19]`.

**Zero-vertex special case [C]:** a mesh with `vertexCount = 0` may still list sub-tag **20 as a tag only**
(no 32-byte-per-vertex block, no `21`/bind-pose trailer). Example pattern on an early stub mesh inside
`mk2CockpitStandardInternal`: sub-tags including `20` then immediately `[19]` with `indexCount = 0`,
optionally followed by object-level tag 32. **If `vertexCount = 0`, do not consume a bone-weight trailer
after seeing tag 20** — only the tag word is present.

This is the same numeric tag as tag 9’s *internal* sub-tag 20, reused on some non-tag-9 meshes that still
carry skinning data.

### 8.3 Normals and tangents, confirmed by the mesh's own geometry **[C]**

The mesh is its own oracle. Face normals were computed from each mesh's positions and indices — data already
in the file, independent of the arrays under test — and compared against arrays 17 and 18:

| Array | Samples | mean \|dot(face normal)\| | Unit-length | \|w\| = 1 | Conclusion |
|---|---|---|---|---|---|
| **17** | 90,373 | **0.9884** | 100% | — | **normals** — parallel to the surface normal |
| **18** | 87,886 | **0.0414** | 100% | **87,886 / 87,886** | **tangents** — perpendicular to the normal |

The histogram for array 17 places 87,876 of 90,373 samples in the top two buckets (\|dot\| ≥ 0.8); array 18
places 76,873 of 87,886 in the lowest bucket (\|dot\| ≤ 0.1). Parallel and perpendicular respectively, which
is exactly the definition of the two quantities.

The fourth component of array 18 is ±1 in **100%** of samples — Unity's bitangent-sign convention for
`Vector4` tangents. The earlier draft measured 15.9% for this figure; that was entirely an artefact of the
misalignment described in §8.2.1, and its disagreement with the tangent reading was the clue that something
was wrong rather than evidence about the format.

**Consequence for a renderer:** normals and tangents are both stored. Neither needs synthesising, except for
the 69 meshes lacking tangents and the 3 lacking UVs.

### 8.4 Array identification by value statistics **[C]**

Independent corroboration from value distributions, sampling every mesh:

| Sub-tag | Value range | In [0,1] | Identification |
|---|---|---|---|
| 14 | −92.1 … 61.1 | 38.6% | positions — model-space, unbounded magnitude |
| 15 | −1.05 … 1.59 | **99.7%** | primary UV |
| 16 | −0.5 … 1.59 | **98.0%** | secondary UV — rare, consistent with lightmap UVs |

Tag 15 being 99.7% inside the unit square settles it as a UV set beyond reasonable doubt, and pins its
component count at 2 — which is what makes the rest of the chain land correctly.

### 8.5 Indices **[C]**

The index section begins with sub-tag **19**. For **`submeshCount == 1`** (the vast majority):

```
[19] [ indexCount:uint32 ][ indices:uint32[indexCount] ]
```

For **`submeshCount > 1`**, **each submesh is introduced by its own `19` marker** — not a bare run of
counts after a single marker:

```
[19] [ indexCount0 ][ indices0 ]
[19] [ indexCount1 ][ indices1 ]
// … submeshCount times
```

**Earlier drafts stated** `submeshCount × [ indexCount, indices ]` **after one `[19]`.** That reading fits
only single-submesh meshes. On multi-submesh meshes (e.g. `LV-T91.mu`, `Size1_5_Tank_05.mu`,
`landerCabinSmallInternal` assets), the second “count” under the old reading is the literal tag value
**19**, which is not divisible by 3 and desynchronises the parse. With a repeated `[19]` before each
submesh, second (and later) counts are valid triangle multiples and the next object-level tag (often 22)
lands correctly.

Index counts are multiples of 3 when `vertexCount > 0` and non-empty; every index is below `vertexCount`
when there are vertices — the self-check that made the single-submesh parse trustworthy still applies per
submesh.

`submeshCount` is 1 for almost all meshes; a small number use 2 (or more). Treat the header field as
authoritative and always emit/consume `submeshCount` marker–blocks.

### 8.6 What follows a mesh **[C]**

With the mesh chunk's exact extent known, what follows it is directly readable rather than inferred. In
**2097 of 2121** mesh-bearing objects the next tag is **22**; in 24 it is **32**. No mesh chunk ends exactly
at an object boundary, so a mesh is never the last thing in an object.

Tag 22 turned out to be a 4-byte payload-less marker rather than the renderer — see §8.8, which supersedes an
earlier reading of this section. The renderer is **tag 8**, and it follows tag 22.

**Tags 8, 22 and 32 do not appear in the §6 vocabulary table**, because that scan only sampled the tag
immediately following a tag-24 chunk and none of these occupy that position. That table is a lower bound, not
an enumeration — a caveat applying to any tag reachable only after another chunk.

### 8.7 Tag 25 — a wrapper carrying an embedded mesh **[C]**

Tag 25 occurs 1006 times, comparable in frequency to tag 7, and was previously the largest undecoded
component in the format. It is a thin wrapper:

```
[25]
  byte, byte          two flags
  [13][vertexCount][submeshCount][14] ... exactly the tag-7 mesh layout (§8.2)
```

**Evidence.** The mesh constants `13` and `14` appear at a 2-byte offset from where a bare mesh would place
them — matched in **1006 of 1006** chunks — and under that reading **1005 of 1006 parse completely**
(99.9%), with a single index-count failure.

The misalignment is what originally disguised this chunk: sampling its payload as aligned `uint32`s produced
values like `852224` and `917504`, which are simply `13` and `14` read two bytes early. **A field whose value
distribution looks arbitrary but whose top values are few and stable is a misalignment signature, not a
data signature.**

Observed flag-byte pairs: `(0,1)` ×972, `(0,0)` ×32, `(1,1)` ×2.

Embedded meshes are small — vertex counts of 8, 24, 72, 30, 40, 18, 50, 26, 20, 44 dominate — and **278 of
them carry no UV array at all** (chain `14,17,18`), versus 705 with UVs. Small, frequently UV-less geometry
attached alongside a render mesh is the profile of **collision geometry [P]**; the two flag bytes would then
plausibly be convexity and trigger. Not confirmed, and the presence of normals and tangents on most of them
is mildly against a pure-collider reading.

Colliders also appear elsewhere as a `uint32` then two float-triples reading as trigger flag, size, and
centre; on the unit cube these are exactly `(1,1,1)` and `(0,0,0)`.

### 8.8 The chunk size table **[C — supersedes an earlier draft of this section]**

An earlier draft of this section described tag 22 as an 18-byte renderer with a trailing run of `uint32`
values equal to `1`, and could not explain the run. **Both readings were wrong, and one insight fixed
everything:**

> **Runs of `01 00 00 00` are not payload. They are sequences of tag-1 chunks** — tag 1 being a 4-byte,
> payload-less marker. Every chunk that appeared to end in a run of `1`s was in fact a shorter chunk
> followed by several tag-1 chunks.

That single correction reduced tag 22 from 18 bytes to **4**, revealed **tag 8** as the actual renderer, and
made every "size = base + 4k" distribution collapse to a fixed base. Confirmed by context: the bytes
following a tag-22 chunk are `07 00 00 00 0D 00 00 00 …` — a mesh chunk, so tag 22 has no payload at all.

| Tag | Size | Content |
|---|---|---|
| 0 | 4 | child-object marker; an object record follows |
| 1 | 4 | payload-less marker |
| 22 | 4 | payload-less marker |
| 8 | variable | **renderer** — see §8.8.1, corrects an earlier draft's fixed-14-byte claim |
| 24 | variable | tag string + layer `uint32` (§5.1) |
| 23 | 40 | `uint32`, six floats, `0xFFFFFFFF`, float |
| 26 | 21 | byte then four floats |
| 27 | 29 | byte then six values |
| 28 | 29 | byte then six values |
| 29 | 84 | |
| 30 | 49 | |
| 31 | 298 | particle emitter |
| 7 | computed | mesh (§8.2) |
| 25 | computed | wrapper + embedded mesh (§8.7) |
| 2 | variable | **animation** (§8.10) |
| 9, 32 | variable | undecoded |

**Validation: a walker using this table consumes 5593 of 5613 object spans exactly — 99.6% — with zero
overshoots at every stage.** Zero overshoots matters as much as the percentage: no size in the table is ever
too large, so remaining failures are missing knowledge rather than wrong knowledge.

Progress as each chunk type was decoded:

| Table state | Spans consumed exactly |
|---|---|
| fixed sizes only, tag 22 read as 18 bytes | 77.0% |
| tag 22 corrected to 4, tag 8 added as the renderer | 96.2% |
| tag 2 (animation, §8.10) added | 98.6% |
| tag 32 (per-vertex array, §8.11) added | 99.2% |
| tag 9 (skinned mesh, §8.12) added | **99.6%** |

The 20 remaining failures are mesh edge cases (15), tag-2 structural outliers (4) and one tag-25 case — all
unexamined, none representing an unknown chunk type.

### 8.8.1 Tag 8 (renderer) is variable-length, not fixed at 14 bytes **[C — corrects the row above]**

Found while closing out the last few object-termination failures (§8.9): the "fixed 14 bytes" reading was
built from the dominant case only and silently mis-sizes two real, rare variants.

```
[8]
  byte, byte      two flags — not confirmed invariant; (1,1) dominates (2414/2436) but (0,1), (0,0)
                  and (1,0) all occur, and don't predict which of the two cases below applies
  byte  N         material-index count
  byte, byte      two more flag/padding bytes, always seen as (0,0) so far
  case N >= 1:  N x uint32   material indices — chunk size = 10 + 4N
  case N == 0:  6 bytes, constant "00 00 01 00 00 00" so far — chunk size = 16, not 10
```

**N is overwhelmingly 1** — 2435 of 2436 renderer chunks reachable by the simple per-object-span scan used
for the rest of this table. **Exactly one is N=2** (`Squad/Parts/CompoundParts/strutConnector/model.mu`),
confirmed by measuring the exact byte offset to the independently-located next real object header: with
N=2, the chunk consumes 18 bytes and lands precisely on that header, byte-for-byte.

**N=0 does not mean "zero trailing bytes."** It was originally assumed to (giving 10 bytes total, following
the same `10 + 4N` formula), but that mis-sizes five separate files
(`Squad/Parts/Command/advancedSasModuleLarge/model.mu`, `Squad/Parts/Utility/{ladderRadial,launchClamp1}/model.mu`,
`Squad/zDeprecated/Parts/Utility/largeAdapter_v1/model.mu`, and one renderer inside
`Squad/Parts/Utility/decouplerRadialHDM/model.mu`) — each stops mid-stream on an unrecognised token
`0x00010000`. Measuring the true next-header offset in all five (the same method used for the N=2 case)
independently converges on exactly **16 bytes**, with the same constant 6-byte tail
(`00 00 01 00 00 00`) in every instance. The two flag bytes at the start do **not** predict which formula
applies: `Squad/Parts/Misc/PotatoComet/Cube.mu` has the same `(byte0,byte1) = (1,0)` as some of the broken
cases, but a legitimate `N=1`, and parses correctly under the plain formula. Only `N` itself (the third byte)
selects the variant. The meaning of the six constant bytes in the `N=0` case is not known — recorded as a
constant, not explained, consistent with this document's standard for undecoded fields (§10 item 3).

This was corpus-invisible until full recursive object-tree parsing was attempted (§8.9): the per-chunk-span
validation this table is otherwise built from only ever samples `N=1` because that's what dominates, and
the older validation loop never needed to look past a single renderer chunk in isolation to notice the
`N=0` files were wrong — the mis-sizing only surfaced as "the whole rest of the file fails to parse."

### 8.10 Tag 2 — animation **[C]**

```
[2]
  uint32  clipCount                        1 (×124), 2 (×14), 3 (×6)
  per clip:
    string  clip name
    uint32 × 7                             clip metadata, zero throughout the corpus
    uint32  curveCount
    per curve:
      string  target path                  hierarchy path; MAY BE EMPTY (animates this object)
      string  property                     e.g. "_EmissiveColor.r"
      uint32 × 3                           observed (0|1|2, 8, 8)
      uint32  keyCount
      keyCount × 5 floats                  time, value, inSlope, outSlope, tangentMode
  string  default clip name                MAY BE EMPTY
  uint32
  byte
```

**140 of 144 chunks parse exactly** under this layout, with zero landing in the wrong place. The 4 failures
are unexamined structural outliers.

Keyframes are the classic five-field Unity form — `tangentMode` as a trailing int alongside the two slopes.
Clip names read unambiguously as animation clips (`IntakeCircularHeat`, `InflatableHS`, `Deploy`,
`Mk1Lights`), and the property channel is a material property with a component suffix, so this chunk drives
emissive heat animation, deployables, and by extension gear, panels and docking ports.

**Two traps worth naming**, because each cost a round:

- **Empty strings are legitimate and common.** A curve with an empty target path animates the object it sits
  on. A scanner-oriented string reader that rejects zero length — reasonable when hunting for strings in
  unknown bytes — is wrong in a parser. Both string fields here can be empty.
- **The trailer after the clips is easy to miss.** Its presence shows up as parse-end gaps of 6, 12, 15, 18…
  bytes; the odd values are the giveaway that a string is involved, since everything else is 4-aligned.

### 8.11 Tag 32 — per-vertex `int32` array **[C]**

```
[32]
  int32 × vertexCount          of the mesh in the same object
```

Solved by ratio: chunk size divided by the preceding mesh's vertex count is **4.00** across all 29
occurrences, and the smallest instance is literally `-1` repeated **136** times where that mesh has **136**
vertices. Every value observed corpus-wide is `-1`.

This is why the "first six `uint32` are `0xFFFFFFFF`" signature from an earlier draft looked so striking —
it was not a header at all, just the start of a uniform `-1` array.

Note the size depends on state from a *sibling* chunk, so a parser must carry the current object's vertex
count forward. That is the only cross-chunk dependency found in the format.

Note this reassigns a guess from earlier drafts: **tag 2 is the animation carrier, not tag 9.**

### 8.12 Tag 9 — skinned mesh **[C]**

```
[9]
  uint32 × 2                      1, 1 throughout
  float × 6                       bounds — centre and extents
  uint32
  byte
  uint32  boneCount
  boneCount × string              bone names
  [13][vertexCount][submeshCount]
  sub-arrays 14/15/16/17/18       as §8.2
  [20]  vertexCount × 32 bytes    bone weights — 4 float weights + 4 int32 indices
        uint32 = 21               constant, purpose unknown (see below)
        uint32 = boneCount        repeats the boneCount already read above
        boneCount × 64 bytes      bind-pose 4×4 matrices
  [19]  per submesh: [indexCount][indices]
```

**27 of 27 chunks parse exactly.**

`boneCount` matches the bone-name count exactly in every case — 2 for `FlagFin`/`FlagCtrlSrf`, 8 for
`Joint01`…`Joint_Inside`, 5 for a jet engine's nozzle bones. That agreement is what confirmed the header
offsets rather than merely fitting them.

**Sub-tag 20 is bone weights at 32 bytes per vertex**, which is exactly Unity's `BoneWeight` — four weights
plus four bone indices. It was solved by measuring the distance from tag 20 to the index marker and fitting

```
distance = 4 + vertexCount × 32 + 8 + boneCount × 64
```

which closes to the byte on **all 27 occurrences**, across vertex counts from 12 to 1800 and bone counts from
1 to 37. Two candidate-search attempts had failed before this — one assuming a plain per-vertex array, one
assuming per-vertex plus bind poses with no gap — because both omitted the 8-byte field. Measuring the
distance and factoring it beat guessing the composition.

**The 8 bytes between the weights and the bind poses are now fully decoded [C], though one half remains
unexplained.** They are two `uint32`s. The second is **exactly `boneCount`, in all 27 of 27 occurrences** —
a plain redundant restatement of the bone count already read earlier in this same chunk, plausibly because
Unity serialises `Mesh.bindposes` as its own independently-lengthed array rather than reusing the bone-name
count field. The first is **constant at `21` in all 27 occurrences**, with no evident relationship to any
other field (not a count, not a version, not a component tally) — recorded as an invariant marker in the
same spirit as the mesh header's constant `13`, meaning genuinely unknown despite the value being certain.

This is what blocks crew models and articulated parts.

### 8.13 A trailing-marker pattern, and why it does not size these chunks **[C]**

Tags 9 and 32 typically end with the last two `uint32`s before the next object header being **`22` then `0`** —
a payload-less marker followed by the child-object marker — or `1, 1, 0` for two tag-1 markers.

This looked like a way to size an undecoded chunk without decoding it: scan backward from the object boundary
over marker-only values and take the remainder. **It yields upper bounds, not extents**, because the scan
cannot tell whether some other undecoded chunk sits between the target and the markers. Recorded as a
technique with a stated limitation rather than as measurements to rely on.

Two negative results from applying it, both useful:

- **No leading payload field encodes the size.** Tested the first six `uint32`s of tags 2, 9 and 32 against
  size, size−4 and size−8: **zero matches in every position for all three tags**. These chunks are not
  length-prefixed, so a loader cannot skip them — it must understand them.
- **Sizes are mostly not multiples of four** (tag 2: 31 of 144 divisible; tag 9: 4 of 27; tag 32: 3 of 29),
  confirming embedded strings or byte fields throughout, consistent with the clip names in tag 2 (§8.10) and
  bone names in tag 9 (§8.11).

The consequence for the loader is concrete: **these three chunk types must be decoded, not skipped.** That is
the entire remaining distance to a complete `.mu` parser.

### 8.9 Object termination **[C — resolved; supersedes an earlier draft of this section]**

An earlier draft of this section reported this as open, on the strength of a claim that **[C]**-labelled
fact that doesn't hold up: "a tag-0 chunk immediately precedes every child object, 1851 of 1851
occurrences." **That measurement was taken over too narrow a sample and is wrong as a general rule.** Direct
counter-evidence: independently locating every real object header by signature (§6.1) and looking at what
immediately precedes each one shows tag-0 runs of length 0 (no tag-0 at all) on a non-trivial fraction of
non-root objects, not just before the very first (root) object as the "1851" figure implicitly assumed.

**The actual mechanism, established by direct byte inspection and confirmed corpus-wide:**

1. **Tag 0 introduces a nested child**, exactly as before — its payload is a complete object record.
2. **An object can also begin with no marker at all.** A valid object header (name string, then a
   transform whose floats are all finite and whose quaternion components lie in [-1.01, 1.01], then chunk
   `24`) can appear directly in the byte stream wherever a chunk tag was expected, with **no preceding tag-0
   word**. Confirmed directly: the object named `Base` in `mediumDishAntenna.mu` (real header located
   independently at byte 32526) begins immediately after the tail of an unrelated animation (tag-2) chunk,
   with zero tag-0 words anywhere before it. The object named `capsule` in `GenericSpace3/model.mu` is a
   second, independent confirmation of the same pattern.
3. **Some object records carry one extra trailing `float` before their tag-24 chunk** — an 11th value after
   the normal 10-float transform, always seen so far as exactly `1.0`, whose purpose is not yet identified.
   This is not exclusive to the root object. A parser must check adaptively: if the bytes 40 past the name
   don't read as literal `24`, check 44 past instead.

**The termination rule, given both of the above:** an object's own chunk-reading loop consumes known chunk
tags (recursing into tag-0 children as before) until it hits a token that is *neither* a known chunk tag
*nor* the start of a valid object header. At that point it stops and returns control to its caller, exactly
as the earlier "stop on unknown tag" rule did — the fix is entirely in **also recognising a bare, unmarked
header as a reason to continue** (by descending into it), rather than only recognising `tag == 0`.

**Corpus-wide validation**, full recursive descent requiring the root object to consume exactly
`[rootStart, objectTreeEnd)`:

| Rule | Files consumed byte-exact | Notes |
|---|---|---|
| Stop on first unknown tag (previous draft's best rule) | 467 of 702 (66.5%) | baseline |
| + recognise naked (un-prefixed) valid headers | 589 of 702 (83.9%) | |
| + adaptive tolerance for the extra trailing float | 684 of 702 (97.4%) | |
| + smarter offset scoring (prefer whichever of +40/+44 bytes lands on *any* recognisable continuation, not just literal tag 24 — needed because tag 24 can be entirely absent, see below) | 685 of 702 (97.6%) | |
| + tag 8's real variable-length structure (§8.8.1) | **690 of 702 (98.3%)** | muprobe era |
| + multi-submesh `[19]` repeat, mesh sub-tag 20 bone-weight block, `vc=0` empty tag 20 (§8.2, §8.5) | **701 of 702 (99.9%)** | clean-room reader Round 3 |

**A further finding while closing this out: tag 24 is not always present at all.** §5.1 states it "appears
exactly once per object, immediately after the transform, in every version examined" — true for every
version actually examined, but format version 0 (only 6 files) has at least one counter-example. In
`Squad/Parts/Utility/decouplerRadialHDM/model.mu`'s root object, the transform (plus the usual extra
trailing float) is followed directly by a tag-0 child introduction, with no tag-24 chunk anywhere in
between. Since literal tag 24 can no longer be used to confirm which of the two transform-length offsets
(40 or 44 bytes) is correct, the offset check was broadened: try both, and prefer whichever one lands on
*something* recognisable — literal tag 24 (strongest), any other known chunk tag, or a nested object header
— falling back to the plain 40-byte reading only when neither offset is recognisable.

**Residuals after the mesh-layout corrections.** The earlier “12 residual files” table mixed true termination
mysteries with mesh/animation sizing bugs. After §8.2.2 and §8.5:

| Stop reason | Files | Status |
|---|---|---|
| Genuinely unrecognised span between transform and mesh | **1** | `decouplerRadialHDM/model.mu` only — see below |
| Previously “mesh fails to size” / multi-submesh / sub-tag 20 | 0 remaining under corrected rules | closed by G10–G12 |
| Tag 2 / tag 25 outliers cited in older drafts | 0 remaining under the clean-room 701/702 run | closed or absorbed |

Exactly **one** stock file remains non-byte-exact under a reader that implements this document through draft 9.

**The one open case, documented precisely rather than guessed further.** In the same
`decouplerRadialHDM.mu`, a child object named `base` (itself reached correctly via the tag-24-absent fix
above) has a completely ordinary-looking 10-float transform ending at byte 11774, immediately followed by
one more repeated float (`1.2716`, matching its own scale field — the same "extra trailing float" shape
seen elsewhere), landing at byte 11778. What follows there is **not** tag 24, not a recognised chunk tag,
and not the mesh header either: seven `uint32`/float-sized words — `6`, then what read as four more
plausible floats, then two words that don't resemble floats or recognised tags — before the real mesh
chunk (`[7][13][328][1]`, correctly signatured) finally begins at byte 11806. That's exactly 28 unaccounted
bytes. Tag 23's shape (`uint32, six floats, 0xFFFFFFFF, float`, §8.8) was checked and ruled out — no
`0xFFFFFFFF` appears anywhere in the span. This is the last open thread from the termination investigation;
see `format-docs/muprobe/hexat` mode (`hexat decouplerRadialHDM 11725 11850`) to reproduce the exact bytes
without re-deriving the offsets.

**True parent/child depth — now spot-checked, not fully proven.** The rule above always attaches the next
object (whether tag-0-prefixed or naked) as a child of whichever object currently holds the parse cursor —
sufficient to explain the byte-consumption numbers above, but as the previous draft of this section
correctly warned, exact byte consumption is necessary but not sufficient for structural correctness.

Cross-checked against the natural independent oracle: the animation target-path strings decoded in §8.10
are hierarchy-relative (e.g. `AntennaHolster/AntennaBridge`), so for every byte-exact file, each `/`-separated
path was checked against the actual (name, depth) sequence the parser produced, requiring each successive
path segment to name a **descendant** (strictly greater depth, later in visiting order) of the previous one.

| | Count |
|---|---|
| Byte-exact files checked (at time of path study; now 701 under draft 9 mesh rules) | 690 |
| Slash-containing target paths examined | 10,531 |
| Consistent with the parsed tree (a valid descendant chain exists) | **10,485 (99.6%)** |
| No matching descendant chain found at all | 46 |
| Chain found, but depth ordering contradicts it | **0** |

**Zero contradictions is the important number.** Every time a same-named descendant chain existed, its
depth ordering agreed with the tree the parser built — no case where the tree put a path's later segment at
a *shallower* or equal depth. The first version of this check required each segment to sit at *exactly*
`depth + 1` (an immediate child, matching Unity's usual `Transform.Find`-style path semantics) and found the
opposite result — only 1,560 of 10,531 (14.8%) consistent, e.g. `HeatShield.mu`'s `Shield` (depth 3) and
`Joint02` (depth 5) are two levels apart, not one, for a two-segment path. Loosening the requirement to "any
descendant" rather than "immediate child" is what produced the 99.6% figure. This means either (a) some
object records sit at tree depths not reflected in the animation path strings — plausible if a purely
structural pivot with no animated property of its own is genuinely skipped by the exporter when writing
target paths, or (b) the parser inserts extra depth somewhere that doesn't correspond to a real Unity
GameObject level. Not yet distinguished between the two; a next step would be checking whether the "extra"
depth levels found this way always coincide with a specific chunk type (tag 25's embedded collider mesh is
one candidate, since §8.7 already flags it as a wrapper, not confirmed either way).

The 46 unmatched paths are a small, specific residue, not spread evenly across the corpus — e.g.
`Magnetometer.mu`'s `COL/instrument/COL1`, `.../model.mu`'s `thrustTransform/obj_gimbal`, and `GoExOb.mu`'s
`Base/Display_002` recur multiple times each (once per animation curve using them). Unexamined beyond that.

None of this affects the byte-consumption numbers above — it bears only on whether a renderer relying on the
parsed hierarchy (attachment points, animated child lookups) would resolve objects to the right transform.

Four things remain ruled out from the earlier investigation, unchanged by this resolution:

- **A chunk count after the transform.** Refuted outright: 702 of 702 files fail immediately.
- **A trailing child count.** Objects last in document order are necessarily leaves, so a trailing count would
  read 0 for all 246 of them; it reads 1 in 205 and 0 in 41. That field belongs to the renderer, not to an
  object footer.
- **Tag 1 or tag 22 as a general terminator.** Neither improves on stopping at an unknown tag; tag 22 is
  markedly worse.
- **A mesh as an object's last chunk** — no mesh chunk ever ends at an object boundary.

**Method note.** The naked-header pattern was found by classifying, not just counting, the 234 non-exact
files under the original rule: for each one, was the actual stopping byte a chunk tag that failed to *size*
(a payload-decoding gap) or a token that was never a recognised tag at all (a termination gap)? 226 of 234
were the latter. Decoding those 226 stop-point values as hex/float/ASCII showed most were not noise: bytes
like `04 42 61 73 65` are a valid one-byte string-length prefix (4) followed by `Base` — literally an object
name sitting where a chunk tag was expected. Reusing the independently-derived object-header signature
(§6.1) as a second, tolerant match test at every unrecognised-token point turned that observation into a
parser fix. This is the same "locate a structure independently, use it as an oracle" method noted in §10.1,
applied one level up: from validating individual chunk spans to validating a live recursive parse against
ground-truth header positions.

---

## 9. Complete rendering vocabulary **[C]**

Because materials name their shaders as strings in versions 4 and 5, the full set of shaders the shipped
model corpus can request is directly extractable. **It is 27 shaders**, not the ~170 present in the
extracted project:

| Refs | Shader |
|---|---|
| 161 | `KSP/Bumped Specular` |
| 86 | `KSP/Specular` |
| 67 | `KSP/Diffuse` |
| 52 | `KSP/Emissive/Bumped Specular` |
| 44 | `KSP/Bumped` |
| 43 | `KSP/Emissive/Specular` |
| 19 | `KSP/Bumped Specular (Mapped)` |
| 17 | `KSP/Emissive/Bumped Specular (Mapped)` |
| 16 | `KSP/Alpha/Cutoff` |
| 14 | `KSP/UnlitColor` |
| 13 | `KSP/Alpha/Translucent Additive` |
| 12 | `KSP/Alpha/Translucent` |
| 12 | `KSP/Alpha/Unlit Transparent` |
| 10 | `KSP/Particles/Additive` |
| 10 | `KSP/Lightwrapped/Specular` |
| 7 | `KSP/Alpha/CutoffBackground` |
| 5 | `KSP/InternalSpace` |
| 4 | `KSP/Emissive/Diffuse` |
| 4 | `KSP/Particles/Alpha Blended` |
| 3 | `KSP/Specular (Transparent)` |
| 3 | `Legacy Shaders/Transparent/Diffuse` |
| 1 | `Legacy Shaders/Transparent/VertexLit` |
| 1 | `Legacy Shaders/Diffuse` |
| 1 | `Unlit/Transparent` |
| 1 | `KSP/Unlit` |
| 1 | `KSP/Alpha/Translucent Specular` |
| 1 | `KSP/Bumped Specular (Transparent)` |

This is a bounded and encouraging result: an independent renderer needs 27 material behaviours to display
every stock part, four of which are ordinary Unity built-ins. The distribution is steep — the top six cover
the large majority of references — so a staged implementation is viable.

The corresponding property vocabulary is 63 names, dominated by a stable core that appears on essentially
every part material:

| Refs | Property | Refs | Property |
|---|---|---|---|
| 598 | `_MainTex` | 402 | `_Shininess` |
| 558 | `_RimFalloff` | 363 | `_SpecColor` |
| 556 | `_RimColor` | 303 | `_BumpMap` |
| 547 | `_UnderwaterFogFactor` | 116 | `_EmissiveColor` |
| 536 | `_BurnColor` | 116 | `_Emissive` |
| 536 | `_TemperatureColor` | 40 | `_Fresnel` |
| 533 | `_Opacity` | 36 | `_SpecMap` / `_SpecTint` |
| 532 | `_Color` | 35 | `_AmbientMultiplier` |

The remaining 47 are long-tail, including a Unity Standard-shader cluster (`_Metallic`, `_GlossMapScale`,
`_OcclusionMap`, …) on four materials and a handful of single-character names (`_f`, `_L`, `_x`, `_a`)
that are presumably authoring accidents.

Four properties are worth calling out because they are gameplay state, not decoration: `_Opacity` drives
part translucency in the editor, `_TemperatureColor` and `_BurnColor` drive reentry heating appearance, and
`_UnderwaterFogFactor` drives submerged rendering. Any independent shader implementation must expose all
four or those systems go dark.

---

## 10. Not yet decoded

Ordered by how much they block an implementation.

1. **`decouplerRadialHDM/model.mu` only** — unexplained **28-byte** span after child `base` transform before
   the mesh chunk (§8.9). Not an unknown chunk type. The sole remaining whole-file residual under draft 9
   mesh rules (**701/702**).
2. **True parent/child depth for un-prefixed ("naked") object continuations** (§8.9). Spot-checked against
   animation target paths: 99.6% (10,485/10,531) of hierarchy-relative paths are consistent with the parsed
   tree's depth ordering, with zero outright contradictions — strong but not conclusive. 46 unmatched paths
   and the exact-vs-loose depth discrepancy noted in §8.9 are unexplained.
3. **Shader index → shader name** for 13 of the 14 old-format indices (§7.2). Index 15 is mapped
   (`KSP/Particles/Additive`); the correlation method is established but not carried out for the rest.
4. **Remaining unidentified fields:**
   - Tag 8's two leading flag bytes (§8.8.1) — distribution known; meaning still unknown.
   - The constant 6-byte suffix when tag 8 has zero materials (§8.8.1).
   - **The constant `13`** in the mesh header — invariant; purpose unknown.
   - Constant `21` before bind poses in bone-weight blocks (§8.2.2 / §8.12) — value known, purpose unknown.

**Resolved in draft 9 (clean-room Round 3 / G10–G12), previously listed as open:**
- ~~Multi-submesh index layout~~ — each submesh prefixed by `[19]` (§8.5).
- ~~Mesh sub-tag 20 as vertex colour~~ — bone-weight block; empty when `vertexCount = 0` (§8.2.2).
- ~~Eleven of the twelve “termination residual” files~~ — were mesh/animation sizing bugs, not termination.

**Resolved in earlier drafts, retained for history:**
- ~~The 8 bytes between bone weights and bind poses (tag 9, §8.12)~~ — `21` + `boneCount`.
- ~~Texture-table trailing `uint32`~~ — see §5.4.
- ~~Material property types 1 and 2 (§7.1)~~.
- ~~Where material indices come from~~ — tag 8 (§8.8.1).
- ~~Tag 12 required~~ — optional (§5.4).

### 10.1 Method note

The technique that worked, and that should be reused: find a structure the format lets you locate
independently, then use it as an oracle. Here the trailer (a texture table that must end exactly at EOF) and
the object header (name + 40 transform bytes + literal `24` + tag string + layer < 32) are both
self-validating, and together they bound every chunk span in the corpus without needing a working parser
first. Payload sizes then fall out of span-length distributions, and array component counts fall out of
"does the next value look like a tag." Every quantitative claim above came from that loop rather than from
reading individual files by hand — which is also how the two errors in the previous draft were caught.

---

## 11. Downstream formats

| Format | Referenced by | Files shipped | Status |
|---|---|---|---|
| `.mbm` | 714 references | **2** | specified in document 03 §2 |
| `.png` | 393 references | 632 | standard |
| `.tga` | 234 references | **0** | never needed |
| `.dds` | 0 references | **1061** | the actual shipped format |

**Reference counts here do not predict file counts** — see document 03, which resolves this. The real texture
corpus is DDS (DXT1/DXT5); `.mbm` survives on two files and `.tga` on none. An earlier draft of this document
called `.mbm` critical on the strength of its reference count; that was wrong.

---

## 12. Corpus measurements

| Measurement | Value |
|---|---|
| `.mu` files | 702 |
| Distinct magic values | 1 (76543) |
| Format versions in use | 6 (0–5) |
| Size range | 547 B – 2,148,245 B |
| Median size | 46,012 B |
| Mesh chunks parsing exactly under the §8 model (pre–G10/G11 census) | 2121 of 2131 (99.5%); residual mesh cases closed by §8.2.2 / §8.5 |
| Tag-25 chunks parsing under the §8.7 model | 1005 of 1006 (99.9%) |
| Object spans consumed exactly by the §8.8 chunk table | 5593 of 5613 (99.6%) |
| Whole files byte-exact (termination + mesh corrections, draft 9) | **701 of 702 (99.9%)** |
| Whole files byte-exact (muprobe termination only, draft 7–8) | 690 of 702 (98.3%) |
| Distinct chunk types with known extents | 18 |
| Tag-2 (animation) chunks parsing exactly | 140 of 144 |
| Tag-9 (skinned mesh) chunks parsing exactly | 27 of 27 |
| Tag-32 (per-vertex array) size / mesh vertex count | 4.00 across all 29 |
| Chunk sizes over-estimated anywhere in the corpus | 0 |
| Mesh vertices sampled for array identification | 90,373 |
| Distinct shader names referenced | 27 |
| Distinct material property names | 63 |
| Distinct Unity tag strings | 3 |
| Animation target path strings | 12,383 |
| Texture references by extension | 714 `.mbm`, 393 `.png`, 234 `.tga` |
