# The `.mu` Model Container Format

**Status:** draft 11 — every chunk type in the corpus is decoded, and the **object hierarchy's shape is now
established, not just its byte extent**: tag 1 is the object close marker (§8.9.1), which settles the
parent/child attachment rule §8.9 could only guess at. Byte-exactness is unchanged at **701 of 702 files
(99.9%)** — the close-marker rule consumes identical bytes, which is exactly why settling it required
oracles outside byte consumption. Two byte-neutral chunk-sizing errors were corrected on the way (tag-2
trailer §8.10, zero-material tag 8 §8.8.1), and with them the "naked object header" construct earlier drafts
described **does not exist**: all 6,296 objects in the corpus are introduced by a tag-0 marker. Container
framing, header, materials, textures, meshes, animation, skinning and per-vertex arrays all confirmed; tag 8
is variable-length (§8.8.1); file-level **tag 12 is optional** (§5.4). **All 14 old-format shader indices
decoded** (§7.2, plan 055): 370/370 payloads exact, property-name assignments [P]. The last
whole-file residual (`decouplerRadialHDM.mu`, 28-byte gap) is closed by **tag 6, a box collider** (§8.9 "Closed",
plan 103): **702 of 702** files now parse byte-exactly in this project's loader. Outstanding: 62 animation paths in 6 files (5 of them
skinned) still disagree with the hierarchy at immediate-child strictness; the 11th transform float's
meaning, which leaves a scale-axis ambiguity on 182 objects (§10 item 5); tag 8 flag semantics and
mesh-header `13` unknown.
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
| 6012 | `Untagged` |
| 112 | `NoAttach` |
| 86 | `Icon_Hidden` |
| 36 | `Ladder` |
| 33 | `Airlock` |
| 14 | `Drag_Hidden` |
| 3 | `Icon_Only` |

**Correction (plan 214, 2026-10-13).** This table used to read `Untagged` 6009, `Ladder` 57, `icon` 3. Over all 702 files the object tree
gives the table above (6,296 objects), and an independent byte scan for the tag-24 word followed by the six-byte string `Ladder` finds the same
**36** in the same 24 files. The earlier counts cannot be reproduced and the cause was not established; the lowercase `icon` is not in the corpus
(the three-object tag is `Icon_Only`). `28` has the ladder detail, including the three collider chunks (tags 26 to 28) that ladder objects carry.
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
invisible to a scan anchored on one position, so the complete enumeration comes from the exhaustive
recursive walk of §8.9 / §8.9.1, not from this table.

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
| 23 | 48 (72 of 83) | [P] — superseded: 40 incl. tag, §8.8.3; the 48 was 40 plus two tag-1 close markers (§8.8) |
| 26 | 29 (34 of 55) | [P] — odd size, so contains a string |
| 27 | 37 (44 of 69) | [P] — contains a string |
| 29 | 84 (7 of 12) | [P] |
| 30 | 53 (64 of 86) | [P] — contains a string |
| 31 | 298 (18 of 24) | [P] — large fixed struct, consistent with a particle emitter. **Corrected: 294 with the tag, §8.8.4 (plan 1389)** |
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

Index 14 does not occur in the stock install. **Plan 629 [P]:** it occurs in 3 materials of 3 models (the rotor and fan discs) of one third-party part pack (185 third-party models read), with a **40-byte payload (slot, colour, scalar: the layout of index 15)**.
Measured by trying every payload length from 5 to 40 words on the one model whose parse depends on it (`Fuselage.mu`; the other two parse at several lengths because the stream tolerates a short
read): only 10 words (40 bytes) and, by coincidence, 26 parse it; and at 10 words all three materials decode to a valid texture slot (the disc's PNG), a colour of exactly (0.5, 0.5, 0.5, 0.5) and a
scalar of exactly 1, which are the defaults of the particle shaders' `_TintColor` and `_InvFade`. The shader name is a guess [H] (`KSP/Particles/Alpha Blended`, which the loader draws as a transparent
surface; the discs are translucent PNGs); nothing but the family depends on it. `ModAssets629Tests` holds the check.

**All 14 indices decoded [P] (plan 055).** Each payload is a sequence of three building blocks:

- **Texture slot (5 words / 20 B):** texture-table index (`0xFFFFFFFF` = none), then 2-float scale and
  2-float offset. Scale is (1, 1) and offset (0, 0) at every slot except index 12, where scale is 0.5
  in some instances.
- **Colour (4 words / 16 B):** RGBA floats in [0, 1], the fourth usually exactly 1.
- **Scalar (1 word / 4 B):** a float.

The property names are the Unity literals the named-shader form of the same format uses. Which literal
attaches to which slot is **[P]** — derived from matching payload signatures against §9's named shaders
and cross-checked against material names. The texture-slot reading itself is well constrained: in index 3,
the second slot's index is one higher than the first in every instance (1→2, 4→5, 0→1), which is what a
(diffuse, normal map) pair from a shared texture table looks like.

**The `_BumpMap` role [P, strong]**, by a per-pixel test only a normal map passes: decode each texture's
top mip and require that (2A−1)² + (2G−1)² ≤ 1.1 for ≥ 99 % of pixels with mean A and G within 0.15 of 0.5
(alpha/green-packed), or that the RGB triple decodes to a unit vector with z > 0 for ≥ 95 % of pixels. **65 of
65** distinct `_BumpMap` textures (71 slots, 0 sharing their material's `_MainTex`) pass as alpha/green-packed,
0 as RGB-direct. The control, **4 of 249** distinct `_MainTex` textures, passes. In the packed textures
mean R and B are **0.5 ± 0.01 in 62 of 65** and **1.0 in 3 of 65** (constancy per pixel not measured). That matters to a renderer whose normal unpack
multiplies R by A: 62 of 65 must be repacked first.

*Correction.* An earlier draft of this section called 64 of 71 bump slots "DXT5nm" because their mean
RGB was near (0.5, 0.5, 0.5), and 7 "RGBA-direct" because it was (1.0, 0.5, 1.0). Both readings were wrong.
Flat grey is not a normal-map signature: 61 of 362 diffuse slots matched it too. The (1, 0.5, 1) textures are
alpha/green-packed like the rest; only their R/B fill differs. The mean-RGB test never looked at alpha,
where X is stored.

| Index | Layout | Properties | Occurrences | Closest named shader (§9) |
|---|---|---|---|---|
| 1 | slot | `_MainTex` | 123 | `KSP/Diffuse` [P] |
| 2 | slot C s | `_MainTex`, `_SpecColor` [P], `_Shininess` [P] | 95 | `KSP/Specular` [P] |
| 3 | slot slot | `_MainTex`, `_BumpMap` [P] | 28 | `KSP/Bumped` [P] |
| 4 | slot slot C s | `_MainTex`, `_BumpMap` [P], `_SpecColor` [P], `_Shininess` [P] | 36 | `KSP/Bumped Specular` [P] |
| 5 | slot slot C | `_MainTex`, `_Emissive` [P], `_EmissiveColor` [P] | 11 | `KSP/Emissive/Diffuse` [P] |
| 6 | slot C s slot C | `_MainTex`, `_SpecColor` [P], `_Shininess` [P], `_Emissive` [P], `_EmissiveColor` [P] | 19 | `KSP/Emissive/Specular` [P] |
| 7 | slot slot C s slot C | `_MainTex`, `_BumpMap` [P], `_SpecColor` [P], `_Shininess` [P], `_Emissive` [P], `_EmissiveColor` [P] | 8 | `KSP/Emissive/Bumped Specular` [P] |
| 8 | slot s | `_MainTex`, `_Cutoff` [P] | 5 | `KSP/Alpha/Cutoff` [P] |
| 9 | slot slot s | `_MainTex`, `_BumpMap` [P], `_Cutoff` [P] | 1 | `KSP/Alpha/Cutoff Bumped` (plan 400) |
| 10 | slot | `_MainTex` | 6 | `KSP/Alpha/Translucent` (plan 400) |
| 11 | slot s C s | `_MainTex`, `_Opacity` [P], `_SpecColor`, `_Shininess` | 6 | `KSP/Alpha/Translucent Specular` (plan 400; layout corrected, see §7.2.2) |
| 12 | slot C | `_MainTex`, `_Color` | 18 | `KSP/Alpha/Unlit Transparent` (plan 400; was `_TintColor` [P]) |
| 13 | slot C | `_MainTex`, `_Color` [H] | 4 | `KSP/Unlit` [H] (plan 400) |
| 15 | slot C s | `_MainTex`, `_TintColor` [P], `_InvFade` [P] | 10 | `KSP/Particles/Additive` [P, strong] (plan 400; the scalar was `_Opacity`, which that shader does not declare) |

#### 7.2.2 Index to shader name **[P]** (plan 400)

The "closest named shader" column above is now a resolution: the index stands for the install's own shader of that name (`data/Model/OldFormatShaders`), so
an old record and a named record of the same shader are drawn alike. Two tests, both over the whole corpus (`OldFormatShaders400Tests`):

1. **Declared properties: 371 of 371 old-format materials (902 of 902 properties, 260 of 702 models)** name only properties that the resolved shader's own
   property sheet declares, with a compatible type (texture 4, colour 0 or 1, scalar 2 or 3). The sheets are read from the install's compiled shaders
   through their type tree (`placedscan shaderprops <regex>`). The test **refuted two of the first draft's readings**: `KSP/Particles/Additive` declares no
   `_Opacity` (index 15's scalar is its `_InvFade`), and `KSP/Unlit` declares no `_EmissiveColor` (index 13's colour is its `_Color`). It is a necessary
   test only: it does not say which of several shaders with the same properties is meant.
2. **The same surface in both forms** (`placedscan oldpairs`: 31 main textures used by an old and a named material). Where the values are the shader's own they
   are equal to the third decimal and the named record's shader is the index's name: index 2 `navSphere2` (`_SpecColor` (0.963, 0.975, 0.985), `_Shininess` 0.113),
   index 6 `Nacelles` (`KSP/Emissive/Specular`), index 7 `CamSat` (`KSP/Emissive/Bumped Specular`), index 12 `ProgradeVector`, `RetrogradeVector`, `NormalVector` and their
   siblings (`KSP/Alpha/Unlit Transparent`, the old `_TintColor` is its `_Color`). Index 10 `flagDecal` is `KSP/Alpha/Translucent` in its named form.

Indices 1, 3, 4, 5, 8, 9, 10 rest on test 1 and on the unique shader that fits their property sheet; 13 is the weakest ([H]: `KSP/Unlit` and
`KSP/Particles/Additive (Self-Illuminated)` both declare `_MainTex` and `_Color`, and the four materials are interior props, `light`, `glow`, `PlaceholderIVA`; one of them is the ion engine's glow plane, whose animation clip drives `_Color`, which is the colour's name here).

**Correction (plan 400): index 11 is `slot s C s`, not `slot C s s`.** The six materials read as a colour whose red differed from green and blue in three of six
(`(0.84, 0.851, 0.851, 0.851)`) and a "shininess" that was 0 or 1, the colour's alpha. Read one word later the colour is grey in **six of six** and the named `window`
(`KSP/Alpha/Translucent Specular`: `_SpecColor` (0.851, 0.851, 0.851, 1), `_Shininess` 0.595) shares the five words `0.851 0.851 0.851 1 0.595` with the old `window`. The first scalar is
named `_Opacity` [P] (0.5 to 1 across the six); that is a guess among the shader's `_Color`/`_Opacity`/`_Fresnel`.

Drawing family: derived from the resolved name, the one rule for both forms (`MuMeshExtractor.FamilyFromShaderName`). The only change from the table before plan 400 is index 12
(`Unlit` to `Transparent`; 18 materials, all on interior props).

**Exact consumption: 370 of 370** old-format payloads decode with zero unconsumed bytes. **481 of 481**
texture slots are either `0xFFFFFFFF` (none) or below the file's texture count, with all scale/offset
values finite. 259 of 702 files (37%) contain at least one old-format material.

Index 9 was decoded first (plan 054) and is now folded into the same table. Its one occurrence
(material `assets` on the Mk1 chute) reads as two texture slots then one scalar (0.5), matching the
alpha-tested bumped reading.

`_Opacity` (indices 11 and 15) is decoded but not mapped onto a Unity material parameter; its effect
on the Standard shader's transparency is not established. Recorded as a deferred mapping.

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
| 6 | 28 | **box collider** [P] — six floats: size xyz, then centre xyz (§8.9 "Closed"); 1 chunk in the corpus |
| 1 | 4 | **object close marker** — ends the current object's chunk list (§8.9.1); no payload |
| 22 | 4 | payload-less marker |
| 8 | variable | **renderer** — see §8.8.1, corrects an earlier draft's fixed-14-byte claim |
| 24 | variable | tag string + layer `uint32` (§5.1) |
| 23 | 40 | **light** [P] — type `uint32`, intensity, range, colour RGBA (floats), culling mask `uint32`, spot angle float; §8.8.3 (corrects the earlier "`0xFFFFFFFF` constant" reading) |
| 26 | 21 | **sphere collider** `[C]` (plan 214): byte, radius, centre xyz; fits 63 of 63 (`28` §2) |
| 27 | 29 | **capsule collider** `[C]`: byte, radius, height, direction `int32`, centre xyz; fits 90 of 90 |
| 28 | 29 | **box collider** `[C]`: byte, size xyz, centre xyz; fits 379 of 379 |
| 29 | ~~84~~ **80** incl. tag | **wheel collider** `[C]` (plan 1484): 19 little-endian floats, mass, radius, suspension distance, centre xyz, spring, damper, target position, then the forward and the sideways friction (extremum slip, extremum value, asymptote slip, asymptote value, stiffness each). *Corrected 2026-11-05: this row said 84; the other 4 bytes are the object's own tag-1 close marker (§8.9.1 "Correction"), as for the camera (tag 30). In 24 of 24 collider chunks of the 2,509 files of the modded test copy (stock and third party) the 84-byte span ended in the word 1. The cost of the error: the objects after a wheel collider (its siblings) were read as its children. Six models were mis-nested (GearSmall, GearLarge, GearFree, a rover wheel, a landing leg of one pack, the Firespitter biplane gear), which is what plan 236's "the whole visible model hangs under the collider" was and why the biplane gear's wheel mesh sat 90 degrees from its hub; the fit of the layout: the biplane gear reads 0.1, 0.55, 0.055, centre 0 and the two friction curves are Unity's own defaults (1, 20000, 2, 10000, 1).* **Plan 1860 re-check [C] (order of the 19 floats):** the friction block is the test of the order, because Unity's defaults sit only at floats 9 to 18. Read by hand from the files of the modded copy: biplane gear (`FS_BiplaneGear`) mass 0.1, radius 0.55, travel 0.055, centre 0, spring 0.1, damper 0, target 0, friction 1, 20000, 2, 10000, 1 twice; Firespitter fighter gear mass 0.1, radius 0.23, travel 0.023, spring 1, damper 0, target 0, same Unity-default friction; Firespitter apache gear mass 0.1, radius 0.27, travel 0.027, same pattern; stock `GearSmall` mass 1, radius 0.18, travel 0.15, centre 0, spring 1, damper 0, target 0.1, and stock `GearLarge` mass 1, radius 0.3, travel 0.5, spring 1, damper 0, target 0, with its own friction (0.4, 1, 0.8, 0.5, 1 and 0.2, 1, 0.5, 0.75, 1), not Unity's defaults. No stock or Firespitter collider chunk of these files carries a spring in tens of thousands: the stock values are 1, and the Unity-default 35000 is nowhere in them. The reader's order is confirmed; the spring values are what the files say. Units of the spring are not set by this row (see plan 1860, `docs/plans/1860-mod-wheel-spring.md`).* |
| 30 | 45 | **camera** `[C]` (plan 403): clear flags `uint32`, background colour (4 floats), culling mask `uint32`, one byte (orthographic), field of view, near, far, depth (floats). *Corrected 2026-10-20: this row said 49; the other 4 bytes are the object's own tag-1 close marker (§8.9.1 "Correction").* |
| 31 | ~~298~~ **294** incl. tag | **particle emitter** [C] — §8.8.4 (plan 1389); the 298 was 294 plus the following tag-1 close marker, and in files whose tree ends with an emitter it also swallowed the first word of the material table |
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
  case N == 0:  2 bytes                     — chunk size = 12   (see the correction below)
```

**Correction to the `N == 0` row, and the "constant 6-byte tail" that motivated it [C].** This section
originally read the `N == 0` variant as **16 bytes**, on the evidence of a "constant 6-byte tail
`00 00 01 00 00 00`" measured as the distance to the independently-located next object header. **The tail is
not constant and it is not six bytes.** It is **two** bytes, and the four after them are the *next chunk
tag word*:

| Observed 6-byte tail | Correct reading |
|---|---|
| `00 00` `01 00 00 00` | 2-byte tail, then tag **1** — an object close marker (§8.9.1) |
| `00 00` `00 00 00 00` | 2-byte tail, then tag **0** — a child-object marker |

The second form is what falsifies the old reading: `Squad/Parts/Utility/ladderTelescopic/model.mu` (format
version 0) has `08 00 00 00 | 01 00 00 | 00 00 00 | 00 00 00 00 | 0B "Cylinder001"` at byte 22999 — six
zero bytes, not `00 00 01 00 00 00`. Under the 12-byte reading the word at +12 is `0` and the object record
`Cylinder001` follows it as an ordinary tag-0 child; under the 16-byte reading that marker is swallowed and
the object appears "naked" (§8.9 point 2).

**Total bytes consumed are identical either way**, which is exactly why the error survived: the measurement
that produced "16" was a distance to the next header, and a distance cannot tell a chunk's own tail from a
marker that follows it. The failure mode generalises and it bit twice — see the same correction applied to
the tag-2 trailer in §8.10. **Falsification test actually run:** applying `size = 12` when `N == 0`
across all 702 files leaves whole-file byte-exactness at **701 of 702** (no regression) and takes the count
of un-prefixed "naked" object headers corpus-wide from **8 to 0** (`parenting` mode; the other 149 were the
tag-2 trailer).

**The `N` indices are the object's material-table entries, one per submesh [P, strong] (plan 055).** Across the
corpus, **2,811** renderers carry **2,813** indices, **0** of them outside their file's material table. Their
count equals the object's visual (non-collider) submesh count in **2,809 of 2,811**. One renderer lists 1 index
for 2 submeshes and one lists 2 for 1; both are unexplained. On the four two-material chutes, the `canopy`
object's renderer is the only one naming the canopy material. A reader that ignores these indices and gives
every renderer the whole material table draws each single-submesh object with material 0.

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

**Implementation note:** this project's own loader (`MuMeshExtractor`) carried the retracted 16-byte size until plan 079, which gave 11 files the wrong object tree and let the naked-header fallback of §8.9 recover a swallowed marker 157 times in 146 files; with both corrections in (§8.10 has the other), the fallback fires 0 times in 702 files.

**Correction: there is no `N == 0` renderer. It is the version-0 layout, read with the newer one [P, strong]
(plan 079 review).** Every renderer the layout above reads as `N == 0` is in a format-version-0 file: 35
renderers in all 6 version-0 files. None of the 2,811 renderers in versions 1–5 reads as `N == 0`. Version 0
has its own layout:

```
[8]  (format version 0)
  uint32  count                   1 in 35 of 35
  count x uint32  material index
```

That is 12 bytes for count 1, the same total as the `N == 0` row above. The two readings disagree only on
which bytes are the index. Read with the newer layout, the first byte of `count` is taken for a flag, a zero
byte for `N`, and the index for padding. The "2-byte tail" is the last two bytes of the index.

- **Falsification test run:** the index lands inside its file's material table in 34 of 35 at the time. The exception was
  `decouplerRadialHDM`, whose material table did not parse (§8.9 residual); with tag 6 read (plan 103) the table
  parses and it is **36 of 36** (one renderer, `base`, was also newly reachable).
- **Not padding:** the index varies inside a file. `launchClamp1` uses 0 for the head, arm and anchor, and 1
  (`truss`, shader index 8, alpha cutoff) for the two truss meshes. `ladderTelescopic` uses 0 (`Ladder`) and 1
  (`Bay`) in 16 and 8 renderers, splitting along the ladder and bay meshes.
- **Seen on screen:** under the old reading those objects fell back to material 0, so the clamp truss drew
  opaque; with the index it draws cut out.

This is `[P]`, not `[C]`, because count is 1 everywhere: a count of 2 has never been seen, so the counted form
is inferred from the field, not observed.

### 8.8.2 Which meshes are drawn: tag 8, or tag 9 **[P]** (plan 101)

An object's renderer is its tag-8 chunk (§8.8.1); a tag-9 mesh (§8.12) is its own skinned renderer and has no tag 8.
A tag-7 mesh on an object with no tag 8 therefore has no renderer to draw it. Census over all **702** `.mu` files
(`RendererPresence101Tests`, 702 of 702 extracted), counting objects that have at least one non-collision mesh:

| Group | Objects |
|---|---|
| With a visual (tag 7 / tag 9) mesh | **3,728** |
| ... has a tag-8 renderer | **2,846** |
| ... no tag 8, skinned (tag 9) | **29** |
| ... neither | **853** |
| ... ... name contains `col` (case-insensitive) | 663 |
| ... ... other | 190 (16 under `Internal` / `Spaces`, 174 elsewhere) |

The 174 "other" objects outside crew interiors: **144** alternate flag-part meshes (`*Portrait.00N` / `*Landscape.00N`
in six `flagSize*Meshes.mu` files), **24** `Cylinder_001`..`Cylinder_012` objects in the two deprecated service-bay
models (`zDeprecated/.../ServiceBay_125.mu`, `ServiceBay_250.mu`; not skinned, no tag 8), and **2** `Anchor` objects in
the two IVA navball props. One object has both a skinned and a non-skinned visual mesh and no tag 8: `DrillBody` in
`Squad/Parts/Resources/RadialDrill/TriBitDrill.mu`.

**Rule, applied uniformly [P]:** a tag-7 mesh is drawn only when its object has a tag-8 renderer; a tag-9 mesh is drawn
as its own renderer. So `DrillBody` keeps its skinned mesh and drops the non-skinned one, and the deprecated service-bay
cylinders and the two `Anchor` objects are not drawn; none of those is a live flight-scene part. Evidence is the census
only: the rule matches the object-and-renderer model but is not checked against the shipped game's rendering, hence
`[P]`. Dropped meshes also get no mesh filter, since nothing looks them up.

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
  byte                                     one byte — see the correction below
```

**Correction: the trailer is one byte, not `uint32` + `byte` [C — corrects this section].** Earlier drafts
read the trailer as `string; uint32; byte` (5 bytes after the string). Measured directly on every tag-2 chunk
the walk reaches (`t2trail` mode, 161 chunks): the value in that "uint32" position is not a field at all —
it is the **next chunk tag word**, and the real trailer is a single byte.

| Reading | What the next 4-byte token reads as, over 161 chunks |
|---|---|
| `string; uint32; byte` (old) | "naked" object header ×149, tag 1 ×7, tag 0 ×5 |
| `string; byte` (new) | **tag 0 ×149, tag 1 ×12 — a valid chunk tag in 161 of 161** |

The two readings consume the same total bytes whenever a 4-byte tag word follows, which is why the old one
survived corpus-wide byte-exactness testing. The arithmetic also cross-checks: the old "uint32" took the
values 1 (×80), 0 (×69), 256 (×11), 257 (×1), and those are exactly
`trailerByte + 256 × nextTagWord` for `trailerByte ∈ {0,1}` and `nextTagWord ∈ {0,1}` — a misalignment
signature, in the same family as the one §8.7 records for tag 25. **This is where 149 of the 157 "naked"
object headers of §8.9 came from**; the other 8 came from the tag-8 `N == 0` mis-sizing corrected in §8.8.1.
With both fixed, the naked-header construct does not occur anywhere in the corpus.

**140 of 144 chunks parse exactly** under this layout, with zero landing in the wrong place. The 4 failures
are unexamined structural outliers.

**Correction: the 4 failures were not structural outliers — they were an unstated constraint in the reader.
`keyCount` may legitimately be 0.** `muprobe`'s shared tag-2 parser rejects a curve whose `keyCount` reads
zero (`if (keys == 0) return -1`), on the unexamined assumption that an animation curve always has at least
one keyframe. Accepting a zero-key curve — and consuming nothing for it — makes those 4 chunks parse, and the
falsification test is at whole-file level rather than chunk level: three stock files that were previously not
byte-exact (`Squad/Parts/Engine/jetEngines/turboJet.mu`,
`Squad/Parts/Engine/rapierEngine/rapier.mu`, `Squad/zDeprecated/Parts/Engine/liquidEngineLV-909_v1/model.mu`,
plus `Squad/Parts/Aero/circularIntake/ConeIntake.mu`) consume **exactly** to the object-tree end once the
constraint is dropped, and no previously-exact file regresses. The failure mode is the one §8.2.1 already
warns about in a different guise: a plausibility check invented by the reader, not read off the data, that
silently rejects valid input. The `xforms` mode (`18-engine-part-data.md` §10.1) implements the relaxed
form; `walk` still carries the original, so the two disagree by exactly these four chunks.

One further observation from the same files, recorded because it contradicts a claim above: the seven-`uint32`
clip metadata block is **not** zero throughout the corpus. In `rapier.mu` the last of the seven reads `1`.
Nothing depends on the value — it is skipped — but "zero throughout the corpus" was an over-claim from a
narrower sample.

**What the skipped words mean, and how parts bind to clips, is in `21-part-animation.md`.** Briefly: curve word 0 is the target kind (0 transform, 1 material, 2 component; 13,098 of 13,098), and the clip block is six floats plus a wrap-mode word (`[P]`).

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

**Implementation note:** this project's own loader (`MuMeshExtractor`) carried the retracted 5-byte trailer until plan 079, which together with the §8.8.1 size gave 11 files the wrong object tree (157 fallback recoveries in 146 files); after the fix it is 0 of 702.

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

**Corollary that both muprobe and an earlier reading missed: when the sibling mesh has `vertexCount = 0`, a
tag-32 chunk is the tag word alone (4 bytes) — not a parse failure.** `walk`'s table treats
`LastVertexCount == 0` as "no mesh seen, cannot size this chunk" and stops. That is right when no mesh
preceded, and wrong for the zero-vertex stub meshes §8.2.2 already documents. Falsification test, again at
whole-file level: applying `size = 4 + 4 × vertexCount` unconditionally takes
`Squad/Parts/Utility/mk3CargoBay/ramp.mu`,
`SquadExpansion/Serenity/Parts/Science/RobotArmScanner/Assets/ROCArm_02.mu` and
`Squad/Spaces/mk2CockpitStandardInternal/model.mu` from non-exact to byte-exact, with no regressions —
raising the walker used by the `xforms` mode to **701 of 702**, the same figure and the same single residual
(`decouplerRadialHDM/model.mu`) as the independent clean-room reader of draft 9. Two readers converging on the
same count and the same residual from different code is the strongest available check on §8's chunk table.

Note this reassigns a guess from earlier drafts: **tag 2 is the animation carrier, not tag 9.**

### 8.12 Tag 9 — skinned mesh **[C]**

```
[9]
  uint32  materialCount           1 in all 29 objects **[P]** (layout for > 1 unobserved)
  materialCount × uint32          material-table indices, as tag 8's list (§8.8.1)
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

**Material indices (plan 102) [P].** The first word is a count and the next `count` words are indices into the file's material table; every one of the 29 skinned objects in 12 files has count 1 and an index below the file's material count. Distribution of the index: 0 in 19, 1 in 9, 2 in 1. The pairings agree with the object names wherever a name can judge it: a tail fin's `FLAG` uses its `Flag` material (not the wing's), a heat shield's `Shield` its inflatable material (not the fairing), a jet engine's `body` material 0 (the file's only one), `MiniDrill`'s `obj_base` the probe's diffuse (0 and 1 are particle materials), the grappling arms' `flagTransform` 0 and `sleeves` 1, and the launch clamp's `hose` `launchclamp` (not `truss`). Tag 9 has no tag 8, so these are the object's only material binding. **Correction:** earlier drafts read the two words as `1, 1 throughout`. That was a sample: both words happened to be 1 in the chunks first examined, and the second word was never measured across the corpus. Skipping it left the loader to draw the single submesh once per material in the file (the clamp hose with `launchclamp` and again with `truss`). The 29 of 29 in-range check is `SkinnedMaterials102Tests`.

**27 of 27 chunks parse exactly.**

`boneCount` matches the bone-name count exactly in every case — 2 for `FlagFin`/`FlagCtrlSrf`, 8 for
`Joint01`…`Joint_Inside`, 5 for a jet engine's nozzle bones. That agreement is what confirmed the header
offsets rather than merely fitting them.

**Sub-tag 20 is bone weights at 32 bytes per vertex**, which is exactly Unity's `BoneWeight` — four weights
plus four bone indices. **Correction (plan 335):** the 32 bytes are four (`int32` bone index, `float32` weight) *pairs*, not four weights then four indices; read the other way round, vertex 0 of `HeatShield.mu` gave bone indices of 1,032,806,400 (a float's bit pattern), and read as pairs every vertex of the 29 skinned meshes has weights summing to 1 and indices below the bone count (`SkinData335Tests`). The 64-byte bind poses are row-major (`m00 m01 m02 m03` first, translation in the fourth column, column-vector convention), and a bone's bind pose is its `worldToLocal` times the renderer's `localToWorld` at export, so a skinned vertex is drawn at the sum of weight x bone `localToWorld` x bind pose x vertex and the object that carries the mesh does not place it. It was solved by measuring the distance from tag 20 to the index marker and fitting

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

### 8.8.3 Tag 23 is a light **[P]** (plan 124 M1; census `tests/Periapsis.Data.Tests/LightTag23CensusTests.cs`)

*Derived from the bytes of the shipped `.mu` files only.* The earlier table row read tag 23 as
`uint32, six floats, 0xFFFFFFFF, float` and left it undecoded. The shape holds; the reading of the sentinel does not.

```
[23]                        40 bytes including the tag word
  uint32   type             0 or 2 (never 1)
  float    intensity        0 .. 10
  float    range            0.5 .. 1200
  float x4 colour R,G,B,A   R,G,B in [0,1]; A = 1
  uint32   culling mask     0xFFFFFFFF in most; a bit set otherwise
  float    spot angle       degrees, 1 .. 180 (format version 1: the integer 1 instead)
```

**Census (reference install).** 702 of 702 `.mu` files extract. **93 tag-23 chunks in 47 files**, every one 40 bytes
including the tag word. All 47 files are consumed byte-exact by the structural walker with that size (47 of 47), so no
chunk has another size. The earlier "48 (72 of 83)" (§6.1) was 40 plus two tag-1 close markers measured as one span;
the "11 off-size" spans were the same effect with other marker counts.

| Field | Distribution (denominator 93) |
|---|---|
| type | 2: 75; 0: 18; 1: 0 |
| intensity | 0 .. 10; 0: 10, 0.5: 10, 1: 9, 0.8: 6 (32 distinct) |
| range | 0.5 .. 1200; 1: 18, 3: 16, 2: 9, 15: 8 (32 distinct) |
| colour R, G, B | 93 of 93 in [0,1] (24, 41, 31 distinct) |
| colour A | exactly 1 in 93 of 93 |
| mask | `FFFFFFFF`: 68; `00828001`: 14; `00110000`: 9; `00000001`: 1; `00010000`: 1 |
| spot angle | 84 of 93 are finite in 1 .. 180 (30: 61; 60: 4; 50: 3; 107, 121.7, 49.6, 58, 63.7: 2 each; 135, 147, 170, 179 once); the other 9 are the integer 1 |
| format version | v5: 50, v4: 18, v3: 15, v1: 9, v2: 1 |

**Falsification tests run** (each could have failed; the hypothesis "tag 23 is a light" predicts all four):

| Test | Result |
|---|---|
| (a) a `ModuleLight` part's `lightName` names the owning object of a tag-23 chunk in its model | **14 of 14** parts (`spotlight` x10, `Spotlight` x4 on the gear, case-sensitive), and the extractor tree node of that name has `Light` set in 14 of 14 |
| (b) type takes only small integers | 0 or 2 in 93 of 93. Names agree: owners containing "oint" are type 2 in 35 of 35; owners containing "potlight" are type 0 in 15 of 15 |
| (c) colour floats in [0,1] | 93 of 93 for R,G,B; alpha 1 in 93 of 93. Names agree with the channel order: `light_1RED` (0.82, 0.11, 0.11), `light_3_naranja` (0.81, 0.59, 0.18), warm whites (1, 0.96, 0.88) |
| (d) range and angle positive and plausible | range > 0 and intensity >= 0 in 93 of 93; all 18 type-0 chunks have an angle in 1 .. 180 (50 .. 170); no angle above 180 |
| (e) oracle independent of the chunk: animation curves on light properties (`m_Intensity`, `m_Range`, `m_SpotAngle`, `m_Color.*`, kind component) target an owner | 16 of 20 target a tag-23 owner; the other 4 (`CockpitStandard.mu`, `Point light`, `m_Color.*`) target a path with no such object in the file (a stale curve, not a counter-example); 0 target an existing object that has no tag 23 |

**Labels.**

- **Chunk is 40 bytes and a light component: [C]** — (a), (e) and 47 of 47 byte-exact files.
- **Type: [P]** — 0 = spot, 2 = point, by the names above and by the angle behaviour (type 0 carries a varied authored
  angle, type 2 mostly the default 30). Value 1 (directional) never occurs, so that mapping is **[H]** and untested.
- **Colour order R,G,B,A: [P]** — range test plus the colour names above.
- **Intensity then range, in that order: [P]** — the other order puts values up to 1200 in the intensity slot and 0 in
  the range slot (ten chunks have a first float of exactly 0). Gear lights step both fields with part size
  (0.65, 0.70, 0.75, 0.80 and 600, 800, 1000, 1200).
- **Mask: [P]** — a variable `uint32` where the old reading had a constant. It is a layer bit set by its value
  distribution; no test ties individual bits to layers.
- **Spot angle: [P]** for type 0. Type 2 carries 30 in 61 of 75 and is unused there.
- **Version 1 tail: [H]** — all 9 version-1 chunks (all type 2) hold mask `00110000` and the integer 1 where later
  versions hold a mask and a float angle. The extractor decodes that angle as unused (0).
- **No enabled flag is stored.** The light's on/off state comes from animation (`m_Enabled`, `m_Intensity` curves).

**Consequence for a presenter.** The stored intensity is the authored base, not the lit value. The 10 `ModuleLight`
models with a `LightAnimation` clip store intensity 0 (8) or 2 (2) and animate `m_Intensity` from 0 up to 1 over the
dim time (curve end value 1 in 10 of 10); their lit intensity is the curve end, not the stored field. The four gear
models have no such curve and store 0.65 .. 0.80.

### 8.8.4 Tag 31 is a particle emitter, 294 bytes with its tag **[C for size, P for field meanings]** (plan 1389)

> **Plan 1444:** the head draws these emitters for engine and RCS effect entries (`MODEL_MULTI_PARTICLE`) that name a model outside the stock folder, scaled by the entry's `emission` and `speed` curves of the part's power; 77 of 77 distinct models of the test copy hold one.

*Derived from the bytes of 771 modded and 702 stock `.mu` files; field order and sizes follow the community's public description of the
format (the Blender importer `io_object_mu`, `mu.py`, class `MuParticles`, https://github.com/taniwha/io_object_mu, GPL; read as a
description of the layout, no code copied) and were checked against the data.* The earlier table said 298. **The 4 extra bytes were the
tag-1 close marker that follows the emitter in most files.** It stayed hidden in stock because the stock emitter chunk is followed by that
marker; in 111 of 771 files of a modded install (the particle meshes under `FX/`: plume core, glow, shock, RCS puffs, 70 parts' effects)
the object tree ends with the emitter and the **tag-10 material table follows directly**, so a 298-byte skip ate the table's tag word and the
reader stopped on the table's count ("unrecognised file-level token", 142 to 178 bytes left, the tail being the material record with a
particle shader, `_TintColor`, `_MainTex`, `_InvFade` and then the texture table). Nothing in the tail was a new layout: it is the ordinary
§5.3 / §7 material table and §5.4 texture table.

Payload after the tag word, 290 bytes, little-endian (`B` = one byte, `i` = int32, `f` = float32; vectors are 3 floats in the model's own axes):

| # | Field | Size |
|---|---|---|
| 1 | emit (`B`) | 1 |
| 2 | shape (`i`) | 4 |
| 3 | shape 3-D, 2-D, 1-D (3 f, 2 f, 1 f) | 24 |
| 4 | colour RGBA (4 f) | 16 |
| 5 | world space (`B`) | 1 |
| 6 | size min, max (2 f) | 8 |
| 7 | energy (lifetime) min, max (2 f) | 8 |
| 8 | emission rate min, max (2 i) | 8 |
| 9 | world velocity, local velocity, random velocity (3 x 3 f) | 36 |
| 10 | emitter-velocity scale, angular velocity, random angular velocity (3 f) | 12 |
| 11 | random rotation, animate colour (2 `B`) | 2 |
| 12 | colour animation: 5 RGBA keys (20 f) | 80 |
| 13 | world rotation axis, local rotation axis (2 x 3 f) | 24 |
| 14 | size grow (f) | 4 |
| 15 | random force, force (2 x 3 f) | 24 |
| 16 | damping (f) | 4 |
| 17 | cast shadows, receive shadows (2 `B`) | 2 |
| 18 | length scale, velocity scale, max particle size (3 f) | 12 |
| 19 | render mode (`i`) | 4 |
| 20 | uv animation: x tiles, y tiles, cycles (3 i) | 12 |
| 21 | count (`i`) | 4 |

Sum 290. **Test run (falsification):** with 294 the reader consumes **771 of 771** modded `.mu` files byte-exact (114 failed before: 111 this
section, 3 the depth limit below) and the stock install stays at 701 of 702 (the one residual of §8.9 unchanged). A sample emitter
(`ionArgon-0625-02-glow.mu`) decodes to sane values from the first field on: emit 1, shape 7, colour (1,1,1,1), size 0.4 to 0.4, energy 0.1 to 0.1,
emission 100 to 100, then plausible velocities, a five-key colour ramp inside 0..1, damping and uv tiles 1 x 1 x 1. Field *meanings* are `[P]`
(taken from the public description, plausible against the values, not tested by a render); the layout is `[C]`. The reader exposes the decoded
record as `MuParticleEmitter` (`data/Model/MuParticleEmitter.cs`) and counts emitters in `MuParseResult.ParticleEmitterCount`; the head does not
draw model-embedded emitters yet (its engine plumes are chosen by effect name, `EngineEffects`), listed as a follow-up in plan 1389.

**The depth limit was a reader error, not a property of the three reflector models.** `nfex-antenna-reflector-{large,huge,giant}-1.mu`
(0.4 to 3.4 MB left unread) failed with "object nesting depth exceeded" at 256: the reader consumed tag 1 as a payload-less chunk and carried on,
so each tag-0 sibling became a child of the one before it (§8.8's old row for tags 1 and 22, which §8.9.1 had already corrected in the spec but
not in the reader). The reflector dishes are 300 or more siblings of one parent, about a dozen levels deep. With tag 1 ending the object, as
§8.9.1 states, all three read byte-exact and the 256 limit stays as a guard against a runaway file; the corpus needs none of it (the object
paths in the reflectors' own animation clips are at most about a dozen names long). Byte consumption is unchanged, as §8.9.1 predicted.

### 8.9 Object termination **[C — resolved; supersedes an earlier draft of this section]**

An earlier draft of this section reported this as open, on the strength of a claim that **[C]**-labelled
fact that doesn't hold up: "a tag-0 chunk immediately precedes every child object, 1851 of 1851
occurrences." **That measurement was taken over too narrow a sample and is wrong as a general rule.** Direct
counter-evidence: independently locating every real object header by signature (§6.1) and looking at what
immediately precedes each one shows tag-0 runs of length 0 (no tag-0 at all) on a non-trivial fraction of
non-root objects, not just before the very first (root) object as the "1851" figure implicitly assumed.

**The actual mechanism, established by direct byte inspection and confirmed corpus-wide:**

1. **Tag 0 introduces a nested child**, exactly as before — its payload is a complete object record.
2. ~~**An object can also begin with no marker at all.**~~ **Retracted [C].** Earlier drafts of this
   section reported an "un-prefixed (naked) object header" construct: a valid object header appearing where
   a chunk tag was expected, with no preceding tag-0 word, on the evidence of `Base` in
   `mediumDishAntenna.mu` and `capsule` in `GenericSpace3/model.mu`. **There is no such construct.** All 157
   instances were the reader swallowing the tag-0 word that introduces the object, because two chunk sizes
   were measured as *distances to the next object header* rather than derived from the chunk's own layout:
   the tag-2 animation trailer (149 instances — §8.10) and the tag-8 zero-material renderer variant (8
   instances — §8.8.1). With both corrected, **every object in all 702 files is introduced by a tag-0
   marker, 0 naked headers corpus-wide**, and whole-file byte-exactness is unchanged at 701 of 702.
   *Why the earlier reasoning failed:* a chunk sized by "how far is it to the next thing I can locate
   independently" is guaranteed to be right about the distance and can be wrong about the boundary, and the
   error is invisible to every byte-consumption test. The naked-header rule was a real fix to a real
   symptom, applied one level too late — the symptom's cause was upstream, in the sizing.
   A reader that keeps the tolerant header test as a *fallback* loses nothing; a reader that relies on it is
   hiding a sizing bug.
3. **Some object records carry one extra `float` between the transform and the following chunk** — an 11th
   value after the normal 10-float transform. Earlier drafts described it as "always seen so far as exactly
   `1.0`". **That was a small-sample artefact.** Measured over all 702 files (`parenting` mode): **680
   objects carry it**, of which only 442 are bit-exact `1.0`. In **680 of 680** the value is bit-exactly
   equal to the **8th float of the transform block** — the first scale component under the §4 reading —
   including **182 objects whose scale is non-uniform**, so it is neither a constant nor a uniform-scale
   factor, and it is definitively **not a count of anything** (values include `1.0012`, `0.4048`, `0.5057`,
   `2.0933`). A parser must still check adaptively: if the bytes 40 past the name don't read as literal `24`,
   check 44 past instead. What the field *is* remains open, and it carries a live risk for a mesh importer —
   see §10 item 5.

**The termination rule as this section originally stated it:** an object's own chunk-reading loop consumes
known chunk tags (recursing into tag-0 children as before) until it hits a token that is *neither* a known
chunk tag *nor* the start of a valid object header. At that point it stops and returns control to its caller.
That rule reproduces the byte-consumption figures in the table below and is the rule the corpus-wide
validation was run under. **It is superseded for structural purposes by §8.9.1**, which identifies the real
terminator; the two are indistinguishable by byte consumption, and §8.9.1's is the one that yields the
correct tree.

**Corpus-wide validation**, full recursive descent requiring the root object to consume exactly
`[rootStart, objectTreeEnd)`:

| Rule | Files consumed byte-exact | Notes |
|---|---|---|
| Stop on first unknown tag (previous draft's best rule) | 467 of 702 (66.5%) | baseline |
| + recognise naked (un-prefixed) valid headers | 589 of 702 (83.9%) | **superseded** — the construct does not exist (§8.9 point 2); this row measures a workaround for the two sizing errors of §8.8.1 / §8.10, not a property of the format |
| + adaptive tolerance for the extra trailing float | 684 of 702 (97.4%) | |
| + smarter offset scoring (prefer whichever of +40/+44 bytes lands on *any* recognisable continuation, not just literal tag 24 — needed because tag 24 can be entirely absent, see below) | 685 of 702 (97.6%) | |
| + tag 8's real variable-length structure (§8.8.1) | **690 of 702 (98.3%)** | muprobe era |
| + multi-submesh `[19]` repeat, mesh sub-tag 20 bone-weight block, `vc=0` empty tag 20 (§8.2, §8.5) | **701 of 702 (99.9%)** | clean-room reader Round 3 |
| + tag-2 trailer = 1 byte (§8.10) and zero-material tag 8 = 12 bytes (§8.8.1), with tag 1 read as the object close marker (§8.9.1) | **701 of 702 (99.9%)** | draft 10 — unchanged, as predicted: these three corrections are byte-neutral. They change the *tree*, not the byte count |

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
| Genuinely unrecognised span between transform and mesh | **1** → **0** | `decouplerRadialHDM/model.mu` only; closed by tag 6 (plan 103) — see below |
| Previously “mesh fails to size” / multi-submesh / sub-tag 20 | 0 remaining under corrected rules | closed by G10–G12 |
| Tag 2 / tag 25 outliers cited in older drafts | 0 remaining under the clean-room 701/702 run | closed or absorbed |

Exactly **one** stock file remained non-byte-exact under a reader that implements this document through draft 9;
plan 103 closed it (below).

**The one open case, documented precisely rather than guessed further. [Closed by plan 103 — see "Closed" below; the
account that follows is kept as the record of what was unknown.]** In the same
`decouplerRadialHDM.mu`, a child object named `base` (itself reached correctly via the tag-24-absent fix
above) has a completely ordinary-looking 10-float transform ending at byte 11774, immediately followed by
one more repeated float (`1.2716`, matching its own scale field — the same "extra trailing float" shape
seen elsewhere), landing at byte 11778. What follows there is **not** tag 24, not a recognised chunk tag,
and not the mesh header either: seven `uint32`/float-sized words — `6`, then what read as four more
plausible floats, then two words that don't resemble floats or recognised tags — before the real mesh
chunk (`[7][13][328][1]`, correctly signatured) finally begins at byte 11806. That's exactly 28 unaccounted
bytes. Tag 23's shape (`uint32, six floats, 0xFFFFFFFF, float`, §8.8; the sentinel is in fact a variable culling mask, §8.8.3) was checked and ruled out — no
`0xFFFFFFFF` appears anywhere in the span. This is the last open thread from the termination investigation;
see `analysis-tools/muprobe/hexat` mode (`hexat decouplerRadialHDM 11725 11850`) to reproduce the exact bytes
without re-deriving the offsets.

**Closed (plan 103) — the gap is a box collider, tag 6 [P].** Re-reading the 28 bytes at byte 11778 of the same file
(base's transform ends with its repeated float there):

| Offset | Bytes | Reading |
|---|---|---|
| 11778 | `06 00 00 00` | tag **6** |
| 11782 | 0.04, 0.84, 1.79583 | three floats — **size** |
| 11794 | 0.0, 1.49e-8, 2.98e-8 | three floats — **centre**, zero to float noise |
| 11806 | `07 00 00 00`, `0d 00 00 00`, 328, 1, … | the mesh chunk, as above |

4 + 6 × 4 = 28 bytes, exactly the gap. Size-then-centre is the order a box collider's fields serialise in; the
alternative (centre then size) would give a 1.5e-8 m box 1.8 m away from its own object. A 0.04 × 0.84 × 1.80 m
box is a thin plate, the shape of `base` itself (scale 1.2732, 1, 1, rotated a quarter turn), which is why it reads
as a collider. The earlier "four plausible floats, then two words that don't resemble floats" reading split the
six floats at the wrong place: the second half is three float-noise values, not two non-floats.
Tag 6 is also an ordinary chunk (no length prefix, fixed 28 bytes), so a reader needs it in its object-chunk table;
the loader reads it into the object's box collider.

- **Falsification test run (plan 103):** with tag 6 read, all **702 of 702** `.mu` files extract with **0** naked-header
  recoveries, and tag 6 occurs in **1 of 702** files (1 chunk, format version 0) — `decouplerRadialHDM` only, so
  the label stays [P]: one instance cannot show the field order or that every version-0 file lacks the chunk. After
  the fix the file's material table is non-empty and `base` carries a visual mesh.
- Whole-file byte-exactness is by this project's loader (`MuMeshExtractor`); `analysis-tools/muprobe` `walk` measures
  object spans only and is unchanged by this chunk (5593 of 5613 spans before and after, the 20 stuck spans being
  mesh-chunk cases, not this file); its fixed-size table now lists tag 6 (28 bytes).
- **Correction (plan 1401): `MuReader` (the byte-exact walker behind the "701 of 702" figure) did not read tag 6.** The
  statement above says whole-file exactness is by `MuMeshExtractor`; the figure quoted in the tables (701 of 702) is
  `MuReader.ByteExact`, a different reader, and it kept `decouplerRadialHDM/model.mu` as its one residual because it
  stopped at byte 11778 on the tag-6 word. The earlier reasoning failed by assuming the two readers shared a chunk
  table. With tag 6 added to `MuReader` (28 bytes incl. tag): stock **702 of 702** byte-exact, modded copy (NF packs and
  dependencies) still **771 of 771**. The install-tier test that guards this was first written to tolerate a residual
  named `decouplerRadialHDM.mu`, a file name that does not exist (every stock model is `model.mu`), so it failed
  from the day it was added; it now requires 702 of 702.

Four things remain ruled out from the earlier investigation, unchanged by this resolution:

- **A chunk count after the transform.** Refuted outright: 702 of 702 files fail immediately.
- **A trailing child count.** Objects last in document order are necessarily leaves, so a trailing count would
  read 0 for all 246 of them; it reads 1 in 205 and 0 in 41. That field belongs to the renderer, not to an
  object footer.
- ~~**Tag 1 or tag 22 as a general terminator.**~~ **Half of this is overturned — see §8.9.1.** Tag 22 as a
  terminator is still refuted. **Tag 1 is the terminator**, and the reason the test recorded here missed it
  is instructive rather than merely embarrassing: it scored candidates by *byte-exactness*, and byte
  consumption is provably invariant under this choice, so "neither improves on stopping at an unknown tag"
  was a true measurement of a quantity that cannot answer the question. The lesson generalises to any
  structural hypothesis about nesting — score it on something that changes with the tree, not on where the
  cursor ends up.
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

**Addendum: the pattern this method note describes was real, its interpretation was not.** Every one of those
un-prefixed headers turned out to be a swallowed tag-0 marker (§8.9 point 2, §8.8.1, §8.10). The method
worked exactly as described — it found the stop points and decoded them correctly — and then stopped one
question short of asking *why* a marker was missing. Recorded because the lesson is about the method, not the
format: when an oracle tells you a token is missing, the cheapest hypothesis is that something before it
consumed the token, not that the format permits its absence.

---

### 8.9.1 Object close markers — the real terminator, and the parent of every object **[C — supersedes §8.9's "greedy" attachment rule and the doubt recorded against it]**

§8.9 established byte consumption and then said, correctly, that byte consumption is necessary but not
sufficient: the rule it published attaches every newly-read object as a child of whichever object holds the
parse cursor, and the section flagged that as unproven. **It was wrong, and the mechanism it was looking for
was already in the chunk table, mis-labelled.**

```
tag 1  =  end of this object's chunk list.
```

A reader consumes it and returns to its caller. **Tag 0 keeps its meaning unchanged** (a child object record
follows). A run of N consecutive tag-1 words therefore pops N levels with no special case — each caller sees
the next one in its own loop. Nothing else in the format changes, and §8.9's byte-consumption results carry
over untouched. With the two sizing corrections of §8.8.1 and §8.10 in place, the tolerant object-header test
§8.9 introduced is never needed on this corpus — every object arrives behind a tag-0 marker — so a reader may
keep it purely as a diagnostic that fires when a chunk has been mis-sized.

**Byte consumption is identical under either rule**, because a child that returns early leaves the cursor
exactly where a child that kept reading would have left it. That is precisely why the earlier draft could not
settle this, and why an earlier test recorded in this section — "tag 1 or tag 22 as a general terminator:
neither improves on stopping at an unknown tag" — was not the refutation it looked like. **It scored the
candidate on the one measurement that cannot discriminate.** Byte-exactness is 701 of 702 under both rules.

#### The self-check the rule makes, which the greedy rule does not **[C]**

Every non-root object must be closed by exactly one tag-1 marker, except objects still open when the object
tree ends — the writer simply stops rather than unwinding. So

```
tag1Count  ==  objects − 1 − endDepth
```

where `endDepth` is the depth of the deepest object still open when the tree region runs out. This is a
falsifiable arithmetic prediction about counts the parse produces independently, and it holds in **701 of
702 files**. The single exception is `decouplerRadialHDM/model.mu` — the one file that does not parse at all
(§8.9, §10 item 1) — so there is **no file in the corpus that parses and fails the marker account**. Marker
counts alone are never *more* than the account allows: the signed residual is zero in 701 files and −1 in
that one. `tag1Count == objects − 1` exactly (i.e. `endDepth == 0`, the writer unwound completely) in 644 of
702; the other 58 are all explained by a non-zero `endDepth`, not by missing markers.

#### Scored against every external oracle available **[C]**

Byte consumption cannot choose, so the rule was scored against four independent checks, corpus-wide, all 702
files. Rule A is §8.9's greedy rule; rule P is the close-marker rule above. Both runs use the §8.8.1 and
§8.10 sizing corrections, so the only difference is attachment.

| Oracle | Rule A (greedy) | **Rule P (close markers)** |
|---|---|---|
| Animation target paths consistent at **immediate-child** strictness, anchored at the animated object | 1,070 / 11,219 (9.5%) | **11,063 / 11,219 (98.6%)** |
| — same, excluding 94 paths naming an object absent from the file | 1,070 / 11,125 (9.6%) | **11,063 / 11,125 (99.4%)** |
| — same, unanchored (the published 14.8% figure's methodology) | 1,612 / 11,219 (14.4%) | **11,072 / 11,219 (98.7%)** |
| Animation target paths consistent at **any-descendant** strictness | 11,113 / 11,219 (99.1%) | 11,099 / 11,219 (98.9%) |
| Numbered-name series (`Col1`, `Col2`, …): member *k* is a **sibling** of member *k−1* | **0** / 1,623 (0.0%) | **962 / 1,623 (59.3%)** |
| — member *k* is a **child** of member *k−1* (the implausible reading) | 1,043 / 1,623 (64.3%) | 220 / 1,623 (13.6%) |
| Collider-bearing objects that are given children | 1,378 / 1,704 (80.9%) | **188 / 1,704 (11.0%)** |
| — objects carrying *only* collider chunks (no mesh, renderer, skin or animation) | 398 / 495 (80.4%) | **53 / 495 (10.7%)** |
| `18` §10.6's oracle: composed `+Z` of a `.cfg`-named thrust transform vs the invariant bottom-node direction | 19 / 40 | **38 / 40** |
| — composed `+Z` exactly `(0,−1,0)` | 26 / 56 | **52 / 56** |
| — composed thrust axis not axis-aligned at all | 13 / 56 | **3 / 56** |

The animation-path oracle is the sharp one, because it is the one the earlier draft already ran and reported
as damning: *ordering always right, spacing almost always too large* (99.6% any-descendant against 14.8%
immediate-child) is the signature of inserted levels, and under rule P the two figures collapse onto each
other, which is what "no inserted levels" looks like. The numbered-series and collider checks are
independent of animation data entirely and move by the same order of magnitude in the same direction. The
`18` §10.6 oracle is independent of the `.mu` file's own contents on one side — the target value is fixed by
the part's `.cfg` — and it was published as a refuted hypothesis (19 of 40); it is not refuted, it was
measured over the wrong tree.

**The reference case, reproduced.** `Squad/Parts/Engine/liquidEngineLV-T30_v2/Reliant_v2.mu` parsed as a
12-deep single chain `Shroud → Col1 → Truss → Col2 → Engine → Col3 → … → Col7 → thrustTransform → fairing`
under the greedy rule. Its close markers say:

```
Reliant_v2
  Shroud                (mesh, renderer)
    Col1                (collider mesh + mesh)      1 1  -> close Col1, close Shroud
  Truss                 (mesh, renderer)
    Col2                                            1 1  -> close Col2, close Truss
  Engine                (mesh, renderer, animation)
    Col3 Col4 Col5 Col6 Col7                        each: 1 -> close, then 0 -> next sibling
    thrustTransform                                 1 1  -> close it, close Engine
  fairing               (mesh, renderer)            1    -> close fairing; tree ends at the root
```

Twelve markers for twelve non-root objects, `endDepth = 0`, byte-exact. Four children on the root, one
collider under each of the two shrouded meshes, five colliders and the thrust transform under `Engine`. The
thrust transform's composed rotation is +90° about X and its composed `+Z` is `(0,−1,0)` — the part's own
bottom-node direction, which is what `18` §10.6 said the node geometry requires and could not obtain.
Reproduce with `ptree Reliant_v2.mu` (and `ptree Reliant_v2.mu A` for the old shape).

#### Correction (plan 403, 2026-10-20): the camera chunk is 45 bytes, and its object has a close marker like any other **[C]**

**Tag 30 was sized 49 bytes in every reader here. It is 45, and the 4 bytes after it are the object's own tag-1 marker.** This is §8.8.1's error again ("runs of `01 00 00 00` are not payload"), and it
was byte-neutral for the same reason: a 49-byte chunk and a 45-byte chunk followed by a 4-byte marker consume the same bytes. What it changed is the shape: an object whose close marker was swallowed
is never closed, so **every later sibling was read as its child**. The 88 camera objects of the install (all in the interior models of the `Spaces` folders, 88 in 20 files, none in a part's model) are the room's
portrait cameras, and the rooms with several of them (`pilotCamera_01`, `_02`, `_03`) were read as a chain: each camera the child of the one before, and the seats and lights after a camera the children of
the last. The third seat of the three-person pod was then placed at the pod's wall and its neighbours' seat meshes at the wrong places, the large lab's six cameras were a chain six deep, and a two-seat cockpit's seats landed
2,400 m away (two nested camera objects each carry a scale of about 100, and the seats hung from both).

*How it was found, and the numbers that settle it.* The camera chunk's bytes: after the tag, `01 00 00 00` (clear flags), the background colour as four floats (`0.19 0.30 0.47 0.0`), `ff ff ff ff` (culling
mask), one zero byte, `58.5` (field of view), `0.3` (near), `1000.0` (far), `0.0` (depth), and then `01 00 00 00 00 00 00 00 07 light_R`: a tag 1, then the tag 0 and the name of the next sibling.
After the fix, **no camera object is inside another camera object** (0 of 88; with the 49-byte size the Mk1-3's three cameras were a chain), the three cameras of the Mk1-3 pod are siblings, its three seats are siblings, and
**58 of 58 seat transforms of the crewed parts' rooms lie inside their room's bounding box** (49 of 58 before; `InternalFrame403Tests`). Byte consumption, and every number of §8.9.1's account, is unchanged.
`MuReader`, `MuMeshExtractor` and `MuTextureTable` carry the 45; `InternalSpace403Tests.A_camera_object_is_closed_by_its_own_marker_so_its_siblings_are_not_its_children` keeps it.

#### What is still not established **[P]**

- **62 animation paths in 6 files** disagree with the tree at immediate-child strictness while naming objects
  that do exist: `ROCArm_03.mu` (18), `TriBitDrill.mu` (14), `WeatherStation.mu` (10), `Size2LFB_v2.mu` (9),
  `MiniDrill.mu` (8), and one `thrustTransform/obj_gimbal` path (3). Five of the six are skinned,
  bone-driven models (tag 9), which is a specific enough residue to be a lead rather than noise: something
  about how an armature's objects are emitted may differ, or those particular paths may be stale. Not
  examined further.
- **A further 94 paths name a segment no object in the file carries** and are unresolvable under any
  parenting rule — the same residue §8.9 recorded as "46 unmatched paths" on a narrower count. `capsule/hatch`
  in `GenericSpace3/model.mu` is the clearest case: `hatch` does not exist anywhere in that file.
- **Whether the writer's model is "close the object" or "close the child list"** is not distinguishable here.
  Both produce this tree; the phrasing above was chosen because it needs no second concept.
- **Layer/tag agreement (§5.1) does not discriminate** and is recorded as a negative result: parent→child
  edges agree on Unity layer in 95.8% (5,359/5,592) of cases and sibling pairs in 96.3% (13,116/13,618).
  Those are indistinguishable, under either rule, so a layer-based heuristic would have been worthless. Worth
  stating because it looked promising a priori.

#### Tooling

```
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> parenting both
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> t2trail
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> chunkseq <file>
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> ptree <file> [A]
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> xformsp "*" > xformsP.tsv
python3 analysis-tools/enginethrustaxis.py <GameData-path> xformsP.tsv     # re-runs 18 SS10.6 unchanged
```

Four new small modes, no existing mode altered (`Xform.cs`'s chunk sizing was made callable, not changed):
`parenting` scores the rules against all four oracles with denominators; `t2trail` is the tag-2 trailer
measurement of §8.10; `chunkseq` prints an object's own chunk-tag sequence, which is what made the close
marker visible at all; `ptree` prints the resulting tree with composed transforms; `xformsp` emits the
`xforms` schema under rule P so `18`'s existing cross-check can be re-run against the new tree with no
change to its scoring code.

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

1. ~~**`decouplerRadialHDM/model.mu` only**~~ — **closed by plan 103 [P]**: the 28-byte span after child `base`'s
   transform is tag 6, a box collider (size xyz, centre xyz; §8.9 "Closed"). It was the sole remaining whole-file
   residual (**701/702**); the loader now parses **702/702**. One instance in the corpus, hence [P].
2. ~~**True parent/child depth**~~ — **closed in draft 10; see §8.9.1.** The mechanism this item asked for
   ("what terminates an object's chunk list") is **tag 1**, which §8.8 had recorded as a payload-less marker
   of unknown purpose. A reader that treats it as "end of this object's chunk list, return to caller" and
   otherwise changes nothing produces a tree that satisfies every external oracle available, at the same
   701/702 byte-exactness:

   | | greedy rule | close-marker rule |
   |---|---|---|
   | animation paths at immediate-child strictness | 9.5% (1,070/11,219) | **98.6% (11,063/11,219)** |
   | numbered-name series read as siblings | 0.0% (0/1,623) | **59.3% (962/1,623)** |
   | collider objects wrongly given children | 80.9% (1,378/1,704) | **11.0% (188/1,704)** |
   | `18` §10.6: composed thrust axis vs node direction | 19/40 | **38/40** |

   The rule also makes an arithmetic prediction the greedy rule does not — `tag1Count == objects − 1 −
   endDepth` — which holds in **701 of 702 files**, the exception being the one file that does not parse at
   all (item 1). Residual: 62 animation paths in 6 files (5 of them skinned/armature models) still disagree
   at immediate-child strictness; a further 94 paths name objects absent from their file and are
   unresolvable under any rule. Two byte-neutral chunk-sizing errors were found and corrected in the course
   of this and are the reason the "naked object header" construct of §8.9 no longer exists (§8.8.1, §8.10).
3. ~~**Shader index → shader name** for 13 of the 14 old-format indices (§7.2).~~ **Closed in plan 055.**
   All 14 indices decoded into property lists (370/370 exact); property-name assignments [P] from
   signature matching. `_BumpMap` role [P, strong]: 65/65 distinct bump textures satisfy the
   per-pixel unit-normal constraint (alpha/green-packed), vs 4/249 main textures. Exact name matches
   to §9 shaders remain [P].
4. **Remaining unidentified fields:**
   - Tag 8's two leading flag bytes (§8.8.1) — distribution known; meaning still unknown.
   - The **2**-byte suffix when tag 8 has zero materials (§8.8.1; was recorded as a 6-byte constant, which
     was wrong — the last four bytes are the following chunk tag).
   - **The constant `13`** in the mesh header — invariant; purpose unknown.
   - Constant `21` before bind poses in bone-weight blocks (§8.2.2 / §8.12) — value known, purpose unknown.
5. **The 11th transform float, and the scale-axis ambiguity it creates** (§8.9 point 3). 680 objects carry an
   extra `float` between the 10-float transform and the following chunk, and in **680 of 680** it is
   bit-exactly equal to the 8th float of that block. Two readings fit every byte: `scale(3)` followed by a
   redundant copy of `scale.x`, or an unknown float followed by `scale(3)`. They agree for the 498 objects
   whose scale is uniform and **disagree by a cyclic permutation of the scale axes for the other 182**, so a
   mesh importer can silently scale 182 objects along the wrong axes. What would settle it: an oracle that
   fixes an expected scale independently. The obvious candidate — comparing which axis carries the odd value
   against the unambiguous 10-float records as a control — **does not discriminate**: the control
   distribution is nearly flat (odd axis X 278, Y 217, Z 279, all-three-different 245), so it cannot
   distinguish reading A's (25, 12, 76, 69) from reading B's (12, 76, 25, 69). A behavioural observation, or
   a file that animates a scale channel on such an object, would.
   *Checked 2026-10-14 (owner accepted, no longer tracked as a bug):* `structuralIBeam200Pocket` / `ibeam2` — mesh 3.213 m
   along Z; reading A's (1, 1, 0.5) renders it 1.606 m, matching its attach-node span (±0.8025 m), where reading B would
   give 3.213 m. `telescopicLadder` (`ladderTelescopic`, Box001–007) renders as the reference does under reading A; both
   readings give the same taper there, so it does not discriminate. Reading A stays `[P]` for the others.

**Resolved in draft 10, previously listed as open:**
- ~~True parent/child depth~~ — tag 1 is the object close marker (§8.9.1); item 2 above.
- ~~The tag-2 trailer's `uint32`~~ — it was the following chunk tag; the trailer is one byte (§8.10).
- ~~The "constant 6-byte tail" of a zero-material tag 8~~ — 2 bytes plus the following chunk tag (§8.8.1).
- ~~"Naked" un-prefixed object headers~~ — the construct does not exist; 157 instances were the two sizing
  errors above swallowing tag-0 markers (§8.9 point 2).
- ~~The 11th transform float is "always exactly 1.0"~~ — it is not; it equals the 8th transform float in
  680 of 680 (§8.9 point 3). What the field *means* is still open, promoted to item 5.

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
| Whole files byte-exact (termination + mesh corrections, draft 9; unchanged by draft 10) | **701 of 702 (99.9%)** |
| Whole files parsed by this project's loader with tag 6 read as a box collider (plan 103) | **702 of 702**, 0 naked-header recoveries |
| Files where `tag1Count == objects − 1 − endDepth` (the close-marker account, §8.9.1) | **701 of 702**; the exception is the one file that does not parse |
| Objects walked corpus-wide | 6,296 |
| Un-prefixed ("naked") object headers, after the §8.8.1 / §8.10 sizing corrections | **0** (was 157) |
| Animation target paths containing `/`, over byte-exact files | 11,219 |
| — consistent at immediate-child strictness, close-marker rule / greedy rule | **11,063 (98.6%)** / 1,070 (9.5%) |
| — naming a segment absent from their own file (unresolvable under any rule) | 94 |
| — residual disagreements, non-dangling | 62, in 6 files (5 skinned) |
| Numbered-name series pairs read as siblings, close-marker / greedy | **962 of 1,623 (59.3%)** / 0 (0.0%) |
| Collider-bearing objects given children, close-marker / greedy | **188 of 1,704 (11.0%)** / 1,378 (80.9%) |
| Unity-layer agreement, parent→child vs sibling pairs (non-discriminating) | 95.8% (5,359/5,592) vs 96.3% (13,116/13,618) |
| Objects carrying the 11th transform float | 680; equal to the 8th transform float in **680 of 680** |
| — of those, scale uniform / non-uniform | 498 / 182 |
| Tag-2 chunks whose trailer reading lands on a valid chunk tag (§8.10) | **161 of 161** under `string; byte`; 12 of 161 under `string; uint32; byte` |
| Whole files byte-exact (muprobe termination only, draft 7–8) | 690 of 702 (98.3%) |
| Distinct chunk types with known extents | 18 |
| Tag-2 (animation) chunks parsing exactly | 140 of 144 |
| Tag-9 (skinned mesh) chunks parsing exactly | 27 of 27 |
| Tag-32 (per-vertex array) size / mesh vertex count | 4.00 across all 29 |
| Chunk sizes over-estimated anywhere in the corpus | 0 |
| Mesh vertices sampled for array identification | 90,373 |
| Distinct shader names referenced | 27 |
| Distinct material property names | 63 |
| Old-format files (v0–3) with at least one material | 259 of 702 (37%) |
| Old-format materials decoded (plan 055) | **370 of 370**, 0 unconsumed bytes |
| Old-format texture slots valid | **481 of 481**, 0 invalid, 0 non-finite |
| Distinct `_BumpMap` textures passing the unit-normal test (A/G-packed) | **65 of 65** (R = 0.5 in 62, R = 1 in 3) |
| Distinct `_MainTex` textures passing it (control) | 4 of 249 |
| `_BumpMap` slots same texture as `_MainTex` | **0 of 71** |
| Distinct Unity tag strings | 3 |
| Animation target path strings | 12,383 |
| Texture references by extension | 714 `.mbm`, 393 `.png`, 234 `.tga` |
