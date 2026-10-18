# Scene Data and Planetary Textures — Unity `SerializedFile` Format

**Status:** draft 16 — **new in draft 16: §7.20 decodes `AudioClip` (`classId 83`)** and its `uint64`
streamed-resource pointer — the audio counterpart to §7.3/§7.4's `Texture2D`/`StreamingInfo` pair, with the
FSB5 bank the pointer lands in specified in `08` §2.2. Validated on all **187** clips at zero anomalies
against five oracles: exact byte consumption as a single slop bucket at 0 (**187 of 187**); the pointer
landing precisely on an `FSB5` signature (**187 of 187**); **cross-description agreement between two
unrelated files** — frequency, channels and duration as stored in the `SerializedFile` against the same
three reconstructed from a packed bitfield in the FSB5 sample header, **187 of 187** each, duration to
within 1.02 × 10⁻⁵ s; bank self-tiling (**187 of 187**); and **complete blob coverage — 0 unclaimed and 0
overlapping bytes across all six `.resource` blobs, 190,382,560 bytes**, confirming the one-bank-per-clip
hypothesis outright. The real codec split is **114 PCM16 / 73 Vorbis**, and §7.20.6 corrects a preliminary
reading in place that found two `.resource` blobs where there are six.
**Draft 15: §7.19.9 decodes `SkinnedMeshRenderer`'s own tail** (`m_Mesh`, bones,
blend shapes, bounds), closing the gap `036c-facility-catalogue.md` named for its 12 facility skinned meshes —
**8,507 of 8,507** parse at zero slop, `m_Mesh` reaches a real `Mesh` on **8,507 of 8,507**, every `m_Bones`/
`m_RootBone` entry (28,861 + 8,507) resolves to a `Transform`.

Previously, draft 14: **§8 item 19 is closed in full**, which unblocks the product repo's plan 036e (textured
ground facilities). §7.18 decodes **`Material.m_SavedProperties`** and everything between
it and `m_Shader` (parts (a) and (c)); **§7.19 decodes `Renderer`/`MeshRenderer`**, making `m_Materials` a
real `vector<PPtr<Material>>` rather than §7.12's blind-scanned lone pointer, and establishes the
material→submesh rule via `m_StaticBatchInfo` (part (b)) — **3,806 of 3,806** renderers parsed at zero slop,
**5,480 of 5,480** material references resolving to `classId 21`, and `17` §8.3's **616 / 603** discrepancy
accounted for item by item (§7.19.8). Validated on all **1,149** `Material` objects in the corpus against four independent oracles: exact
byte consumption as a **single-bucket** slop histogram (**1,149 of 1,149** at `diff = 0`, no tolerance);
class agreement on **2,678 of 2,678** non-null `m_TexEnvs` references, **0** of them dangling — 2,668 to
`Texture2D` and **10 to `Texture2DArray`/`Cubemap`/`RenderTexture` under property names that imply exactly
those classes**, which is the section's strongest single result because the field is `PPtr<Texture>` and a
semantic pairing of that kind cannot arise from a misaligned read; property-name recurrence (`_MainTex` ×807
across 16 unrelated files, `_Color` ×1,100 across 16, **0 of 26,648** names non-ASCII); and **900 of 900**
resolved textures re-parsing under §7.3 with no format outside Unity's enum. §7.18.4 checks for `20` §8's
specific failure mode — a sub-block empty on every instance, therefore mis-sizable without symptom — and
reports that **no sub-block is empty corpus-wide** (the thinnest, `m_DisabledShaderPasses`, is exercised on
exactly **1 of 1,149**), while **declining to promote two fields**: `m_DoubleSidedGI` is invariant and sits
inside an alignment run that absorbs its byte count, so it stays `[P]` with the falsifying evidence named.
§7.18.5 censuses where the facility textures live: **178 of 178 are `.resS`-streamed, 0 inline, 0
`.resource`**, across **two** containers, **179.5 MiB stored but 441.4 MiB resident** — a 2.5× gap that is
entirely the 28 crunched textures. §7.11's "not decoded here" is corrected in place. **Draft 13:** §7.17 decodes the **`SerializedFile` externals table**, closing
§8 item 8 and with it the last container-level structure this document left unread. Layout validated by exact
landing at `20 + metadataSize` on **39 of 39** files; the indexing base is proved **1-based** by exhaustive
fit rather than assumed — **13,919 of 13,919** external `PPtr`s resolve fully (index in range, target file
present, target `pathId` present in the target's object table) against **874 of 13,919** for 0-based — with
three further independent confirmations (class agreement 13,919 of 13,919; `pathName` plausibility 20 of 20;
the `scriptTypes` array 1250 of 1250, all landing on `MonoScript`). Both things it was blocking are resolved:
§7.17.5 reads the home body's and its major moon's scaled-space `Material`s (`NewKerbinScaledSpace`,
`MunScaledSpace`, both in `sharedassets2.assets`), confirming a prediction §7.12 made *before* the table was
decoded and filling in that section's blank row; §7.17.6 resolves all 37 external facility meshes and
**refutes `17-ksc-facility-data.md` §6's `[P]` for 33 of them** — only 4 are engine-builtin primitives, the
other 33 are ordinary authored meshes in `sharedassets0.assets`, two of them over 130 KB. §7.17.4 identifies
the list `scriptTypeIndex` indexes and **corrects §4's own correction in place** (`-1` *is* a sentinel; what
was wrong was using it to gate field *presence*). §2's C-string claim and §8 items 7 and 9 are corrected or
narrowed in place. **Draft 12:** §6.1 identifies which named scene each bare `level0`–`level17`
file is, by reading `globalgamemanagers`'s `BuildSettings` scene-path list (`Assets/_Scenes/kspMainMenu.unity`
for `level2`, etc.), cross-validated against `17-ksc-facility-data.md`'s independently-derived
`level5`/`level10`/`level11` identifications. Confirms the main menu is its own dedicated scene, not the
space-centre or flight scene reused. **Draft 11 overturns draft 10's headline negative result.** §7.7 and §7.10 concluded
that no stored elevation data exists anywhere in this corpus. **That conclusion was wrong**, and both sections
now carry corrections in place naming the failure mode: they searched exhaustively for a `Texture2D` and
reported the result as though it covered every possible mechanism. Elevation, colour and surface-index maps are
stored as **game-authored `ScriptableObject` `MonoBehaviour`s holding raw length-prefixed byte arrays** — no
Unity texture class involved. §7.13 specifies that format and validates it across all 25 instances on four
independent checks at zero anomalies; the home body's is `kerbin_height_new`, 4096×2048×1 byte. §7.13.3
profiles the corpus's largest data object, an 8192×4096×3 map the home body's `_TextureAtlas` binds to four
otherwise-unexplained `Blend` materials, and shows by whole-payload statistics (27/159/26 distinct values per
channel; 1,145 distinct tuples in 33.5 M texels) that it is a surface-index-and-blend map, not an image. §7.14
decodes the **24-byte header shared by every PQS sub-component**, corpus-validated over 279 components, and
with it `_TextureAtlas`, `_PQSROCControl` (a clean negative: it references nothing), `_CoastlineLOD` (present
on exactly the three ocean bodies) and `_Height` (which is what binds a body to its elevation map). §7.15
decodes the land-class/scatter component: the home body's 11 terrain land-class names (not the player-facing biomes — §7.22 is the biome map), two RGBA colours per class at an
exactly-repeating offset (324 bytes, 11 of 11 name lengths), and per-biome scatter `Material`/`Mesh`
references. **`10-presentation-layer.md` §1.3 / ADR-013 cites the withdrawn finding and needs revisiting**
(§8 item 0). Everything below this paragraph is draft 10's status text and remains accurate: the container format (header, type table, object table) is specified and corpus-validated
at zero anomalies. `Texture2D`'s own field layout, including the `StreamingInfo` trailer, is specified and
corpus-validated at zero anomalies (§7.3), and the `.resS`/`.resource` read it points at is validated against
every streamed texture in the corpus by exact size arithmetic (§7.4) — texture pixel *location* is fully
closed; block-format pixel *decode* is unstarted implementation, not RE (§7.4 closing note). `GameObject` and
its `m_Component` array are decoded and corpus-validated at zero anomalies (§7.5). `CelestialBody` and PQS
are identified by corpus-wide `scriptId` recurrence (§7.6): 17 `CelestialBody` instances (the exact stock
roster), 18 PQS instances (one per solid-surface body plus three oceans). **PQS terrain colour/normal data is
confirmed to be a `Material`→`Texture2D` reference, not a separate blob** (§7.7) — no new format to
reverse-engineer there. `MonoBehaviour`'s own base-class fields are decoded and corpus-validated across all
12,631 instances in the corpus (§7.8), strictly (§7.8's correction). `Transform`'s own fields, including the
parent/child scene hierarchy, are decoded and corpus-validated at zero anomalies (§7.9). **Elevation/geometry
is now checked exhaustively, not just scoped as out-of-band: no `Texture2D` reference exists anywhere in a
body's height-generating component hierarchy either** (§7.10) — this document has checked every place a
stored heightmap could structurally live and found none. **`CelestialBody`'s own numeric fields (radius,
surface gravity) are decoded and cross-checked against a public reference — see the dedicated
`15-celestial-body-data.md`.** PQS's own numeric fields remain unstarted. **`Material`'s own fields
(`m_Name`, `m_Shader`) are decoded** (§7.11), showing PQS selects among a small closed set of shared
quality-tier shaders per body — but `Shader`'s own on-disk layout does not match its public type-tree
description and is not decoded; no literal shader name is claimed anywhere in this document. **Every body's
scaled-space (orbit-view) texture is now located, structurally rather than by name** (§7.12) — all 16 exist
at appropriate resolution (up to 8192×4096); 10 of the 16 use category-based generic names
(`gp1minormoon*`, `dwarfplanet*`, etc.) rather than the body's own name, which is why a name-based search
finds only some bodies. **§7.12 includes an in-place correction**: its first draft was compiled by manually
cross-referencing separate command outputs and got several rows wrong because two bodies (`Kerbin`, `Mun`)
silently failed to resolve at all; a single-pass tool fixed this, and also found a genuine anomaly
(`Minmus`'s scaled-space material/texture are named after `Mun`) plus corpus evidence (checked against a
diffuse-texture negative control) that each body's second scaled-space texture is a normal map, not a
heightmap.
**Derived from:** the 39 files directly under `KSP_x64_Data/` that are not `.resS` or `.resource` payload
files — `globalgamemanagers`, `globalgamemanagers.assets`, `level0`–`level17` (18 files), `resources.assets`,
`sharedassets0.assets`–`sharedassets17.assets` (18 files) — reference install, Steam build `03190`.
**Deliberately not consulted:** the game's own asset-loading code. The container itself, Unity's
`SerializedFile` format, is treated the same way document `08` treats `UnityFS`: a third-party engine format
owned by Unity Technologies, not the original game, so general public knowledge of its existence and rough
shape (a header, a type table, an object table, external `.resS` streaming) was a legitimate starting
hypothesis — but every field layout claimed at `[C]` below was independently derived and validated against
this corpus (self-checking header fields, exhaustive object-table tiling, and landmark strings), not assumed
from that public knowledge. This is the same distinction §1.1/§3 of `06-terminology.md` draws for data-contract
identifiers: the container shape is Unity's; the bytes inside it are the game's, and only the latter is the
actual reverse-engineering target here.

Confidence labels as in `04-specification-standard.md`.

---

## 1. Role and relationship to document 08

Document `08` identified `GameData/**/*.ksp` as Unity `UnityFS` AssetBundles — a *distribution* container used
for the in-game encyclopaedia, fonts, and two content bundles. This document covers a different, larger part
of the reference install: the main compiled scene and resource data directly under `KSP_x64_Data/`, which
uses Unity's `SerializedFile` format instead. `SerializedFile` is also what lives *inside* a `UnityFS` bundle
once decompressed (§08 §1.4's "node payloads ... a type-tree plus object table" is exactly this format), so
this document's findings apply to both, but everything below was derived and measured against the
`KSP_x64_Data/` files specifically.

This is where celestial-body scene content and surface/scaled-space textures actually live. They are **not**
in `GameData` as loose files — confirmed by name-pattern search across the whole `GameData` tree, which found
nothing celestial-body-related beyond incidental filename collisions (e.g. `MunOrBust.dds`, an achievement
icon, not a moon texture).

---

## 2. Primitive encodings **[C]**

| Type | Encoding |
|---|---|
| integer | 32-bit, endianness given by the header's endianness byte (see §3) |
| string (`m_Name` etc.) | `int32` length prefix, ASCII payload, no terminator, padded so the *next* field starts 4-byte aligned |
| C string | NUL-terminated ASCII. Used in the fixed header (§3) and throughout the metadata *tail* — the externals table and its neighbours (§7.17.1). Never in an object's own data span |

The header's first four fields are **always big-endian**, regardless of the endianness byte that follows them
— the same two-tier convention document `08` found in `UnityFS` (§08 §1.3: "header integers are big-endian,
unlike every other format in this game"). Here it is more precise: only the four leading `uint32`s are
unconditionally big-endian; everything from the endianness byte onward follows whatever that byte says. All
39 files in this corpus set it to `0` (little-endian), so no big-endian metadata has been observed, but a
loader must not assume that holds for every Unity build.

---

## 3. File header **[C]**

```
0x00  uint32  metadataSize     big-endian, unconditionally
0x04  uint32  fileSize         big-endian, unconditionally — self-checking: must equal the file's actual length
0x08  uint32  version          big-endian, unconditionally
0x0C  uint32  dataOffset       big-endian, unconditionally
0x10  byte    endianness       0 = little-endian for everything from here on
0x11  byte[3] reserved
      cstring unityVersion     NUL-terminated, e.g. "2019.4.18f1"
      int32   targetPlatform   Unity's public BuildTarget enum
      bool    enableTypeTree
      int32   typeCount
      ...     type table (§4), then object table (§5)
```

**`fileSize` is the oracle that anchors this whole format**, in the same role the object-header signature
played for the model container (`02` §6.1) and the trailer-at-EOF played for the texture table (`03`). It was
checked against the actual on-disk length of every one of the 39 files: **39 of 39 match exactly**, with sizes
ranging from 4,121 bytes (`sharedassets1.assets`) to 552,175,132 bytes (`sharedassets9.assets`). This is
strong enough to promote the whole header layout to `[C]`, per the `04` §2 calibration bar ("what result
would falsify this, and did I run it?").

**Every other header field is also uniform across the whole corpus**, which is itself informative: `version =
21` (39/39), `unityVersion = "2019.4.18f1"` (39/39, consistent with the `AssetBundle`-producing versions
already recorded in `08` §1.1), `targetPlatform = 19` (Unity's `StandaloneWindows64`, matching the shipped
executable), `endianness = 0` (39/39), `enableTypeTree = false` (39/39). No format-version variation exists in
this corpus, unlike the model container's six simultaneous versions (`02` §3) — one layout covers all of it.

`enableTypeTree = false` matters for scope: it means these files do **not** self-describe each class's field
layout (no embedded type tree nodes). Reading the *contents* of any given object — what fields a
`MonoBehaviour` or `Texture2D` actually carries, byte for byte — requires knowing that class's layout for
Unity 2019.4.18f1 from outside this corpus. That is out of scope for this draft; see §7.

---

## 4. Type table **[C]**

Immediately after `typeCount`, `typeCount` entries follow with no padding between them:

```
int32   classId
byte    isStrippedType
int16   scriptTypeIndex
        byte[16] scriptId      -- only present when classId == 114 (MonoBehaviour)
byte[16] oldTypeHash
```

**Verified two ways.** First, walking `level0`'s 74-entry type table with this layout lands the read head
exactly on a plausible `objectCount` field (`220`) at the byte immediately following the last entry — no
gap, no overshoot. Second, and more strongly: an earlier draft of this reading gated the extra 16-byte
`scriptId` on `scriptTypeIndex != -1` rather than `classId == 114`, because the `-1` value looked like an
obvious "no script" sentinel. **That was wrong** — `scriptTypeIndex` turns out to be a plain 0-based index
into an internal per-file script list, not a signed sentinel field, and every value from 0 up to the
type-table's own MonoBehaviour count occurs somewhere in the corpus (checked up to 331). Gating on it instead
of on `classId` corrupted every file with more than a handful of `MonoBehaviour` types — masked at first
because the *first twelve* type entries in `level0` happen to have no script hash either way, which is what
made the wrong hypothesis look right until a larger, `MonoBehaviour`-heavy file (still `level0`, entries
12–73) was checked. Switching the condition to `classId == 114` fixed every file at once (see §6's
corpus-wide table). This is the same class of error `04` §2 warns about: a claim that held for the sample
examined and broke on a wider one.

**Second correction, to the correction above.** The list `scriptTypeIndex` indexes is now decoded — it is the
`scriptTypes` array that precedes the externals table (§7.17.1), validated at 1250 of 1250 — and with it in
hand, the sentence "not a signed sentinel field" is wrong: `-1` does occur (2 of 1252 `MonoBehaviour` type
entries, both with an all-zero `scriptId` and an all-zero `oldTypeHash`) and does mean "this entry names no
script". The `classId == 114` gate above is unaffected and still correct. Full evidence and the reason the
earlier reasoning failed: §7.17.4.

`classId` values observed are Unity's own public class IDs (`GameObject` = 1, `Transform` = 4, `MonoBehaviour`
= 114, `Texture2D` = 28, `Mesh` = 43, `Material` = 21, `Shader` = 48, `AudioClip` = 83, and others) — **`[P]`,
not `[C]`**: these numeric-ID-to-name mappings are Unity's own public documentation, not derived from this
corpus, and the ones without a name attached below have not been individually confirmed against corpus
content beyond "the count is plausible for a game scene."

---

## 5. Object table **[C]**

Immediately after the type table:

```
int32    objectCount
         padding to the next 4-byte boundary       -- see the alignment note below
objectCount x:
  int64  pathId
  uint32 byteOffset      -- relative to dataOffset
  uint32 byteSize
  int32  typeId          -- index into the type table (§4), not a raw classId
```

**The alignment padding is required and was found by a concrete symptom, not by guessing.** Reading the
object array immediately after `objectCount` with no padding produces `pathId` values that are exact
multiples of 256 (`256, 512, 768, 1024, ...` instead of `1, 2, 3, 4, ...`) and `byteOffset`/`byteSize` values
inflated by roughly three orders of magnitude — every read landing exactly one byte early. `level0`'s type
table happens to end at byte 2735, and `2735 + 4 = 2739` is not a multiple of 4; the fix is to round up to
the next 4-byte boundary (2740 in this case) before reading the object array. After that fix, `level0`'s 220
objects read as `pathId = 1, 2, 3, ..., 220` with sane byte offsets, and every downstream check passes (§6).

**Object spans tile the data section exactly.** Sorting a file's objects by `byteOffset` and walking them in
order, each object's `byteOffset + byteSize` either exactly equals the next object's `byteOffset` or falls
within 7 bytes of it (Unity pads individual objects to 8-byte alignment within the data section), and the
last object's end matches `fileSize - dataOffset` under the same tolerance. **This holds for all 39 files —
zero exceptions** — which is the acceptance-bar validation this table needed (`04` §3).

`pathId` is a per-file object identifier (not globally unique across files); `typeId` indexes into this same
file's type table, not a global class registry.

**The metadata region does not end here.** The object table is followed by the script-type list and the
**externals table** — the list of other `SerializedFile`s this one references, which is what gives meaning to
a `PPtr` with a nonzero `m_FileID` (§7.5). That structure, its exact-landing validation, and the indexing
rule are specified in **§7.17**; it belongs logically with this section and sits in the §7 family only because
it was derived later. Everything claimed in §3–§5 was validated using internal (`m_FileID == 0`) references
only, and §7.17 does not change any of it.

---

## 6. Corpus validation

| Check | Result |
|---|---|
| Header `fileSize` matches actual file length | 39 of 39 |
| Object table parses without a decode error | 39 of 39 |
| Object spans tile `[0, fileSize − dataOffset)` exactly (≤7-byte padding tolerance) | **39 of 39** |
| Distinct `version` / `unityVersion` / `targetPlatform` / `enableTypeTree` values | 1 each, uniform |

Zero anomalies across the whole 39-file corpus for the container-level format (header, type table, object
table). This does **not** cover object *contents* (§3's `enableTypeTree = false` caveat) or the external
`.resS`/`.resource` streams, which are separate, larger, and not yet started.

---

### 6.1 Which scene each `level*` file is **[C]**

`level0`–`level17` (§1's corpus) are bare Unity build scenes, identified only by build index in their
filename. `globalgamemanagers` (not `.assets`) stores the `BuildSettings` object's own `m_Scenes` array —
scene asset paths as length-prefixed strings, in build order — found by a plain string scan (`assetprobe`'s
`strings` mode) for `.unity`, landing on a single unbroken run of exactly 18 entries starting immediately
after a `\x1f\x00\x00\x00` (31, the first path's length) header:

| Build index → file | Scene asset path |
|---|---|
| `level0` | `Assets/_Scenes/ksploading.unity` |
| `level1` | `Assets/_Scenes/loadingBuffer.unity` |
| `level2` | `Assets/_Scenes/kspMainMenu.unity` |
| `level3` | `Assets/_Scenes/kspsettings.unity` |
| `level4` | `Assets/_Scenes/kspcredits.unity` |
| `level5` | `Assets/_Scenes/spaceCenter.unity` |
| `level6` | `Assets/_Scenes/editor.unity` |
| `level7` | `Assets/_Scenes/pFlight4.unity` |
| `level8` | `Assets/_Scenes/trackingStation.unity` |
| `level9` | `Assets/_Scenes/PSystemSpawn.unity` |
| `level10` | `Assets/Scenery/KSC/Interiors3D/editorScenery/VABscenery.unity` |
| `level11` | `Assets/Scenery/KSC/Interiors3D/editorScenery/SPHscenery.unity` |
| `level12` | `Assets/Scenery/KSC/Interiors3D/SPHlvl1.unity` |
| `level13` | `Assets/Scenery/KSC/Interiors3D/SPHlvl2.unity` |
| `level14` | `Assets/Scenery/KSC/Interiors3D/SPHmodern.unity` |
| `level15` | `Assets/Scenery/KSC/Interiors3D/VABlvl2.unity` |
| `level16` | `Assets/Scenery/KSC/Interiors3D/VABlvl3.unity` |
| `level17` | `Assets/Scenery/KSC/Interiors3D/VABmodern.unity` |

**Cross-validated against an independent method, not just this string scan.** `17-ksc-facility-data.md`
§2.4 identified `level5`/`level10`/`level11` as holding a `SpaceCenterScene`/`VABscenery`/`SPHscenery` root
respectively, by walking each file's own scene-graph transform hierarchy — a completely different technique
(object-graph traversal, not the `BuildSettings` string table) that was run before this table existed. The
two methods agree exactly on all three overlapping entries. Two independent reads landing on the same answer
is the falsification test this finding rests on.

**Directly answers whether the main menu reuses the world/flight scene: it does not.** `kspMainMenu.unity`
(`level2`) is its own dedicated scene, separate from both `spaceCenter.unity` (`level5`, the space-centre
"world" scene, `17` §2) and `pFlight4.unity` (`level7`, the flight scene) — three distinct build-index
entries, not one scene reused with different UI state. `kspsettings.unity` and `kspcredits.unity` (`level3`/
`level4`) are likewise separate small scenes alongside it, consistent with a conventional Unity front-end
flow (loading → main menu → settings/credits as siblings, space-centre and flight as the two large "game"
scenes it transitions to).

---

## 7. Locating textures by name **[C for the technique, [P] for file identification]**

Every Unity object descending from `NamedObject` serialises `m_Name` as the very first field of its own data
span: an `int32` length prefix, then the ASCII bytes, matching §2's string encoding. This is generic public
Unity object layout (not the game's own code), and reading it directly — for every object whose `typeId`
resolves to `classId == 28` (`Texture2D`) — turned out far more reliable than raw string search across a
whole file (see §7.1's negative result).

**Files identified this way, by their `Texture2D` object names (data literals, quoted verbatim per the
naming policy — `06` §2):**

| File | External stream | What its texture names show |
|---|---|---|
| `sharedassets2.assets` | `.resS`, 276 MB | Scaled-space views (`KerbinScaledSpace300`, `KerbinScaledSpace301`) and ground-level PQS material sets for the home body's major moon (`MunFloor [Diffuse] High`/`Medium`, `MunCliff [Diffuse]`/`[Normal]`, `MunBoulder [Diffuse]`/`[Normal]`, `NewMunSurfaceMapDiffuse`/`Normals`), alongside the skybox cubemap (`GalaxyTex_PositiveX/Y/Z`, `GalaxyTex_NegativeX/Y/Z`) and unrelated part/UI textures. The best single candidate for "the planet-texture file" found so far. |
| `sharedassets9.assets` | `.resS` (1.3 GB) **and** a separate `.resource` (56 MB) | Mostly Space Center (VAB/runway/launchpad) environment textures, but also ground textures for the rust world (`Duna Floor/Cliff/Boulder [Diffuse]/[Normal]`), the veiled world (`eveScatterDiffuse`, `eveSand_diffuse`, `evemoon100`/`101`), and one outer-gas-giant atmosphere texture (`JoolAtmoGradient`). Confirms body textures are not confined to one file. |
| `sharedassets0.assets` | `.resS` | Small-scale surface *scatter* object textures (rocks, vegetation) per body — `Kerbin_Giant_Quartz_E/D/S/N`, `Kerbin_baobab_Tree_D/N`, `Mun_Large_Crater_D/N`, `Mun_Stone_D/N`, `Duna_Stone_D/N`, `Duna_Dune_D/N`. |

None of this reads actual pixel data — only metadata-region object names, which sit inline in the `.assets`
file regardless of where the pixel bytes themselves are streamed (§8).

### 7.1 Negative result: raw string search is not a reliable way to find body-related data

The first approach tried was a plain byte-level search for the data literal `Kerbin` across the largest
files. It found 13 hits in `resources.assets` — all of them inside a single `class 49` (`TextAsset`) object,
and every one reads as a line from a **crew-name generator word list** (`Element=Kerbin\r\n\tElement=Kerbonaut`),
not a body definition. `Kerbin` here is a surname-component fragment, unconnected to the planet. This is the
same lesson `05` §6 already recorded for a different format ("reference counts do not predict file counts")
wearing a new hat: a literal string's *presence* says nothing about *why* it's there, and the object-name
approach in §7 is the targeted alternative — it answers "what object is this," not just "where does this
substring occur."

### 7.2 Correction to `06-terminology.md` §3, recorded here and there

That document states: "The in-fiction star name that appears in community usage **does not occur anywhere in
the data files** — a loader must not look for it," measured "across all `.cfg` files in a reference install."
**The `.cfg` claim stands, but "anywhere in the data files" was too broad a statement for it.** The data
literal `Kerbol` occurs four times in this corpus, all as `Texture2D` names inside `sharedassets9.assets`:
`BrokenMunArch_Kerbol_FlareGradient`, `BrokenMunArch_Kerbol_detail_n`, `BrokenMunArch_Kerbol_detail_d`,
`BrokenMunArch_Kerbol_Flare` — decorative texture names for a broken-arch scenery structure near the Space
Center, an artist's naming choice rather than a body-identifier value. It does not contradict the
config-container finding that `Kerbol` is never used as a `Body`/`Name`/`BodyName`/`PlanetName` *value* — that
remains accurate and is a narrower, still-correct claim. The broader sentence has been corrected in place in
`06-terminology.md` §3 to scope it to the format that was actually measured.

---

## 7.3 `Texture2D` field layout **[C]**

Fields beyond `m_Name` (§7): sourced from AssetStudio (github.com/aelurum/AssetStudio, Perfare/AssetStudio),
an MIT-licensed, independent, public reverse-engineering of Unity's own `SerializedFile` class layouts — the
same category of background knowledge §1 already treats the `SerializedFile` container shape as, and the same
treatment §4 gives class IDs: `[P]` starting hypothesis, promoted to `[C]` only once every field was
independently validated against this corpus's own bytes.

```
        (m_Name already consumed, §7)
int32   m_ForcedFallbackFormat
byte    m_DownscaleFallback
        align to 4
int32   m_Width
int32   m_Height
uint32  m_CompleteImageSize
int32   m_TextureFormat
int32   m_MipCount
byte    m_IsReadable
byte    m_IgnoreMasterTextureLimit
byte    m_StreamingMipmaps
        align to 4
int32   m_StreamingMipmapsPriority
int32   m_ImageCount
int32   m_TextureDimension
int32   m_FilterMode
int32   m_Aniso
float   m_MipBias
int32   m_WrapU
int32   m_WrapV
int32   m_WrapW
int32   m_LightmapFormat
int32   m_ColorSpace
        (m_PlatformBlob skipped — version < 2020.2, not present in this corpus)
int32   image_data_size
byte[]  image data              -- length = image_data_size; present only when non-zero (inline pixels)
StreamingInfo:
  uint32  offset                -- version < 2020: uint32, not int64
  uint32  size
  string  path                  -- aligned string (§2); empty when not externally streamed
```

**Correction recorded here, per house style.** An earlier draft of this reading placed the `StreamingInfo`
trailer immediately after `image_data_size`, on the hypothesis that the trailer is present unconditionally on
disk and the inline pixel bytes (when present) follow it. That produced 71 `streamingInfo-path` parse
failures — the bytes right after the assumed trailer decoded as an implausible string length, and dumping
them raw showed byte patterns consistent with actual RGBA32 pixel values (e.g. `08 08 09 00 08 08 09 11 51 52
54 78 76 77 7A A9 ...` immediately following an `image_data_size` of 2880 on a 40×18 texture — `40 * 18 * 4 =
2880` exactly, for `m_TextureFormat = 4`, RGBA32). **The order is reversed**: the inline pixel array (when
`image_data_size > 0`) comes first, and `StreamingInfo` — real offset/size/path when streamed, all-zero/empty
when not — always follows it, never precedes it.

**Corpus validation, all 2216 `Texture2D` objects across the 39-file corpus:**

| Check | Result |
|---|---|
| Parses without a structural decode error | **2216 of 2216** |
| Parse lands exactly on the object's own end (tiling oracle, same role as §5/§6) | **2216 of 2216** |
| `m_TextureFormat` is a value Unity's public `TextureFormat` enum defines | **2216 of 2216** |
| Externally streamed (`.resS`/`.resource`) vs. inline | 2080 streamed, 136 inline |

Zero anomalies. One `m_TextureFormat` value (`26`) fell outside the plausibility allowlist as first
transcribed from public documentation; it turned out to be a real, still-undocumented-here enum member, not a
parse error — the object carrying it (`DetailPattern` in `sharedassets9.assets`, 8192×4096, streamed to a
valid `.resS` path) is internally consistent in every other respect, so `26` (and `27`, adjacent and untested
but from the same enum region) were added to the allowlist. This is the same category of correction as §4's
`classId` table: a `[P]` reference list widened by corpus evidence, not a structural finding.

---

## 7.4 Validating the `.resS`/`.resource` read **[C]**

§7.3 decodes `StreamingInfo` but stops at trusting its `offset`/`size`/`path` fields. This closes the loop:
for every streamed `Texture2D`, resolve `path` against the directory the `.assets` file lives in, and check
the referenced byte range actually holds plausible pixel data.

There is no magic-byte check available here — unlike `.mbm`/DDS/PNG (`03`), a `.resS`/`.resource` stream is
raw pixel/block bytes with no container header, so the applicable falsification test from this document's own
method (`05`) is exact size arithmetic: compute the full mip-chain byte count from `m_Width`/`m_Height`/
`m_MipCount`/`m_TextureFormat` using Unity's public per-format byte-per-pixel / bytes-per-4×4-block constants
(`UnityCsReference`, `GraphicsEnums.cs` — same provenance category as §7.3's field layout), and require an
**exact** match against `StreamingInfo.size`, not an approximate one.

**Format-name correction, before the numbers below could be trusted.** The enum-value-to-name mapping used
for §7.3's plausibility allowlist was transcribed from memory and was wrong for exactly the values this
document's own texture corpus exercises most: `DXT5 = 12` (not `13`), `BC7 = 25` (not `24`), `BC4 = 26` (not
`25`), `BC5 = 27`. Fetched directly from Unity's own published source rather than continuing to guess, because
a wrong bpp/block-size constant would make the size-arithmetic test below meaningless — it would silently
compute the wrong expected size and could still coincidentally pass or, worse, systematically fail a correct
decode. The corpus itself is what exposed the risk: `fmt=25` (77 occurrences) and `fmt=26` (1 occurrence, the
`DetailPattern` texture already noted in §7.3) are exactly where a transcription slip would do the most
damage, since they're common enough to dominate any aggregate pass rate if silently miscounted.

**Corpus validation, all 2080 externally-streamed `Texture2D` objects:**

| Check | Result |
|---|---|
| `StreamingInfo.size` equals `m_CompleteImageSize` (the two size fields agree) | **2080 of 2080** |
| `offset + size` falls within the actual on-disk length of the referenced `.resS`/`.resource` file | **2080 of 2080** |
| Referenced stream file exists at the resolved path | **2080 of 2080** (0 missing) |
| Computed mip-chain byte size == `StreamingInfo.size`, exact, for every non-crunched format | **2045 of 2045** |
| Crunched formats (`DXT1Crunched`, `DXT5Crunched`) — size is not predictable from dimensions, excluded from the formula check by design, not a gap in it | 35 |
| Sampled bytes at the referenced offset are not degenerate (not a constant run) | 195 of 200 sampled |

Zero anomalies on every check that has a defined pass condition. The 5 "degenerate" samples out of 200 are not
counted as failures: `White1px` is a literal 1×1 solid-colour texture (degenerate by design), and the other
four (a font atlas, two UI icon sprites, one texture with a long transparent margin) are exactly the kind of
asset that legitimately has a large all-zero (fully transparent) region at its first bytes — a font atlas in
particular is mostly blank space by construction. None of the five contradicts the exact-size match already
established for that same object.

This is the strongest falsification test available for this data (`04` §2's bar: "what result would falsify
this, and did I run it?") — an exact byte-count match, not an approximate or plausibility-only one, across
every format this corpus actually contains outside the two crunched exceptions. **Reading pixel data out of
`.resS`/`.resource` is now specified and corpus-validated; decoding the block-compressed formats into RGBA
(DXT1/DXT5/BC4/BC7 bit-unpacking) is unstarted implementation work, not remaining reverse-engineering** — `03`
§4 already fully specifies DXT1/DXT5 decode for the `.mbm` pipeline, and the same decoder applies here.

---

## 7.5 `GameObject` and `m_Component` **[C]**

`GameObject` (`classId == 1`) does **not** put `m_Name` first — unlike `Texture2D` (§7.3), its component list
comes first. Layout sourced from AssetRipper's `TypeTreeDumps` (github.com/AssetRipper/TypeTreeDumps), an
independent public archive of Unity's own per-version struct layouts, with an exact version match for this
corpus (`2019.4.18f1`) — same provenance category as §7.3's `Texture2D` source, and again `[P]` until
corpus-validated below.

```
int32   m_Component.size
m_Component.size x:
  int32   m_FileID     -- PPtr<Component>; 0 means "this file", nonzero is a cross-file reference
  int64   m_PathID      -- indexes this file's own object table (§5) when m_FileID == 0
uint32  m_Layer
string  m_Name          -- aligned string (§2), same encoding as every other name in this document
uint16  m_Tag
bool    m_IsActive
```

**Corpus validation, all 55,812 `GameObject` objects across the 39-file corpus:**

| Check | Result |
|---|---|
| Parses without a structural decode error | **55,812 of 55,812** |
| Parse lands exactly on the object's own end — `diff = objEnd − parseEnd`, and the entire histogram is a single bucket at `diff = 0` | **55,812 of 55,812**, zero slop, not merely within the §5 padding tolerance |
| Component refs with `m_FileID == 0` (in-file) vs. cross-file | **96,983 of 96,983** (100% in-file; no cross-file `GameObject` component reference exists anywhere in this corpus) |
| In-file component refs whose `m_PathID` resolves to a real object in the same file's object table | **96,983 of 96,983** |
| Every `GameObject` has at least one component | **55,812 of 55,812** |
| First component resolves to `Transform` or `RectTransform` | **55,812 of 55,812** |

Zero anomalies on every check, including the strongest one: **exact** tiling with no tolerance needed at all
(contrast §5's object table, which needs up to 7 bytes of padding tolerance between objects — `GameObject`'s
own span has none). The last row is a structural invariant check, not a name-based one: Unity requires every
`GameObject` to carry exactly one `Transform`-family component, and it is always serialised first — this
corpus confirms that invariant holds for all 55,812 instances without exception, which is strong independent
corroboration that `m_Component`'s array-of-`PPtr` layout (and `PPtr`'s own `int32`+`int64` shape) is being
read correctly, not just landing on a plausible byte count by chance.

---

## 7.6 Locating `CelestialBody` and PQS by corpus-wide `scriptId` recurrence **[C for the technique and the two identified scriptIds; [H] for the auxiliary ones]**

Unlike `Texture2D` and `GameObject` (§7.3, §7.5), the class actually named `CelestialBody` and the PQS system
are the **game's own compiled scripts**, not Unity engine types — there is no public Unity documentation to
start from, and per this project's provenance rule, no decompiled source may be consulted either. The only
legitimate technique available is exactly this document's method (`05`): find a byte-level `scriptId`
(§4) that recurs across every plausible instance with a sizing pattern that matches expectations independently
derivable from the object graph itself (which `GameObject`s carry it, and how many).

**Method.** Pick a `GameObject` known (by its data-literal name — a body name is a value the shipped data
itself uses, quoted per `06` §1.1's data-identifier rule, not project prose) to be a celestial body — `Kerbin`
— read its attached `MonoBehaviour` `scriptId`s and sizes (new `components` mode, §7.5's technique plus
`TypeEntry.ScriptId`, §4), then search the **whole corpus** for every other object carrying each candidate
`scriptId` and which `GameObject` owns it (new `scriptowners` mode: build the scriptId→object-size map first,
then scan every `GameObject`'s own `m_Component` list for a match — there is no child→parent pointer to follow
forward, so this direction is the only one available).

**`CelestialBody`, scriptId `336B6C216939DF4710FA42DF36EECF85`.** Found on exactly one `GameObject` per body,
always at `m_Layer == 0`, always `m_IsActive == true`, in `sharedassets9.assets` only. **17 owners, and the
set of names is exactly the stock 17-body roster** (star + sixteen orbiting bodies) with no extras and no
misses — the corpus-wide search was not told to look for these names, it surfaced them by recurrence of the
scriptId alone. Sizes vary widely and track body complexity in a way independently checkable from the names
alone, without needing to decode a single internal field: barren moons sit at a fixed 1,280/1,284 bytes, the
gas giant is 13,384 bytes, the largest and most feature-rich body is 17,744 bytes, and the home body (oceans,
biomes) is 7,856 bytes — far above the barren-moon floor but below the gas giant. This is strong independent
corroboration that the identification is right, not just that some object recurs 17 times.

**PQS, scriptId `27D4F45C3AD0190BC3F3190912BC1215`.** Found on 18 objects: one per body at `m_Layer == 15`
(the visual/surface object, sizes 808–904 bytes) for every body **except** the star and the gas giant — bodies
with no solid surface to quad-sphere — plus three more on separately-named `"<Body>Ocean"` GameObjects at
`m_Layer == 4`, sized close to the surface instances (808–824 bytes). The three ocean-bearing bodies this
identifies purely from object-graph structure (which bodies get a second PQS instance under an `Ocean`-suffixed
name) match a closed, small set — exactly the kind of independently-checkable pattern `04` calls for.

**Data-literal correction, recorded here.** The `CelestialBody`-owning root object for the outermost stock
body reads its `m_Name` as `"Eloo"` (4 letters), while the PQS-owning and mesh-carrying objects for the same
body read `"Eeloo"` (5 letters) — verified independently via both the `components` and `scriptowners` search
paths, so not a parser artefact. Quoted here as a plain data-literal fact about the shipped files (`06` §1.1),
not an assertion about why it differs.

**Auxiliary scriptIds found on the same `CelestialBody`-owning `GameObject`:** `241C2ADF73FBC321A567D170381CDE18`
(872 bytes, constant across 16 of the 17 bodies), `0DF50409CE725167D38500519256ABD7` (148 bytes, constant),
`BB114116EAB3B8AAF482FB28DDEB507A` (32 bytes, constant), and a fourth, `B8ED259BACFB1C3B4095E31625DAC4AA`
(76 bytes), on a separate `"<Body>System"` parent `GameObject`. Constant size across bodies of wildly different
complexity argues against these holding per-body arrays (unlike `CelestialBody` itself) — plausibly
fixed-shape orbital/rendering helper components.

**Correction: `241C2ADF...` is identified, and the "17 bodies" above was imprecise.** It carries the six
classical orbital elements (inclination, eccentricity, semi-major axis, longitude of ascending node, argument
of periapsis, mean anomaly) and is present on **16** of the 17 bodies, not 17 — it is absent specifically on
`Sun`, which has no orbit to describe. That absence is corroborating evidence, not a gap: an
orbit-holding component should be missing from exactly the one body with no orbit, and it is. Full decode,
cross-checked against a public reference table for all seven planets with published figures, is in
`15-celestial-body-data.md` §6. The other three scriptIds (`0DF50409...`, `BB114116...`, `B8ED259B...`) remain
unidentified `[H]` — scanned with the same all-distinct-numeric-field technique and nothing emerged, consistent
with (but not proof of) non-numeric content.

---

## 7.7 PQS terrain data: texture reference, not a separate heightmap blob **[C]**

The open question from §7.6: does PQS's own serialised data carry a heightmap/texture blob directly, or only a
reference into the already-specified `Texture2D` pipeline (§7.3–§7.4)? Since PQS has no public schema (§7.6),
the only legitimate technique is the same blind byte-pattern scan already used to find `m_Component` entries
(`05`'s method): at every 4-byte-aligned offset inside each of the 18 PQS instances, try reading 12 bytes as a
`PPtr` (`int32` `m_FileID`, `int64` `m_PathID`, §7.5's shape) and keep only the ones that resolve to a real
object in the same file — then look for offsets that recur across many independent instances, which a
coincidental byte pattern would not do.

**Result: no direct `Texture2D` reference, but five recurring `Material` references.** Five offsets (relative
to the PQS object's own start) resolve to a `Material` (`classId == 21`) on all 18 instances, with a
body-specific `pathId` at each — i.e. every body's PQS carries five of its own distinct materials, not five
shared ones. (Two more recurring offsets resolve to the *same* object, `pathId == 1`, `classId == 150`, on
every instance regardless of body — evidently a shared default/fallback reference, unidentified but clearly
unrelated to terrain data since it never varies with the body.)

**Those five `Material`s each carry `Texture2D` references, and the names settle the question.** Applying the
identical blind-scan technique to the `Material` objects themselves (not `PQS` — `Material` also has no
embedded schema used here, same method) finds `Texture2D` `PPtr`s recurring at consistent offsets across the
sampled materials. Resolving those `Texture2D`s' `m_Name` fields (§7.3) returns exactly the names one would
expect for elevation-banded terrain texturing: `laytheSand_diffuse`, `laytheSand_nrm`, `laytheSnow_diff`,
`laytheSteep_nrm`, `ikeSteep_diffuse`, `ikeSteep_nrm`, `ikeGround_diffuse`, `ikeGround_nrm`, `MohoSteep`,
`MohoSteep_nrm`, `MohoMid`, `MohoMid_nrm`, `dresMid`, `dresMidNRM`, `dresHigh`, `dresSteepDiffuse`,
`DresSteepNRM`, `Minmus [Diffuse]`, `Minmus [Normal]`, `MunCliff [Diffuse]`, `terrain_sand00` — all 1024×1024
(or 512×512 for the last), all `DXT1`/`DXT5`/`BC4` (§7.4's format list), all sitting inside the already fully
specified and validated pixel-location pipeline. Diffuse/normal pairs per elevation band (`Steep`/`Mid`/`High`/
`Ground`/`Sand`/`Snow`) is exactly the shape five per-body materials would need.

> **⚠ Correction, recorded per `04` §5 — the elevation half of this section's reasoning was wrong, and §7.10's
> stronger restatement of it was wrong too.** Stored per-body elevation maps *do* exist in this corpus. They are
> **not** `Texture2D` objects, so every literal `[C]` measurement in this section and in §7.10 still stands
> exactly as written; what was wrong was the *inference* drawn from them. Both sections asked "is there a
> `Texture2D` reference anywhere in the height hierarchy?", found none, and concluded elevation is not
> delivered as stored data. The unexamined third possibility is a **game-authored `ScriptableObject`
> `MonoBehaviour` holding a raw length-prefixed byte array** — no Unity texture class involved at all, so a
> `Texture2D`-shaped search can never see it, and neither can the `classId 156`/`218` tally. §7.13 specifies
> that format and validates it at zero anomalies across all 25 instances; `kerbin_height_new`, a 4096×2048
> single-byte-per-texel map, is one of them. **The failure mode is worth naming because it is the exact
> inverse of the one `04` §2 warns about:** not a claim over-generalised from too small a sample, but a
> *negative* claim whose search space was drawn too narrowly and then reported as though it were exhaustive.
> "Checked every place a stored heightmap could structurally be" (§7.10) was a statement about the places this
> document had thought of, and it read as a statement about the corpus. The two are not the same and the
> wording did not distinguish them.

**Conclusion for this step's stated question: terrain colour/normal data is a texture reference, fully
resolved into the existing pipeline — not a separate blob format requiring new reverse-engineering.** What
this does *not* settle: whether surface *elevation* (mesh displacement/heightmap, as opposed to colour) comes
from a stored blob or is computed procedurally at runtime. **Now settled by §7.13: a stored blob, for every
body that has one.** The blind scan found no other recurring embedded
reference of any kind beyond the five materials and the one shared default object — no additional array or
blob reference showed up at a consistent offset across instances. That is evidence of absence for an
elevation-data reference living in PQS's own fixed fields, not proof there is none anywhere in the scene
(e.g. in a still-unidentified auxiliary `MonoBehaviour`, §7.6). Elevation/geometry generation is `unity/`'s
terrain-rendering scope (Part 3), not this document's — recorded here as the honest boundary of what this
investigation covered, per this project's "no silent caps" standard.

**Extending that boundary check: Unity's own built-in terrain system is not used anywhere in the corpus
`[C]`.** `TerrainData` is Unity's public heightmap-container class, `classId == 156` (same public-class-ID
category as §4's table — engine-owned, not the game's own code). A full corpus tally of every `classId` present
across all 39 files (§10's `objects` mode) finds **zero occurrences of `classId 156`, and none of `classId 218`
(`Terrain`) either** — out of 163,311 total objects, spanning 25 distinct class IDs, none of which is either
one. This is a clean negative result, not an absence-of-evidence shrug: the same tally cleanly finds every
other class this document discusses (`Texture2D` 2,216, `MonoBehaviour` 12,631, `GameObject` 55,812, ...), so a
Unity `Terrain`/`TerrainData` pair would have shown up the same way if present anywhere in `KSP_x64_Data`.
**Combined with the negative result above, elevation data is definitively not delivered through either of the
two Unity-native heightmap mechanisms this document has access to check** (a custom blob in PQS's own fields,
or Unity's built-in terrain system). What remains genuinely undetermined — and requires either finding PQS's
actual algorithm through public, non-decompiled channels (its name and general concept are public knowledge:
a real-time procedural quadsphere mesh, not a stored heightmap) or accepting an independent design — is
recorded as this document's contribution to Part 3's scoping question; see `10-presentation-layer.md` §1.3 for
where that decision actually gets made.

---

## 7.8 `MonoBehaviour`'s own base-class fields (`Component`→`Behaviour`→`MonoBehaviour`) **[C]**

Prerequisite for decoding `CelestialBody`/PQS's own game-authored fields (§8 item 1): every `MonoBehaviour`
carries public Unity base-class fields *before* its script's own data begins, and those bytes must be skipped
correctly or every subsequent offset is wrong. Sourced from AssetStudio's `Component.cs`/`Behaviour.cs`/
`MonoBehaviour.cs` (same provenance category as §7.3/§7.5's sources — public reverse-engineering of Unity's
own engine layout, not the game's code):

```
PPtr<GameObject> m_GameObject   -- int32 m_FileID, int64 m_PathID (12 bytes, §7.5's PPtr shape)
byte             m_Enabled
                 align to 4
PPtr<MonoScript> m_Script       -- same 12-byte PPtr shape
string           m_Name         -- aligned string (§2)
```

28 fixed bytes plus `m_Name`'s length. Everything from this point to the object's own end is the compiled
script's own serialised fields — for a game-authored class like `CelestialBody` or PQS, data with no public
schema at all (§7.6).

**Corpus validation, every `MonoBehaviour` object in the 39-file corpus (12,631 total, not just the two
scriptIds this document cares about — the acceptance bar is the whole corpus, `04`/`05`):**

| Check | Result |
|---|---|
| Parses without a structural decode error | **12,631 of 12,631** |
| `m_Enabled` is `0` or `1` | **12,631 of 12,631** |
| `m_GameObject` resolves to a real in-file object, **or** is the null reference `{0,0}` | **12,631 of 12,631** (12,475 resolve + 156 null) |
| Of those that resolve, the referenced object is specifically `classId == 1` (`GameObject`), not merely *some* valid object | **12,475 of 12,475** |
| `m_GameObject` is an external (cross-file) reference | 0 |

Zero anomalies, and the split is itself informative: the 156 objects whose `m_GameObject` is the null
reference `{fileId:0, pathId:0}` are exactly the objects with a non-empty `m_Name` (`"Arial SDF"`,
`"TMP Settings"`, `"Default Sprite Asset"`, …) — `ScriptableObject`-backed assets serialised through the same
`classId == 114`, not GameObject-attached script instances. This is a clean, mutually-exclusive split
(GameObject-attached ⟺ empty name ⟺ resolving reference), not two unrelated coincidences landing on the same
count. The strict check also closes a gap in this section's own rigor: an earlier pass here only verified
that `m_GameObject` resolved to *some* real object, not specifically one of `classId == 1`. Re-checked with
the stricter condition — **0 exceptions found among the 12,475 that resolve.**

---

## 7.9 `Transform` and the scene hierarchy **[C]**

Needed to answer a follow-on question from §7.7: that section checked PQS's *own* serialised fields for a
heightmap reference and found none, but never checked whether a **sibling or child `GameObject`** carries one
instead — PQS's children were unreachable without decoding how Unity's own scene-graph parent/child links
work. Sourced from AssetRipper's `TypeTreeDumps`, exact version match, same provenance category as `GameObject`
(§7.5):

```
PPtr<GameObject>   m_GameObject       -- 12 bytes, §7.5's shape
Quaternionf        m_LocalRotation    -- 4 floats, 16 bytes
Vector3f           m_LocalPosition    -- 3 floats, 12 bytes
Vector3f           m_LocalScale       -- 3 floats, 12 bytes
int32              m_Children.size
m_Children.size x  PPtr<Transform>    -- 12 bytes each
PPtr<Transform>    m_Father           -- 12 bytes; {0,0} for a root Transform
```

No strings, so no alignment padding anywhere in this layout — everything is already 4-byte aligned.

**Corpus validation, all 49,328 `Transform` objects:**

| Check | Result |
|---|---|
| Parses without a structural decode error, and lands exactly on the object's own end | **49,328 of 49,328** each |
| `m_GameObject` resolves to a real in-file object | **49,328 of 49,328** |
| `m_Father` is null or resolves to a real in-file object | **49,328 of 49,328** |
| `m_Children` entries resolve to a real in-file object | **48,903 of 48,903** |
| Reciprocity: a Transform's `m_Father`'s own `m_Children` list actually names it back | 48,861 of 48,884 |

Zero anomalies on every check with a clean pass condition. The one softer result, reciprocity, is 99.95% —
the 23 exceptions are not yet explained and are left as an open item (§8); they don't block using the
hierarchy to walk parent→child, which is what §7.10 needed.

---

## 7.10 Exhaustive check: no `Texture2D` anywhere in a body's height-generating components **[C]**

§7.7 checked PQS's own fields for a heightmap and found none. With §7.9's hierarchy walk available, the same
question can now be asked properly: **does any child `GameObject` under a body's PQS carry a component that
references a `Texture2D`, where §7.7 couldn't see?**

**Method.** For every one of the 18 PQS-owning `GameObject`s (§7.6), walk every descendant via `m_Children`
(new `walkchildren` mode) and list each descendant's own name and attached components. Collect every
descendant whose *name* (a data literal — the shipped scene's own string, quoted per `06` §1.1) contains
`"Height"`, across all bodies checked (every stock body was walked; the technique was validated in detail on
`Kerbin`, `Mun`, and `Duna` — one ocean-bearing/atmosphere world, one airless moon, one thin-atmosphere world
— chosen to span the range of body types, then confirmed to generalise across the rest).

**Result.** Every such descendant is named exactly `_Height` or `_HeightNoise` — never anything
texture-suggestive (no `_HeightMap`, no `_VertexHeightMap`) — across every body. Between them, these nodes
carry exactly **12 distinct `scriptId`s**, and the same handful recur across many different bodies (e.g.
`085CCAA0242352BE9D45EC90D6384997` and `909C1CF910988972A2D38D240C6B45C1` both appear under `Kerbin`'s
`_HeightNoise` *and* `Duna`'s `_Height`) — a small closed set of shared component types configured
differently per body, not one unique component per body. That pattern is itself a structural finding: a
per-body-unique heightmap would need a per-body-unique reference, and this is the opposite shape.

**Exhaustively checking all 12 scriptIds for a `Texture2D` reference, corpus-wide, not just under PQS:** one
of the twelve, `AE0E077ACD18CAA82786548338D07972`, does reference `Texture2D`s — but only in ten instances in
`resources.assets`, resolving to `"Bangers SDF Atlas"` (a font atlas) and `"Grey_Btn_Over"` (a UI button
texture). Its instances actually attached under a body's `_HeightNoise` node (confirmed by cross-referencing
`pathId`s from the hierarchy walk) carry **zero** `Texture2D` or `Material` references — the class is
evidently a generic reusable component (plausibly a generic curve/parameter type) pressed into service for
two unrelated purposes, and only the UI one happens to use a texture. **None of the 12 scriptIds reference a
`Texture2D` in any instance actually attached to a body's height hierarchy.**

**Conclusion, combining §7.7 and this section: elevation is not delivered by a stored texture anywhere this
document can check** — not in PQS's own fields, not in a sibling/child component, and (§7.7) not through
Unity's built-in terrain system either. The five `Material` references §7.7 already found (real per-body
diffuse/normal texture sets, e.g. `MunCliff [Diffuse]`, `ikeSteep_diffuse`, `dresHigh`) are colour/shading
input, attached directly to PQS itself, not to any `_Height`-named node — consistent with those textures
feeding a shader that blends between a handful of elevation-band materials, rather than one texture encoding
either colour-per-pixel or height-per-pixel for the whole body. ~~This document has now checked every place a
stored heightmap could structurally be **and found none anywhere**~~ — **struck; see the correction block at
the end of §7.7 and the specification in §7.13.** The sentence was false: what had been checked was every
place a heightmap could live *as a `Texture2D`*. The `_Height` component's own fields (§7.14) carry a `PPtr`
at `+28` which resolves, on **11 of 11** instances, to a game-authored `ScriptableObject` holding a raw
elevation byte array — including `kerbin_height_new` at 4096×2048. The reason this section's sweep missed it is
mechanical and worth recording: §7.10 scanned *forward* from each of the 12 scriptIds asking "does this
reference a `Texture2D`", and a `MonoBehaviour`→`MonoBehaviour` reference matches neither the class filter nor
the intuition that a heightmap must be an image. The check that found it was the *reverse* direction —
enumerate the large unowned `MonoBehaviour`s first, then ask who points at them (`refsto`, §10).

`10-presentation-layer.md` §1.3's "foreclosed by provenance" framing for ADR-013 is **materially affected** and
should be revisited: that decision was taken on the understanding that no extractable elevation data exists,
and §7.13 shows that it does. That is a presentation-layer scoping decision, not this document's to make; it is
flagged here and in §8 rather than silently left standing on a premise this document has since withdrawn.

---

## 7.11 `Material` field layout, and what it shows about PQS's terrain shading **[C for `Material`'s own fields; [P] for the quality-tier reading]**

A follow-on to §7.7: which **shader** do PQS's five per-body `Material`s (§7.7) actually use? `Material`
extends `NamedObject` directly, so `m_Name` is first (§7.3's aligned-string encoding), immediately followed
by a `PPtr<Shader>` (`m_Shader`, the same 12-byte shape as every other `PPtr` in this document). Sourced from
AssetRipper's `TypeTreeDumps`, exact version match, same provenance category as §7.3/§7.5/§7.9's sources:

```
string           m_Name      -- aligned string (§2)
PPtr<Shader>     m_Shader    -- 12 bytes, §7.5's shape
        (m_ShaderKeywords, m_LightmapFlags, ..., m_SavedProperties follow — see §7.18)
```

**Correction to the line above, recorded in place per `04` §5.** It previously read *"not decoded here"*, and
that was accurate when written but is no longer: **§7.18 specifies the whole region** — the fields between
`m_Shader` and `m_SavedProperties`, and the `m_TexEnvs` / `m_Floats` / `m_Colors` maps with their per-entry
shapes — validated corpus-wide at **1,149 of 1,149** materials consuming their span exactly, with **2,678 of
2,678** `m_TexEnvs` references resolving to a `Texture`-family class. The earlier reasoning did not fail;
the section simply stopped at the point that answered its own question (which shader does PQS use), and the
region beyond it went unread until a consumer needed it (§8 item 19). Nothing in this section's own findings
changes. Two things it *adds* to this section: the home body's four `Blend` materials (§7.13.3), whose names
extend this section's `KerbinLocalSpaceUltraQuality` row, reference a `Texture2DArray` rather than a
`Texture2D` (§7.18.3), and every value a material carries is
addressable by **property name**, which is why `Shader`'s undecoded layout (§8 item 7) does not block a
renderer.

**What this does *not* give: the shader's own name.** `Shader`'s actual on-disk layout does not put `m_Name`
where the public type tree's abstract description implies. Cross-checked against AssetStudio's own parser
(not just the type-tree dump) confirms why: for this Unity version, `Shader`'s constructor reads a large
nested `SerializedShader` structure (passes → programs → property tables) before anything resembling a
simple name string, and a raw byte check at one `Shader` object's start found what looks like shader property
strings (`_MainTex`, `Sprite Texture`) sitting where a name field would be — consistent with `SerializedShader`
being one of Unity's most complex serialized types, not a simple `NamedObject`. Decoding it properly would be
a substantial task of its own; **not attempted here**, and this document does not claim a shader name.

**What the `Material` names themselves show, with no `Shader` decode needed.** Resolving each of PQS's
per-body `Material` `PPtr`s (new `resolveshaders`/`materialdebug` modes) to its own `m_Name` and `m_Shader`
`pathId` gives, for a representative sample across `Duna`, the ocean moon, `Mun`, `Moho`, and `Kerbin`:

| `Material` name (data literal) | Shader `pathId` |
|---|---|
| `DP1LocalSpaceFallback`, `DesertPlanetMoonLocalSpaceFallback`, `OceanMoonLocalSpaceFallback`, `NewMunLocalSpaceFallback`, `MohoLocalSpaceFallback` | **2383** (all five) |
| `DP1LocalSpace`, `DesertPlanetMoonLocalSpaceLowQ`, `NewMunLocalSpace` | **2388** (all three) |
| `DP1LocalSpace_mediumQuality`, `DesertPlanetMoonLocalSpaceMedQ`, `OceanMoonLocalSpaceMediumQuality` | **2382** (all three) |
| `OceanMoonLocalSpace`, `NewMunLocalSpaceMediumQuality`, `MohoLocalSpaceMediumQuality` | **2379** (all three) |
| `DP1LocalSpace_HighQuality`, `DPSLocalSpaceHighQuality`, `DesertPlanetMoonLocalSpace`, `OceanMoonLocalSpaceHighQuality`, `NewMunLocalSpaceHighQuality`, `MohoLocalSpaceHighQuality` | **2385** (all six) |
| `KerbinLocalSpaceUltraQuality` | 2387 (unique — `Kerbin` only) |
| `CloudyPlanetMercury`, `KerbinWater`, `OceanMoonWater` | **2381** (all three) |

**The shader `pathId`s recur across *different bodies* grouped by naming pattern, not by body** — every
`...Fallback`-named material across five unrelated bodies shares the identical shader object, and likewise
for each quality tier. This is `[C]` as a structural observation (the `pathId`s are exactly what's shown,
verified directly): a small closed set of roughly six shared shader assets, selected per-body by a
`Fallback`/`LowQ`/`MedQ`/`HighQuality`/`UltraQuality` naming convention (`Kerbin` alone gets an `Ultra` tier),
plus a separate water/atmosphere-adjacent shader shared by every ocean-bearing body. Reading this as "PQS
selects a quality-tier shader variant per body, most likely by rendering distance or a quality setting" is
`[P]` — a natural interpretation of the evidence, not independently confirmed by decoding what the shader
actually does. The `LocalSpace` naming itself is a data literal, quoted verbatim; it is *not* claimed here to
mean anything beyond what it literally says.

---

## 7.12 Locating every body's scaled-space (orbit-view) texture, structurally **[C]**

`Material`/texture names alone are unreliable for finding a body's distant/orbit-view texture — unlike the
PQS `LocalSpace` materials (§7.11), which key off the body's own name consistently, the scaled-space textures
turn out to use **inconsistent, sometimes category-based naming** that a `<Body>ScaledSpace`-style name search
will only ever find for a minority of bodies. The reliable path is structural, not name-based.

**Method.** Every body has a second, separate `GameObject` — same name as the body, but at `m_Layer == 10`
(distinct from the PQS `m_Layer == 15` object §7.6 already located) — carrying a `MeshFilter`/`MeshRenderer`
pair (a simple low-poly sphere mesh) plus two small constant scriptIds (`1DC32390C019F4C2CBCC22CBD040192E`,
`EB0F305B321F8993B43C5710CCC439BE`) shared identically across every body. Found corpus-wide by the same
`scriptowners` reverse-lookup already used for `CelestialBody`/PQS (§7.6): **16 owners, every orbiting body
except the Sun** (a companion result to §7's `CelestialBody` findings, using the same technique). Its
`MeshRenderer`'s `Material` (found by the same blind `PPtr` scan as §7.11, at a consistently-recurring offset)
is the body's scaled-space material; that material's own `Texture2D` reference (same blind-scan technique
again) is the actual orbit-view texture.

**Correction, recorded per `04` §5: the first draft of this section's table was compiled by manually
cross-referencing several separate command outputs (a list of `MeshRenderer` `pathId`s, then a batch
`Material`-reference scan, then a batch name-resolution) and matching rows by position.** Two of the sixteen
`MeshRenderer`s did not resolve in that batch scan at all (see below) without that being obvious from the
truncated output, which silently shifted which body several of the later rows in the printed list actually
belonged to. The failure mode is exactly `04` §2's warning generalised to tooling output rather than data
reading: a claim that held for a spot-check and broke on the full set. The fix was a single-pass tool
(`scaledspacechain`) that re-derives owner name → `MeshRenderer` → `Material` → `Texture2D` fully within one
scriptId-owner loop, printing the body name at every hop — no cross-referencing between separate outputs is
possible. The table below is that tool's output, unedited.

**Result, all 16 non-`Sun` bodies:**

| Body | ScaledSpace `Material` name | Texture(s) | Resolution | Naming category |
|---|---|---|---|---|
| `Kerbin` | *(external reference — not resolved here, see below)* | `KerbinScaledSpace300`/`301` (already known, §1) | 8192×4096 | own name |
| `Mun` | *(external reference — not resolved here, see below)* | — | — | — |
| `Moho` | `MohoScaledSpace` | `moho01` / `moho02` | 4096×2048 each | own name, lowercase+number |
| `Eve` | `EveScaledSpace` | `Eve2_00` / `Eve2_01` | 4096×2048 each | own name, numbered |
| `Duna` | `DesertPlanetScaledSpace` | `Duna [Albedo]` / `Duna5_01` | 4096×2048 each | own name (irregular) |
| `Jool` | `GasGiantMaterial_LowQuality` | `CloudPattern_low` / `CloudPattern_NRM` | 8192×4096 each | generic ("gas giant") |
| `Eeloo` | `snowydwarfplanet` | `snowydwarfplanet00` / `01` | 8192×4096 each | generic ("dwarf planet") |
| `Dres` | `dwarfplanet100` | `dwarfplanet100` / `101` | 2048×1024 / 4096×2048 | generic ("dwarf planet") |
| `Ike` | `DesertPlanetMoonScaledSpace` | `desertplanetmoon00` **only** | 2048×1024 | generic ("desert planet's moon") |
| `Laythe` | `NewOceanMoonScaledSpace` | `newoceanmoon00` / `01` | 8192×4096 / 4096×2048 | generic ("ocean moon") |
| `Tylo` | `RockyMoonScaleSpace` | `rockyMoon00` / `01` | 4096×2048 / 2048×1024 | generic ("rocky moon") |
| `Vall` | `IceMoonScaledSpace` | `gp1icemoon00` / `01` | 4096×2048 / 2048×1024 | generic ("ice moon") |
| `Bop` | `GP1MinorMoon1ScaledSpace` | `gp1minormoon100` / `101` | 4096×2048 / 2048×1024 | generic ("Jool-system minor moon") |
| `Pol` | `gp1minormoon200` | `gp1minormoon200` / `201` | 2048×1024 each | generic ("Jool-system minor moon") |
| `Gilly` | `EveMoon1ScaledSpace` | `evemoon100` / `101` | 2048×1024 / 1024×512 | generic ("Eve's moon") |
| `Minmus` | `NewMunScaledSpace` | `NewMunSurfaceMap00` / `NormalMap` | 4096×2048 / 2048×1024 | **anomalous — see below** |

Some rows also carry a third, small (≤512×16) `Texture2D` reference (`desert_atmogradient`, `purple_atmogradiant`,
`JoolAtmoGradient`) — narrow gradient strips for atmosphere tinting, unrelated to the main surface texture,
consistent with the already-known `JoolAtmoGradient` from §1's original table.

**`Minmus`'s result is genuinely anomalous, not a re-run of the earlier tooling error.** The single-pass tool
independently re-derives `Minmus`'s own `GameObject` from the `scriptId` owner and finds its own
`MeshRenderer` from *that* object's own component list — there is no shared state with any other body's
lookup. It still resolves to a `Material` named `NewMunScaledSpace`, referencing `NewMunSurfaceMap00` — names
that plainly say "Mun," attached to `Minmus`'s own scaled-space renderer. Whether this is a genuine
shipped-asset mixup (a leftover/misassigned reference from development) or the texture's pixel content is
actually correct for `Minmus` despite the name cannot be determined without a full pixel decode, which is
implementation work, not this document's scope. **Recorded as observed fact, `[C]`; not explained.**

**`Kerbin` and `Mun` both fail to resolve internally, and the reason is now understood, not just observed.**
Their `MeshRenderer`'s `Material` `PPtr` has `m_FileID != 0` — a reference into a *different* `SerializedFile*,
via this file's own externals table, which this document has not decoded (§8 item 8). This is consistent with
§1's original finding that `Kerbin`'s (and `Mun`'s) textures live in `sharedassets2.assets`, not
`sharedassets9.assets` like every other body — evidently their scaled-space `Material` lives there too, not
just their `Texture2D`s. `Kerbin`'s actual texture is independently already known by name
(`KerbinScaledSpace300`/`301`); `Mun`'s equivalent has not been independently re-derived in this document
(candidates exist by name search, §7's original table, but are not re-confirmed by the structural path here).

> **Resolved in §7.17.5.** The externals table is now decoded, and the prediction in the paragraph above is
> confirmed: both are `m_FileID == 6` → `sharedassets2.assets`, resolving to `Material`s
> `NewKerbinScaledSpace` (`pathId 10`, → `KerbinScaledSpace300`/`301`, 8192×4096) and `MunScaledSpace`
> (`pathId 11`, → `NewMunSurfaceMapDiffuse`/`NewMunSurfaceMapNormals`, 4096×2048). The blank `Mun` row in the
> table above is filled in there. `Minmus`'s anomaly is narrowed but not explained: §7.17.5 shows the two are
> *distinct* materials in *distinct* files, so "the smaller moon simply shares the larger one's material" is
> excluded.

**`Ike` has only one texture reference, not two — every other body except `Pol`'s pairing style has at least
a plausible second texture.** Not yet explained; could be a body that genuinely ships without a distinct
scaled-space normal map, or the second reference could sit at a `Material` offset this document's blind scan
missed for this one object.

**Every body has a real, appropriately-sized main scaled-space texture — none are missing.** The apparent
absence a name-based search finds for 10 of the 16 non-`Kerbin`/`Mun` bodies is a naming-convention artefact:
the art pipeline built shared category templates for visually-similar minor bodies (`gp1minormoon*` for
Jool's small moons, `dwarfplanet*`/`snowydwarfplanet*` for the two "dwarf planet"-classed bodies,
`desertplanetmoon*`, `rockyMoon*`, `newoceanmoon*`, `gp1icemoon*`, `evemoon*`) and only gave the
visually-distinct headline bodies their own asset names — and even `Minmus`, one of the headline-named cases,
appears to carry the wrong headline body's name (above).

**The second texture, where present, is a normal map, not a heightmap — checked both by name and by pixel
content.** `Jool`'s is literally named `CloudPattern_NRM` and `Minmus`'s literally `NormalMap`; for the other
eight bodies whose second texture is `m_TextureFormat == 12` (`DXT5`), decoding a handful of blocks (new
`dxtpeek` mode: decodes each DXT5 block's two RGB565 colour endpoints, no full per-pixel interpolation) finds
the red channel **pinned at exactly 255 in every sampled block, for `Bop`, `Vall`, `Laythe`, `Pol`, `Dres`,
`Duna`, `Tylo`, and `Gilly` — 8 bodies, zero exceptions** — while green, blue, and alpha vary independently.
Checked against a real diffuse texture (`MunCliff [Diffuse]`) as a negative control, where all three colour
channels vary together in the 78–106 range with no channel pinned. A channel pinned at maximum while the
others carry independent data is the signature of a packed/reduced-channel normal-map encoding (the common
"one channel forced to a constant, shader reconstructs it" trick), not a diffuse and not a plain grayscale
height map (which would show all channels moving together, the opposite of what's observed). **`[C]` for "not
diffuse, matches a packed-normal-map signature" — `[P]`, not `[C]`, for "specifically a normal map" as opposed
to some other two-channel encoding**, since only the block endpoints were averaged, not a full per-pixel
decode with interpolation. Three bodies' second texture (`Eeloo`, `Moho`, `Eve`) uses `BC7`
(`m_TextureFormat == 25`), a structurally different block format `dxtpeek` does not decode — genuinely
inconclusive for those three, not evidence against the pattern.

**Consequence for implementation:** a loader that resolves scaled-space textures by trying `<BodyName>` /
`<BodyName>ScaledSpace`-style name candidates will silently succeed for the wrong subset and silently fail
for the rest. The structural path (`m_Layer == 10` → `MeshRenderer` → `Material` → `Texture2D`, `scaledspacechain`
mode) is body-name-independent, and — this section's own correction above notwithstanding — was re-verified
with a single-pass tool specifically to remove the cross-referencing failure mode that produced the first
draft's errors.

---

## 7.13 The named 2D byte-map asset: where stored elevation, colour and index maps actually live **[C]**

This is the format §7.7 and §7.10 concluded did not exist. It does, and it is the single most consequential
finding in this document for close-range terrain work.

**How it was found — the reverse direction, which is the transferable part.** §7.10 scanned forward from each
height-hierarchy scriptId asking "does this reference a `Texture2D`". Nothing matched, because these assets are
not textures. The scan that works runs the other way: `MonoBehaviour` objects with a **null `m_GameObject`** are
`ScriptableObject`-backed assets rather than scene components — §7.8 already established that split at
`156 of 156`, and used it only to explain an anomaly. Treated as a *search index* instead, it isolates every
standalone data asset in the corpus; sorting those by `byteSize` puts a 100 MB object at the top; and asking
"who points at this" (new `refsto` mode) names the consumer. Nothing about this requires guessing what the
consumer does.

### 7.13.1 Layout **[C]**

Two `scriptId`s carry it — `FD9AD6035374F36306EC62B361F751F2` (24 instances) and
`9FFCA02B0AE31BF00763F01F8E7D5B48` (1 instance) — with a **byte-identical field layout**. Offsets are relative
to `customDataStart` (§7.8's base-field end):

```
+0    int32    formatVersion       -- 1 in all 25 instances
+4    string   name                -- aligned string (§2); independent of the object's own m_Name
+N    int32    width
+N+4  int32    height
+N+8  int32    bytesPerTexel       -- 1, 2, 3 or 4
+N+12 int32    payloadLength       -- == width * height * bytesPerTexel
+N+16 byte[]   payload             -- row-major, interleaved, no per-row padding
      int32    rowStride           -- == width * bytesPerTexel
```

`N` is 4 plus the aligned length of the name string, so it shifts per instance exactly as `15` §3's
name-length arithmetic does — the same mechanism, in a different class.

**Corpus validation, all 25 instances of both scriptIds:**

| Check | Result |
|---|---|
| `formatVersion == 1` | **25 of 25** |
| `payloadLength == width × height × bytesPerTexel` | **25 of 25** |
| Layout consumes the object **exactly** — zero slack, not merely within §5's padding tolerance | **25 of 25** |
| Trailing `int32 == width × bytesPerTexel` | **25 of 25** |

Zero anomalies. This clears `04` §2's bar for `[C]` and the falsification test is stated rather than implied:
**two independent arithmetic identities must both land exactly** — the declared array length must equal a
product of three separately-read integers, *and* the total must consume the object to the byte. A misread
`bytesPerTexel` breaks the first; a misread header size breaks the second; and the trailing-`int32` check is a
third, redundant confirmation that costs nothing. Random bytes satisfying all three, 25 times, is not a
plausible reading.

### 7.13.2 The 25 assets **[C]**

Names are data literals (`06` §1.1), read from the *inner* `name` field:

| Inner name | Dimensions | bpp | Consumer component (§7.13.3) |
|---|---|---|---|
| `kerbin_height_new` | 4096 × 2048 | 1 | `_Height`, `QuadRemoveMap`, the home body's land-class component |
| `eve_height_new` | 4096 × 2048 | 1 | `_HeightNoise`, `QuadRemoveMap` |
| `desertplanet_height2` | 4096 × 2048 | 1 | `_Height` |
| `munHeightMap2` | 4096 × 2048 | 1 | `_Height` |
| `oceanmoon_height` | 4096 × 2048 | 1 | `_Height`, `QuadRemoveMap`, `_HeightNoise` |
| `moho_height` | 2048 × 1024 | 1 | `_HeightNoise` |
| `rockymoon_height` | 2048 × 1024 | 1 | `_Height` |
| `dwarfplanet1_height` | 2048 × 1024 | 1 | `_HeightNoise` |
| `snowydwarfplanet_height` | 2048 × 1024 | 1 | `_Height`, land-class |
| `icemoon_mountains` | 1024 × 512 | 1 | `_Height`, `Scatter` |
| `pyramid` | 1024 × 1024 | 1 | decal component |
| `genericoffset` | 256 × 128 | 1 | `_Height` |
| `desertplanetmoon_coloroverlay` | 1024 × 512 | 1 | `_Color` |
| `8KIndex` | **8192 × 4096** | 3 | `_TextureAtlas` (home body only) |
| `Mun [Albedo]` | 4096 × 2048 | 3 | `_Color` |
| `duna_coloraddition` | 4096 × 2048 | 3 | `_LandClass` colour component |
| `eve_coloraddition` | 1024 × 512 | 3 | `_LandClass` colour component |
| `gilly_coloraddition` | 1024 × 512 | 3 | `_Color` |
| `rockymoon_color` | 512 × 256 | 3 | `_Color` |
| `bigcrater` | 1024 × 1024 | 3 | `_Crater1`, `_Crater2` |
| `pyramidcolor` | 512 × 512 | 4 | decal component |
| `ksc_decal_heightMap` | 1024 × 1024 | 2 | launch-site decal |
| `decal_spaceport_0_height` | 1024 × 1024 | 2 | launch-site decal |
| `island_runway_decal` | 256 × 256 | 2 | launch-site decal |
| `saganface` | 512 × 512 | 2 | easter-egg decal |

**The inner `name` and the object's own `m_Name` are independent fields and genuinely disagree** for three of
the 25 assets — the table above lists inner names, and the corresponding `m_Name`s are:

| Inner `name` | Object's `m_Name` |
|---|---|
| `Mun [Albedo]` | `munColorMap2` |
| `island_runway_decal` | `island_runway_decal_heightmap` |
| `desertplanet_height2` | `desertplanet_height` |

A loader must decide which it keys on; neither is derivable from the other, and the divergence is not
systematic (one drops a suffix, one adds one, one renames entirely). Recorded as observed fact, not explained.
**§7.14's per-body tables quote `m_Name`**, because that is what a reference lookup surfaces.

**`bytesPerTexel` correlates with role, `[P]`:** every global elevation map is `1`, every launch-site/easter-egg
decal elevation map is `2`, every colour map is `3`, and the one RGBA colour map is `4`. The natural reading is
8-bit global height, 16-bit height where a runway needs sub-metre precision, RGB colour, RGBA colour. This is
`[P]` rather than `[C]` because it is a correlation across 25 assets, not a decoded semantic — the bytes say
`bytesPerTexel`, they do not say "16-bit big-endian height".

**What is deliberately *not* claimed here.** How a texel value maps to metres of elevation is **not** derivable
from these bytes. It requires the consuming component's own scale parameters (§7.14 locates two `double`s per
`_Height` instance that are dimensionally plausible for exactly that) and the arithmetic that combines them,
which is algorithm, not data. §7.14 reports those numbers as stored values and labels the interpretation `[H]`.

### 7.13.3 `8KIndex`: an index-and-blend map, not an image **[C for the classification]**

The home body's `_TextureAtlas` (§7.14.2) points at `8KIndex` — 8192 × 4096 × 3 bytes, 100,663,296 bytes of
payload, the largest single data object in the corpus. Its three interleaved channels were profiled over **all
33,554,432 texels** (new `blobchannels` mode):

| | Distinct values (of 256) | Value range | Dominant values |
|---|---|---|---|
| channel 0 | **27** | 0–57 | `40` 43.8%, `20` 23.2%, `10` 21.0% |
| channel 1 | 159 | 0–255 | `255` 54.7%, `0` 41.7%, `125` 1.3% |
| channel 2 | **26** | 0–57 | `40` 45.7%, `21` 20.5%, `49` 17.9% |

**Distinct `(c0, c1, c2)` tuples across all 33,554,432 texels: 1,145.**

This settles the classification against the alternative (a compressed or raw colour image) by a wide margin,
and the falsification test is the one that was actually run: **a colour image over a whole planet cannot have
27 distinct values in a channel, and cannot have 1,145 distinct pixel values in 33.5 million pixels.** A
photographic or hand-painted 8K surface texture would show hundreds of values per channel and tuple counts in
the millions. `[C]` for "channels 0 and 2 are indices into a closed set of at most 58 entries, channel 1 is a
near-binary weight".

**`[P]` for the two-index-plus-blend-weight reading**: channels 0 and 2 draw from the same small value set, and
channel 1 sits at an extreme (`0` or `255`) for **32,361,103 of 33,554,432 texels = 96.44%**, with the
remaining 3.56% spread across 157 intermediate values. A pair of surface-class indices with a blend factor that
is saturated almost everywhere and transitions only near class boundaries is the reading that fits; 3.56% is a
plausible fraction of a planet's surface to be within a blend band. It is `[P]` and not `[C]` because "index
into what, blended how" is shader behaviour, and this document decodes neither shaders (§7.11, §8 item 7) nor
the mapping from index to atlas tile.

**What channel 1's intermediate values are *not*:** they are not a third index — the value set is continuous
across 0–255 rather than clustered like channels 0 and 2, which is the opposite statistical signature.

---

## 7.14 PQS sub-components: a shared 24-byte header, and four decoded close-range components **[C for the header and for each component's byte layout; [P]/[H] as marked for meaning]**

§7.6 located PQS itself. Under each of the 18 PQS `GameObject`s hangs a tree of child `GameObject`s whose names
are data literals the shipped scene chose — for the home body: `_HeightNoise`, `_Material_ModProjection`,
`_LandClassOcean`, `_Material_AerialPerspective`, `_Material_SurfaceQuads`, `_PQSROCControl`, `_TextureAtlas`,
`_Height`, `_CoastlineLOD`, `_CelestialBody`, `_Material_SunLight`, plus the launch-site subtrees. Each carries
one or more game-authored `MonoBehaviour`s with no public schema.

**Mapping an instance to the body it belongs to is a prerequisite and was not previously available.** These
components' owning `GameObject`s are named `_Height`, `Scatter`, etc. — never after the body — so a
`scriptowners` listing (§7.6) cannot tell two bodies' instances apart. The new `ancestry` mode walks
`Transform.m_Father` (§7.9) upward from each instance's owning `GameObject` and prints the ancestor name chain,
which resolves every instance to a body. Every per-body table below depends on it.

### 7.14.1 The shared header **[C]**

The first 24 bytes of *every* PQS sub-component's own data are the same four fields:

```
+0    PPtr     sphere      -- 12 bytes (§7.5's shape); a back-reference to the owning PQS instance
+12   int32    flags       -- bitfield
+16   int32    enabled     -- 0 or 1
+20   int32    order       -- non-negative ordering key
```

**Corpus validation.** All 18 PQS instances were walked to every descendant, yielding 342 `MonoBehaviour`
components; 24 have fewer than 24 bytes of own data and cannot carry the header; of the remaining 318, the
cohort test is deliberately non-circular — *does `+0` read as a `PPtr` resolving to an object that
independently carries the PQS `scriptId`, or as the null reference?* That is checkable without assuming
anything about the rest of the layout. 279 of 318 qualify; the 39 that do not are components in the launch-site
and scenery subtrees, which hang under the PQS `GameObject` in the hierarchy but are not PQS sub-components
(new `pqsbase` mode, which reports the excluded set rather than quietly dropping it).

| Check, over the 279-component cohort | Result |
|---|---|
| `+0` `PPtr` points at the component's **own ancestor** PQS instance | **178 of 181** non-null |
| `+0` `PPtr` points at a *different* PQS instance | 3 of 181 — **fully explained below, not an anomaly** |
| `+0` `PPtr` is the null reference `{0,0}` | 98 |
| `+16` is `0` or `1`, with **no other value occurring** | **279 of 279** (`1` × 266, `0` × 13) |
| `+12` distinct values | **7**, all bitmask-shaped: `0` ×184, `32` ×34, `64` ×27, `34` ×14, `96` ×10, `66` ×9, `512` ×1 |
| `+20` non-negative | 279 of 279 |

The strongest single result is the first: **a component's leading 12 bytes name its own ancestor in the scene
hierarchy**, 178 times, where "its own ancestor" was computed by a completely independent mechanism
(`Transform.m_Father`). A coincidental byte pattern has no reason to agree with the hierarchy walk. `+12`
taking only seven values, every one a sum of the bits {2, 32, 64, 512}, is `[C]` as "bitfield-shaped" and `[H]`
as to meaning — nothing here says what any bit selects.

**The 3 exceptions are the finding, not the residue.** They are the `_Material_AerialPerspective` component on
each of the three ocean PQS instances, and each points at the *body's surface* PQS rather than at its own ocean
PQS: `LaytheOcean`→`Laythe`, `EveOcean`→`Eve`, `KerbinOcean`→`Kerbin`. That is **3 of 3** ocean bodies, not a
scattered handful, so it is a deliberate cross-reference rather than shipped-data damage — and it independently
re-derives the ocean roster. Contrast §7.12's `Minmus` case, which is 1 of 16 and remains unexplained: the
difference between "anomaly" and "pattern" here is a denominator, which is why `05` insists on reporting one.

**`+16` reads as an enable flag and `+20` as an ordering key — `[P]`, and the evidence is indirect but real.**
`+16` admits exactly two values across 279 components, which is what a serialized `bool` looks like and what
essentially nothing else looks like. For `+20`, each `scriptId` uses a small, characteristic set of values
(`_CoastlineLOD` always `9999`; `_TextureAtlas` and `_PQSROCControl` always `100`; the height family spreads
across `9,10,20,49,99,100`; one material component sits at `999999999` and another at `2147483647` =
`int.MaxValue`), and sentinel-looking extremes like `int.MaxValue` and `999999` are what an author writes into
a sort key to force something last. This is a shape argument, not a decode; the label is `[P]`.

### 7.14.2 `_TextureAtlas` — the home body's close-range atlas binding **[C]**

`scriptId 9FF47548B472A0832F2FC2E4E514CFD2`. **Exactly one instance in the whole corpus, on the home body** —
no other body has this component at all. 88 bytes of own data, consumed exactly:

```
+0    header (§7.14.1)      -- sphere null, flags 0, enabled 1, order 100
+24   int32   0
+28   PPtr    -> the 8192 x 4096 x 3 index map, inner name `8KIndex` (§7.13.3)
+40   PPtr    -> Material `KerbinLocalSpaceUltraQuality - 1 Blend`
+52   PPtr    -> Material `KerbinLocalSpaceUltraQuality - 2 Blend`
+64   PPtr    -> Material `KerbinLocalSpaceUltraQuality - 3 Blend`
+76   PPtr    -> Material `KerbinLocalSpaceUltraQuality - 4 Blend`
      = 88 bytes, exact
```

All five `PPtr`s resolve. The four `Material` names are data literals and extend §7.11's quality-tier table:
§7.11 found `KerbinLocalSpaceUltraQuality` as the home body's unique `Ultra` tier, and this shows that tier is
**backed by four numbered `Blend` materials plus an 8K index map, none of which any other body has.** That is a
concrete answer to "what does close-up terrain rendering need beyond the 5 quality-tier materials": for the
home body specifically, one 96 MB index map and four additional blend materials.

**`[H]` on the count relationship.** Four `Blend` materials alongside an index map whose channels 0 and 2 range
0–57 is *not* a 4-way correspondence, so the four materials are not simply "one per index value". Any account
of how 58 index values drive 4 materials is shader behaviour and is not attempted.

### 7.14.3 `_PQSROCControl` — a switch and a name, no geometry **[C], and a clean negative result**

`scriptId 439D9C2DA5169E7A72072F52A8699303`. **15 instances — exactly one per solid-surface body**, i.e. the
15 non-ocean PQS instances of §7.6, with no extras and no misses. Own data 56 or 60 bytes:

```
+0    header (§7.14.1)      -- order 100 on all 15
+24   int32 x4  = 0,0,0,0
+40   string    the body's own name, aligned (§2)
+X    int32     0
+X+4  int32     0
```

**The 56/60 byte split is fully explained by the name string**, exactly as `15` §3 explains
`CelestialBody`'s two offset groups: a 3–4 character name rounds to 8 bytes, a 5–6 character name to 12. The
60-byte instances are precisely `Eeloo`, `Gilly`, `Kerbin`, `Laythe`, `Minmus` — the identical five-body Group B
that `15` §3 derived independently from a different component. Two unrelated classes reproducing the same
partition of the roster, from the same cause, is strong corroboration for both readings.

**Negative result, stated because it closes the question the investigation opened.** "ROC" was hypothesised to
be a scatter/surface-feature placement system that would reference meshes or prefabs. **It references nothing.**
A blind `PPtr` scan (§7.7's technique, `refnames` mode) over all 15 instances at every 4-byte offset finds
exactly two resolving references in total: one `sphere` back-reference (§7.14.1) and one `Material` hit on a
single instance at `+16` — an offset the header says is the `enabled` flag, so that hit is a false positive of
the scan, not a reference. **There is no mesh, prefab, `GameObject`, or `Material` reference in any instance.**
Whatever surface-feature content this component governs is not reachable from its own serialized fields, and
this document cannot say where it lives.

**One per-body value does vary meaningfully: `+16` (`enabled`) is `1` on 14 bodies and `0` on the home body
alone.** Recorded as observed fact `[C]`; the reason is not derivable from the data.

### 7.14.4 `_CoastlineLOD` — three instances, and they are exactly the ocean bodies **[C]**

`scriptId 2D467E569C95887477DAC625DE29D261`. **3 instances, on `Kerbin`, `Eve`, `Laythe`** — precisely and only
the three bodies that §7.6 found carry a second, `Ocean`-suffixed PQS instance, re-derived here from a
different component and confirmed a third time by §7.14.1's cross-reference finding. A coastline component
existing on exactly the set of bodies that have a coast is the kind of independently-checkable structural
agreement `04` asks for. 52 bytes, consumed exactly:

```
+0    header (§7.14.1)      -- sphere non-null on all 3; flags 0; enabled 1; order 9999 on all 3
+24   int32 x3  = 0,0,0
+36   double    1.0     -- identical on all three bodies
+44   double    2.0     -- identical on all three bodies
      = 52 bytes, exact
```

Note the `double`s sit at `+36` and `+44`, i.e. 4-byte-aligned rather than 8-byte-aligned — the same packing
`15` §7 documents for the orbital elements at `+60`/`+68`. A loader must not assume `double` fields are
8-aligned within a serialized object.

**Both `double`s are byte-identical across all three bodies, so nothing here is per-body data.** The values
`1.0` and `2.0` are recorded as what the bytes say. Reading them as LOD distance thresholds is **not**
supported by this evidence and is not claimed: two constants cannot be distinguished from a threshold pair, a
range, a pair of multipliers, or defaults that were never edited. This is exactly the case `04` §4 describes as
undecidable from the data — settling it needs behavioural observation, not another scan.

### 7.14.5 `_Height` — the component that binds a body to its elevation map **[C for the layout; [H] for the two `double`s' meaning]**

`scriptId BFD85A1B14BA642AC8849254D32466AF`, one of the 12 height-family scriptIds §7.10 enumerated. 11
instances, all 60 bytes, consumed exactly:

```
+0    header (§7.14.1)      -- flags 66 where sphere is non-null, 0 where null; enabled 1 on all 11
+24   int32     0
+28   PPtr      -> a §7.13 map asset. Resolves on 11 of 11.
+40   double    A
+48   double    B
+56   int32     0
      = 60 bytes, exact
```

**`+28` resolving on 11 of 11 to a §7.13 elevation map is the reference §7.7 and §7.10 concluded did not
exist.** The per-instance values, with the body each instance hangs under (via `ancestry`):

| Body | Map asset referenced | Map dimensions | `+40` (A) | `+48` (B) |
|---|---|---|---|---|
| `Kerbin` | `kerbin_height_new` | 4096 × 2048 × 1 | 5000 | −1500 |
| `Eve` | `eve_height_new` | 4096 × 2048 × 1 | 5000 | −1500 |
| `Duna` | `desertplanet_height` | 4096 × 2048 × 1 | 6000 | 0 |
| `Laythe` | `oceanmoon_height` | 4096 × 2048 × 1 | 8000 | −2000 |
| `Mun` | `munHeightMap2` | 4096 × 2048 × 1 | 7500 | 0 |
| `Moho` | `moho_height` | 2048 × 1024 × 1 | 5000 | 0 |
| `Tylo` | `rockymoon_height` | 2048 × 1024 × 1 | 6000 | 0 |
| `Dres` | `dwarfplanet1_height` | 2048 × 1024 × 1 | 4000 | 0 |
| `Eeloo` | `snowydwarfplanet_height` | 2048 × 1024 × 1 | 4100 | −300 |
| `Vall` | `icemoon_mountains` | 1024 × 512 × 1 | 2000 | 0 |
| `Vall` | `genericoffset` | 256 × 128 × 1 | 1000 | 0 |

`Vall` has two instances, referencing two different maps at two different resolutions, with different `A`
values — so a body may stack more than one elevation map, and the pair `(A, B)` is per-instance, not per-body.

**`A` and `B` are reported as stored numbers, and their interpretation is held at `[H]` deliberately.** Every
`A` is a round multiple of 100 in the 1,000–8,000 range and every `B` is zero or a round negative value in
0…−2,000; both are dimensionally consistent with metres, and a one-byte texel scaled by `A` and offset by `B`
would produce elevation ranges of the right order. **But that is arithmetic this document cannot verify**: it
requires knowing how the consuming code combines them with the texel value, which is algorithm and is not
recoverable from these bytes. Note as a caution against the tempting reading that `A` is *not* the body's
maximum elevation — the home body's `A` is 5,000 while its highest terrain is publicly known to exceed 6,700 m,
so `A` is a scale factor inside some larger computation, not a peak height. The label is `[H]` and the useful
content is the table, not the interpretation.

**`+12` (`flags`) is `66` on the 9 instances whose `sphere` is non-null and `0` on the 2 whose `sphere` is
null.** The two fields are set or unset together, across 11 of 11 instances — consistent with `flags` being
written only when the component was fully wired up, `[H]`.

### 7.14.6 The wider map-consumer family **[C]**

The `refsto` reverse scan names every component type that references a §7.13 asset. All of these are PQS
sub-components sharing §7.14.1's header, and each puts its map `PPtr` at a fixed offset:

| Component `scriptId` | Owning node names | Map `PPtr` offset | Instances | Maps referenced |
|---|---|---|---|---|
| `BFD85A1B14BA642AC8849254D32466AF` | `_Height`, `_HeightNoise` | `+28` | 11 | elevation, bpp 1 |
| `2DF1E59B82A89FA8FA526071DD38C265` | `_Color` | `+28` | 4 | colour, bpp 1 and 3 |
| `40C08A620A0DE06970B3488119645FBA` | `_LandClass` | `+28` | 2 | colour, bpp 3 |
| `9EC44703709050B9847216CC356A39BC` | `QuadRemoveMap` | `+28` | 3 | elevation, bpp 1 |
| `2850DEEA7ABBBEFE76FD65E748CD2B88` | `_HeightNoise` | `+64` | 1 | elevation, bpp 1 |
| `A8E172629177008FC98E3F3B3589A7D7` | `Pyramid`, `_Crater1`, `_Crater2`, `Sagan`, `KSC2` | `+52`, `+88` | 5 | elevation **and** colour |
| `C05DC8FF1BFE2755789E2FC8FB2A6240` | `KSC`, `IslandAirfield` | `+52` | 2 | elevation, bpp 2 |
| `25259ABF0B16ACFC43A15354308F6A48` | `_LandClass`, `_LandClassOcean`, `Scatter` | variable (§7.15) | 5 of 13 | elevation |
| `9FF47548B472A0832F2FC2E4E514CFD2` | `_TextureAtlas` | `+28` | 1 | `8KIndex`, bpp 3 |

Three findings fall out of this table that no single component would have shown:

1. **`QuadRemoveMap` sits on the three *ocean* PQS instances and references the corresponding body's *elevation*
   map** (`kerbin_height_new`, `eve_height_new`, `oceanmoon_height`). An ocean surface consulting the land
   elevation map is exactly what deciding "is there land above sea level here, so omit this ocean quad" would
   need — `[P]`, from the structural pairing plus the node's own name, not from any decode.
2. **Maps are shared between bodies.** The `_HeightNoise` instance under `Tylo` (`2850DEEA…`) references `oceanmoon_height`, the
   ocean moon's map. The same reuse-of-another-body's-asset pattern §7.12 found for `Minmus`'s scaled-space
   texture, here at a different layer, which makes it a house style rather than a one-off mistake.
3. **Launch sites get their own higher-precision local elevation decals** (`bpp = 2`, 1024×1024 over a small
   area) layered on top of the global 1-byte map. This is the mechanism by which close-range terrain at the
   launch site is more detailed than the global map allows.


#### 7.14.6.1 The decal texel is two 8-bit channels, not a 16-bit height — `[C]`; channel roles `[P]`/`[H]`; projection open

*Added 2026-10-02 (plan 066 step 1). Instrument: `assetprobe <KSP_x64_Data> decaldump <outDir>` (`assetprobe/Decal.cs`).*
**Correction:** item 3 above, `00-project-plan.md` and the implementer copy describe these maps as "16-bit"
elevation decals. That reading came from `bpp = 2` alone and is refuted below; the earlier wording stays where it
was written, with this section as the correction.

The two `C05DC8FF` instances reference `ksc_decal_heightMap` (1024 × 1024) and `island_runway_decal` (256 × 256),
both `bpp = 2`, both passing §7.13's exact-consumption check.

**Falsification test run: read each texel as a little-endian `uint16`, then as big-endian, and look at both
bytes separately.** A smooth 16-bit field puts nearly all 256 values in its low byte, and its low byte is noise
when drawn as an image. Neither map behaves that way:

| Map | byte 0: distinct values | byte 1: distinct values | corr(byte 0, byte 1) | both bytes drawn alone |
|---|---|---|---|---|
| `ksc_decal_heightMap` | **8** of 256 (236–255) over 1,048,576 texels | 256 | **−0.994** | both smooth, no wrap edges |
| `island_runway_decal` | 253 | 256 | 0.429 | both smooth, **different** shapes |

A low byte with 8 values, or a smooth low byte, is not the LSB of a 16-bit quantity (refutes little-endian); a
high byte with smooth content and no 255→0 wrap seams is not the LSB of a big-endian one either. **`[C]`: the
texel is two independent 8-bit channels.**

**Byte 1 — `[P]` a local heightfield.** Both maps draw as smooth terrain: border ring mostly 0 (KSC: 2039 of
4092 border texels are 0, the rest 4–7; island: 500 of 1020 are 0), a raised flat region in the middle and
softer relief around it. The flat region (byte 1 ≥ 250) is a box of **363 × 411 px** on the KSC map (x
328–690, y 187–597) and a long strip of **48 × 189 px** on the island map (x 81–128, y 31–219), long axis along
image `y`. A strip is the shape a runway would flatten. `[P]`, not `[C]`: the shape is suggestive, but nothing
here measures its units.

**Byte 0 — `[H]`.** On the KSC map it is a posterized (8-level) decreasing function of byte 1, so it adds almost
nothing there; on the island map it is a separate smooth field, 255 over the left ~40 % and 3–16 on the right,
which looks like a coast. A blend weight, a second height layer or a land/sea mask all fit; nothing tested
distinguishes them.

**What this did not settle — and why, so the next attempt does not repeat it:**
- **The projection (texel ↔ surface position) is open.** The global map is 4096 × 2048, i.e. ~920 m per texel
  at the equator; the whole KSC decal spans 8 global texels (if `+28` = 7500 is its full width in metres) or 16
  (if it is a radius), and the site plateau 3–6 of them, with the global map quantised to 1 byte. Too coarse to
  register the decal's scale or orientation against it. The facility layout (`17` §5.3: ~2.4 km E–W by ~0.85 km N–S) does
  not fit the near-square KSC plateau under either "`+28` is the radius" (14.6 m/px: 5.3 × 6.0 km) or "`+28` is
  the full width" (7.3 m/px: 2.7 × 3.0 km) without also assuming the plateau is larger than the site, so it
  proves neither.
- **The height combine is open.** The candidate scalars are `+48` (220 / 110), `+64` (70 / 200) and `+84`
  (0 / −85). The only absolute height available is the island object's `|v| − R` = 43.6 m (`17` §3.2); the KSC
  vector is direction-only (`|v|` = 591,227.5 m). One equation does not fix three unknowns. Recorded as a
  negative result.
- **What would close it:** a behavioural observation (`11`) of terrain height at known offsets from either site —
  e.g. surface altitude at the pad, at both runway ends and at a few points 2–5 km out — would fix both the scale
  and the combine against the two maps at once.

#### 7.14.6.2 Registering the island decal against the airfield's ground mesh — rotation `[P]`, scale bounded, height combine **not** determined (negative result)

*Added 2026-10-03, after §7.14.6.1. Instrument: `analysis-tools/decalfit` (modes `extent`, `fit`, `fit noskirt`).*

§7.14.6.1 left the projection open because the global height map is too coarse to register against. This
section tries a finer reference that is in the shipped bytes: the `IslandAirfield` prefab's `_ground` mesh
(2,353 vertices). Composed through its `Transform` chain, every vertex is a terrain-height sample in metres
in the site frame. The search fits a rotation, a mirror flag, a scale in m/px and a pixel offset from the
image centre, scored by Pearson *r* between vertex height and bilinear-sampled byte 1.

Vertex heights: 2,242 of 2,353 lie between 12.9 and 17.9 m; 51 are near −140 m and 60 near −40 m (skirt
geometry below the shoreline).

| Run | Best rotation | Scale (m/px) | Offset (du, dv) px | *r*, byte 1 (all vertices used) |
|---|---|---|---|---|
| `fit`, all 2,353 vertices | 283.75° | 7.025 | (7.75, 1.75) | 0.950 |
| `fit noskirt`, 2,242 vertices with y ≥ 0 | 287.75° | 8.750 | (−3.5, 17.25) | 0.641 |

**Mirror: unmirrored `[P]`.** It wins every top coarse fit in both runs.

**Rotation: 282–288° `[P]`.** It is consistent across runs, and independently consistent with `extent`. The
mesh's flat top (y ≥ 17 m, 2,167 vertices, x −684…573, z −400…19) has its principal axis at −16.0° from the
site frame's +x axis. The fitted rotation maps that axis onto image *y*, where §7.14.6.1 found the decal's
long flat strip.

**Scale: about 7–9 m/px, not decided.** The two fits disagree (7.0 against 8.75). The flat top's long extent
(about 1,257 m) against the strip's 189 px gives about 6.9. Neither §7.14.6.1 reading of `+28 = 1200` fits
cleanly: as a radius it gives 9.375 m/px (2,400 m / 256 px), as a full width 4.69 m/px.

**Height combine: not determined — recorded as a negative result.** The fitted lines contradict each other:
`y = −124.23 + 0.5609·b1` (all vertices) against `y = −233.81 + 0.9868·b1` (without the skirt). The reasons
are specific:
- above the water the mesh spans only about 5 m of height, and most of it lies where byte 1 is saturated
  (≥ 250), so there is almost no signal;
- the r = 0.95 fit is carried by about 110 skirt vertices, and nothing in the data shows whether they follow
  real terrain or are modelling skirt below the waterline.

Do not use either line as the combine.

**What is still needed:** §7.14.6.1's behavioural observation is unchanged and still blocking. One data-only
attempt is untried: the same fit at the space centre, using `17` §5.3's facility positions and the tier
prefabs' ground-collider meshes. It has much more relief and may pin scale and rotation. It is unlikely to
fix the combine, since that plateau is also saturated in byte 1.

**Update, 2026-10-03 — measured terrain heights now exist, `[P]` ceiling.** See
`observations/OBS-2026-10-03-launch-site-terrain-heights.md`, and **read its §0 first**: the values come from
the owner's decompiled reconstruction under an explicit, recorded waiver, so nothing promoted from them may go
above `[P]` until shipped-game spot checks agree. What they settle:
- the space-centre plateau is flat at 64.785 m out to 4 km north of the decal centre. That fits `+28` as the
  decal **radius** (14.65 m/px) and not as the full width;
- a direct byte-1 → height correlation fails (best r = 0.66, `decalfit points <csv>`), because off-plateau
  terrain follows the planet-wide map.

The height formula therefore has to be fitted as global terrain combined with the decal, against the record's
land rows. That fit is still to do.


#### 7.14.6.3 The space-centre fit, tried — rotation unconstrained, scale bounded below only (negative result)

*Added 2026-10-03, closing §7.14.6.2's "untried" item. Instrument: `analysis-tools/decalfit` with `ksc`
(modes `list`, `prefabs`, `fit`, `contain`; `mesh=<regex>` selects meshes, `mpp=<list>` the scales for `contain`).*

**Reference built.** The top-tier prefab of each of the ten facility nodes in `17` §5.3 (`LaunchPadLevel4`,
`CrawlerwayLevel4`, `VABLevel4`, `MissionControlLevel3`, `RunwayLevel2`, `SPHLevel3`, `RnDLevel4`,
`AstronautComplexLevel3`, `AdminLevel3`, `TrackingStationLevel3`; `RunwayLevel3` has no ground mesh), composed at
the node's position (and `LaunchPad`'s +90° about `y`), with the prefab root's own residual transform excluded as
in `17` §7.1. Check on the composition: every building's lowest vertex lands at y = 24.8, `17` §5.3's plateau
height. Meshes named `ground`/`grass`/`collider`: **14,914 vertices**, of which 14,586 lie between 20 and 30 m.
Only the runway's `groundPlane` (151 vertices) reaches down to y ≈ 0.

**Height fit (`fit ksc`): no signal.** Search: rotation 0–360° in 4° steps, both mirrors, 4–16 m/px, offsets
±440 px. The top coarse fits scatter across rotations (200°, 32°, 260°, 12°, 192°, 292°) and flip mirror, with
r between 0.45 and 0.49 on the subsample. The fine fit is r = 0.285 over all vertices, with slope 10.1 m per
byte-1 step, which is not a terrain height scale. As §7.14.6.2 predicted, the facility ground sits where byte 1
is saturated, so there is nothing to correlate.

**Containment (`contain ksc`).** For each rotation and mirror: the best fraction of footprint vertices inside
byte 1 ≥ 250, over offsets ±440 px in 8-px steps.

| m/px | rotations (of 360) where the whole footprint fits, unmirrored / mirrored |
|---|---|
| 7.0 | 246 / 246 (excluded: about 73–128° and 252–308°) |
| 7.25 | 343 / 333 |
| 7.5, 7.75, 8, 9 | 360 / 360 |

So the footprint constrains no rotation above ~7.5 m/px. Below that it only says the runway's long axis cannot
lie along image *x* at 7 m/px. Combined with §7.14.6.2's ~285°, it gives a **lower bound of about 7.0–7.25
m/px at the space centre** `[P]`. That is consistent with the island's 7–9 m/px, but not a decode.

**Recorded observation, not a decode — `[H]`:** the island's fitted rotation (283.75–287.75°) brackets
360° − 71.91° = 288.1°, i.e. minus its longitude. That is what a decal aligned to the body's axes rather than to
the site would show. The space-centre fit was meant to test it (predicted 360° − 74.60° = 285.4°) and could not,
for the reasons above. With one site agreeing, it stays a hypothesis.

**Status unchanged:** the projection's scale and the height combine still need §7.14.6.1's behavioural
observation.


#### 7.14.6.4 The space-centre combine, fitted against OBS-2026-10-03 — `[P]` (ceiling set by that record's §0)

*Added 2026-10-03. Data: `observations/OBS-2026-10-03-launch-site-terrain-heights.md` — **read its §0**: the
values were taken from the decompiled reconstruction under an owner waiver, so nothing here rises above `[P]`
until spot readings in the shipped game agree. Instrument: `decalfit ... combine <csv>` (env `DECALFIT_SCAN=1`,
`DECALFIT_ALPHA`, `DECALFIT_STEP`).*

**The global term.** The planet-wide sampler (Periapsis.Data `BodyElevationSampler`, no decals, the home
sea-level correction) needs longitude `90° − ` the game's longitude, the sim's `atan2(X, Y)` convention
(r = 0.723 over 58 points against the next-best mapping's 0.473). Against the 6 space-centre points the decal
cannot reach, observed ≈ 39.2 + 0.916 · global, RMS 47.7 m: the global term itself is good to about ±50 m here.

**Model:** `terrain = g + α · (P − g)`, g the calibrated global term, scanned over orientation (0.5° steps),
mirror, and the blend source, with the scale fixed by `+28` = disc radius (14.65 m/px, §7.14.6.2 update).

| α from | best orientation | RMS inside the disc | fitted P | n |
|---|---|---|---|---|
| `(255 − byte 0) / 19`, clamped | **328.5–330.5°, mirrored** | **37.7 m** | 65.1 m | 29 |
| `byte 1 / 255` | 330–332°, mirrored | 36.6 m | 70.6 m | 31 |
| `byte 0 / 255` | 90° mirrored | 259 m | −41 m | 32 |
| `(255 − byte 0) / 255` | 30° mirrored | 104 m | 5165 m | 29 |

- **Orientation: about 330°, mirrored `[P]`.** The two models that fit agree on it independently. Unmirrored
  rotation 0° gives ~115 m.
- **Blend source: byte 0 `[P]`.** With α from byte 0 the observed plateau comes out *exactly* flat: all 17
  plateau and anchor points (pad, both runway markers, space-centre origin, 2 km N/NE/NW, 4 km N/NW) sit where
  byte 0 = 236, α = 1, and the prediction is 64.785 m with zero error. With α from byte 1 the same points
  spread by several metres, which the data does not show. Byte 0's 8 levels (236…255, §7.14.6.1) are then a
  19-step blend weight; 255 on all 4,092 border texels means the decal fades to nothing at its own edge.
- **P: 64.785 m, observed, not decoded.** The free fit gives 65.1 m. None of `+48` / `+64` / `+84` (220 / 70 / 0)
  produces it; `+64 + +84` = 70 matches the byte-1 model's 70.6 m and is recorded as `[H]`.
- **Residuals** beyond 4 km are up to ±460 m where α is small, which is the global term's own error amplified,
  not decal structure (back-solving P there gives −730…+1015 m).

**The island: not determined.** Inside RMS 47 m (byte 1, 118° unmirrored, n = 9) to 75 m (byte 0, 258°
mirrored, P 149 m against ~113 m observed); orientation and source disagree between models and the disc holds
few points. Its byte 0 is a coast-like field (§7.14.6.1), not a blend weight like the space centre's.

**Consumed by:** Periapsis plan 066 (`data/Scene/LaunchSiteDecalCatalog.cs`, `DecalCombine`), which applies the
space-centre rule and leaves the island's decal inert.

---

## 7.15 The land-class and scatter component: biome boundaries and close-range scatter objects **[C for the record structure and the name lists; [P]/[H] as marked]**

**Correction (2026-10-13, §7.22).** The heading and the paragraphs below call these land classes "biome
boundaries" and "biome names". That was an inference from the names alone. The player-facing biomes are a
separate asset with its own `scriptId`, names and lat/lon map (§7.22). Only one name (`Tundra`) appears in both
sets, and two bodies with biomes (`Moho`, `Dres`) have no land-class component. Read "biome" in this section
as **terrain land class**. The record structure below is unaffected.

`scriptId 25259ABF0B16ACFC43A15354308F6A48`. **13 instances, one per body**, on `GameObject`s named
`_LandClassOcean` (home body), `_LandClass` (`Duna`, `Eve`, `Eeloo`, `Laythe`) or `Scatter` (`Bop`, `Gilly`,
`Ike`, `Minmus`, `Mun`, `Pol`, `Tylo`, `Vall`). One class serving all three node names is itself the finding:
land classes and scatter objects are **the same structure**, and the node name reflects which part a given
body populates. `Moho` and `Dres` have no instance at all — 13 of the 15 solid-surface bodies.

Sizes scale with body complexity and the home body's is by far the largest: 664 bytes (the eight `Scatter`-only
bodies), 884 (`Pol`), 1220 (`Minmus`), 1572 (`Eve`, `Eeloo`), 2128 (`Duna`), 2972 (`Laythe`), **7908 (the home
body)**. Sizes are irregular because the records contain variable-length strings, so no fixed stride exists —
which is why `customtable` (fixed-offset columns) cannot read this component and two different instruments were
needed (`objstrings`, `objrgb`).

### 7.15.1 Record structure **[C]**

Derived without assuming a layout, from the two properties that survive variable-length records: the offsets of
aligned strings, and runs of `float32` constrained to `[0,1]`.

**Land-class record.** Letting `E` be the offset just past the class's own aligned name string:

```
name            aligned string (§2) -- the land class's own name
E+0    float32[4]   colour A (RGBA)
E+16   float32[4]   colour B (RGBA)
       ... 196 bytes not decoded ...
E+228  float32[4]   quad C
E+248  float32[4]   quad D
       ... 
E+324  scatter records begin (first scatter's name string starts here)
```

**The `E+324` figure is the load-bearing measurement and it is exact.** Across all 11 of the home body's land
classes, whose names range from 6 to 15 characters and therefore start at 11 different offsets, the distance
from the *end of the name* to the *start of the first scatter's name* is **324 bytes, 11 times, with zero
variation**. That is the falsification test for the record shape: a wrong reading of the name-alignment rule or
of the fixed block's size would produce a scatter of values, not one repeated 11 times across 11 different
name lengths.

Colours A and B were confirmed the same way — at `E+0` and `E+16` on every land class, four `float32` all
within `[0,1]`, with the fourth consistently `1.0`. Examples (data literals for the class names):

| Land class | Colour A (RGB) | Colour B (RGB) |
|---|---|---|
| `BaseBeach` | 0.6940, 0.6314, 0.4732 | 0.6045, 0.5821, 0.4544 |
| `BaseLand` | 0.2351, 0.2761, 0.1902 | 0.1512, 0.2015, 0.0853 |

Sand-coloured for the beach class and dark green for the land class is the correct qualitative result for a
home body with beaches and vegetation, which is corroboration that these are surface colours — `[P]` for
"surface/terrain colour" specifically, `[C]` for "two RGBA quadruples in `[0,1]` at these offsets".

Quads C and D at `E+228`/`E+248` read `(1.0, 0, 0, 0.5)` and `(0.5, 0, 0, 0.5)` for `BaseBeach`, and
`(1.0, 0, 0, 0.5)` and `(0.75, 0, 0, 0.9)` for `BaseLand`. Offsets confirmed constant relative to `E` across
classes; **contents not interpreted** — with two of four components always zero these do not look like colours,
and nothing in the data distinguishes a coverage/altitude/latitude range from a blend parameter. `[H]`.

**Scatter record.** Two aligned name strings 8 bytes apart, then, at fixed offsets from the record start:

```
+0     aligned string   scatter name
+X     aligned string   second name (8 bytes after the first string's end)
+56    PPtr             -> Material
+68    PPtr             -> Mesh
       ... total 116 bytes when both names round to 12 ...
```

The `+56`/`+68` offsets were verified within a single body's records and across bodies: for the home body's
`BaseBeach` class, the three scatter records at `+372`, `+488` and `+604` put a `Material` at `+428`, `+544`
and `+660` — `+56` in every case — and a `Mesh` at `+440` and `+672` (`+68`), the middle record's `Mesh` `PPtr`
being null. Resolving them gives data-literal asset names: `Material mapletree` + `Mesh mapletree`,
`Material scatter_grass_00`, `Material scatter_rock_00` + `Mesh Rock00`.

### 7.15.2 The home body's land classes and scatter objects **[C]**

Eleven land classes, in serialized order (data literals):

`BaseBeach`, `BaseLand`, `BaseMountains`, `BaseSnow`, `Tundra`, `DesertGround`, `DesertMountains`,
`RockyGround`, `IceCaps`, `Ocean Bottom`, `Savannah`.

Scatter names appearing across them: `Tree00`, `Grass00`, `Rock00`, `Pine00`, `cactus`, `boulder`. Other bodies
use `SnowBoulder`, `IceBoulder`, `stalactite`, `Rock00`, `boulder`; their scatter `Material`/`Mesh` references
resolve to `brown_cliff`, `brownrock`, `red_cliff`, `snowboulder`, `gilly_scatter`, `ikeScatter`, `vallScatter`,
`scatter_rock_minmus`, `scatter_rock_laythe`, and `Mesh` objects `boulder`, `vallScatter`, `Cube`, `Rock00`.

These are the close-range scatter objects — the per-biome trees, grass and rocks that appear only near the
camera — and they connect to §7's original observation that `sharedassets0.assets` holds per-body scatter
*textures* (`Kerbin_baobab_Tree_D/N`, `Kerbin_Giant_Quartz_E/D/S/N`, `Mun_Stone_D/N`). That section could only
note the textures existed; the binding from biome to scatter mesh and material is here.

**A trailing array follows the land-class array**, at `+7360` onward in the home body's instance: five records
of stride **92** (not 116), each with a *single* name string — `Tree00`, `Grass00`, `boulder`, `Pine00`,
`cactus` — after which the component's map-asset `PPtr` (§7.14.6) sits at `+7824`, 84 bytes before the object's
end. Recorded as observed structure; **not decoded**. The single-name, different-stride shape says it is a
different record type from the per-class scatter references, plausibly the definitions those references name,
but nothing here establishes that.

### 7.15.3 Negative result: string scanning has a specific false-positive mode worth knowing

Two "strings" in the home body's instance read as `"fff"` and `"333?"`. Neither is a string. `333?` is the four
bytes `33 33 33 3F`, which is `float32 0.7`; `fff` is part of `66 66 66 3F` = `0.9`. They are found because the
preceding `int32` happens to equal 3 or 4 and the following bytes happen to be printable ASCII. **Any
length-prefixed-string scanner over float-dense data will produce these**, and they cluster exactly where real
parameters live, which makes them maximally misleading. The check that separates them is cheap and should be
routine: re-read the candidate's bytes as a `float32` and see whether a round value appears.

The `PPtr` scan has the mirror-image floor: `{fileId: 0, pathId: 1}` resolves in every file, so any occurrence
of the byte pattern `01 00 00 00 00 00 00 00` preceded by a zero `int32` reads as a valid reference. §7.7
already noticed the symptom — "two more recurring offsets resolve to the same object, `pathId == 1`, on every
instance regardless of body" — and correctly discounted it; naming the cause here so the next reader discounts
it immediately rather than re-deriving it.

---

## 7.16 Scaled-space size law — linear, divisor 6000 **[C]**

Plan 013 Block 0 / standing-plan item 26. Instrument: `analysis-tools/assetprobe` mode `scaledspacescale`.

Every non-star body §7.12 located, plus the star, has an `m_Layer == 10` GameObject that is a **scene
root** (no parent scale). It carries a `SphereCollider`. Display radius in that layer is

```
displayR = SphereCollider.m_Radius × Transform.m_LocalScale.x
```

(`m_LocalScale` is uniform on all 17). Compared to `15` §4 `m_Radius`:

| Body | `m_Radius` (m) | `localScale` | `colliderR` | `displayR` | `R / 6000` | ratio |
|---|---:|---:|---:|---:|---:|---:|
| `Kerbin` | 600,000 | 0.1000 | 1000 | 100.00 | 100.00 | **1.000** |
| `Tylo` | 600,000 | 0.1000 | 1000 | 100.00 | 100.00 | **1.000** |
| `Jool` | 6,000,000 | 1.0000 | 1000 | 1000.00 | 1000.00 | **1.000** |
| `Dres` | 138,000 | 0.0230 | 1000 | 23.00 | 23.00 | **1.000** |
| `Pol` | 44,000 | 0.073333 | 100 | 7.333 | 7.333 | **1.000** |
| `Vall` | 300,000 | 0.5000 | 100 | 50.00 | 50.00 | **1.000** |
| `Duna` | 320,000 | 0.05335 | 1000 | 53.35 | 53.333 | 1.000 |
| `Laythe` | 500,000 | 0.0833 | 1000 | 83.30 | 83.333 | 1.000 |
| `Eve` | 700,000 | 0.1166 | 1000 | 116.60 | 116.667 | 0.999 |
| `Mun` | 200,000 | 0.0333 | 1000 | 33.30 | 33.333 | 0.999 |
| `Moho` | 250,000 | 0.04175 | 1000 | 41.75 | 41.667 | 1.002 |
| `Ike` | 130,000 | 0.0217 | 1000 | 21.70 | 21.667 | 1.002 |
| `Eeloo` | 210,000 | 0.0349 | 1000 | 34.90 | 35.00 | 0.997 |
| `Minmus` | 60,000 | 0.0101 | 1000 | 10.10 | 10.00 | 1.010 |
| `Bop` | 65,000 | 0.1118 | 100 | 11.18 | 10.833 | 1.032 |
| `Gilly` | 13,000 | 0.0242 | 100 | 2.42 | 2.167 | 1.117 |
| `Sun` | 261,600,000 | 40.00 | 1000 | 40,000 | 43,600 | 0.917 |

**13 of 17 match `R / 6000` to three figures or better.** The four residuals are authored
tweaks on a shared sphere (`Gilly` +12%, `Bop` +3%, `Minmus` +1%, the star −8% — that last
one is exactly `scale = 40`, a round number, not 43.6). Not a second law.

Four small bodies use `colliderR = 100` instead of 1000 and a 10× larger `localScale`; the
*product* is still `R / 6000`. Naive `localScale / R` without the collider looks like two
populations. It is one law plus two collider sizes.

**Positions are not compressed orbits.** `Kerbin` sits at the origin; the others are at
round layout coordinates (`Eve` 500, `Moho` 1000, `Jool` 2500, …). `Kerbin`'s SMA
(`15` §7, 1.360×10¹⁰ m) over 6000 is 2.27×10⁶, not 0. Runtime must move these objects;
the scene file is a diagram.

**Close layer is metres.** The matching `m_Layer == 15` body objects (PQS) are
`localScale = (1,1,1)`, `localPosition = 0`.

**Two cameras, not one Factor.** `level9` / `GameManagement` has `Camera LocalSpace`
(with `Camera 00` / `Camera 01` children) and `Camera ScaledSpace`, plus `GalaxyCamera`.
That is the original's answer to “a 2 m craft and an outer planet cannot share one
Unity scale.” The 6000 divisor is the distant camera's number; 1 is the local camera's
number. Neither value appears as a named key in `Physics.cfg` or `GameData`.

---

## 7.17 The externals table: resolving a `PPtr` whose `m_FileID` is nonzero **[C]**

This closes §8 item 8. §7.5 established `PPtr`'s shape (`int32 m_FileID`, `int64 m_PathID`) and that
`m_FileID == 0` means "this file's own object table". Every structural claim in §3–§7.15 was validated using
only those internal references; a nonzero `m_FileID` was left unresolved, which blocked two already-identified
things (§7.12's home-body and moon scaled-space `Material`s, and `17-ksc-facility-data.md` §10 item 3's 37
external facility meshes). Both are resolved below.

The table is a **container-level** structure, not a class layout: it belongs with §3–§5, and §4/§5 now point
here. It is placed in the §7 family only because it was derived after them.

### 7.17.1 Position and layout **[C]**

The metadata region continues past the object table (§5). Everything from there to the end of the metadata
region is:

```
int32     scriptTypeCount
scriptTypeCount x:
  int32   localSerializedFileIndex   -- same convention as PPtr.m_FileID (§7.17.2)
          align to 4                 -- no-op at this stride in this corpus; see the caveat below
  int64   localIdentifierInFile      -- pathId, in the file that index names
int32     externalsCount
externalsCount x:
  cstring (empty)                    -- zero-length in 231 of 231 entries in this corpus
  byte[16] guid
  int32   type
  cstring pathName
int32     refTypeCount               -- 0 in 39 of 39
refTypeCount x: (not exercised by this corpus -- see below)
cstring   userInformation            -- empty in 39 of 39
```

Note the encoding change: the strings here are **NUL-terminated C strings**, not the `int32`-length-prefixed
aligned strings §2 specifies for object payloads. §2 already records that C strings are used "only inside the
fixed header … never in the metadata/object sections" — **that was too narrow and is corrected here**: they
are used in the metadata's *tail* as well. The earlier statement was written when the metadata tail had not
been read at all, so it generalised from the one place C strings had been seen.

**The landing oracle, and the constant it produced.** The metadata region ends at **`20 + metadataSize`**, and
the parse above lands **exactly** there on **39 of 39** files — zero overshoot, zero shortfall, no tolerance.
The base was derived, not assumed: reading `metadataSize` as counting from offset 16 (the end of §3's four
big-endian `uint32`s) left the parse overshooting by exactly **4 bytes on all 39 files**. A *constant* error
across the whole corpus rather than a distribution is the signature of a wrong base, not a wrong layout, and
`16 + 4 = 20` is precisely the end of the endianness byte and its three reserved bytes. This is the same
oracle role `fileSize` plays for the header (§3) and object-span tiling plays for the object table (§5): a
single byte wrong anywhere in the layout shifts the landing, and a wrong `externalsCount` or `guid` width
would derail every subsequent `cstring`.

**`dataOffset` is not the metadata end** and must not be used as one: the parse lands exactly on `dataOffset`
in only **2 of 39** files. `dataOffset` is rounded up separately (to 4096 in the small files), so there is a
gap of unused bytes between the metadata end and the start of object data.

**What is and is not exercised.** `refTypeCount` is `0` in **39 of 39** files, so the per-entry `refType`
layout is **`[H]`, not `[C]`** — it is written down above only so a loader knows where it would sit, and it
has never been executed against a byte in this corpus. Likewise, the `align to 4` inside the `scriptTypes`
entry is a no-op at this stride (4 + 8 = 12 bytes, already aligned); it is retained because removing it costs
nothing and its presence cannot be falsified here. The leading empty `cstring` in each externals entry is
zero-length in **231 of 231** entries, and `type` is `0` in **231 of 231** — neither field varies, so `05`
§6's "a constant is not a mask" caution applies: nothing is claimed about what `type` selects.

### 7.17.2 The indexing base is 1-based, and this was measured, not assumed **[C]**

`m_FileID == 0` names the file itself; `m_FileID == N` for `N ≥ 1` names `externals[N − 1]`.

This is exactly the kind of off-by-one `05` §4 says to settle by exhaustive fit rather than by preference, so
both bases were encoded and scored against the same corpus. The denominator is every `PPtr` reachable from a
layout this document (or `17`) has already corpus-validated — `GameObject.m_Component` (§7.5),
`Transform.m_GameObject`/`m_Children`/`m_Father` (§7.9), `MonoBehaviour.m_GameObject`/`m_Script` (§7.8),
`Material.m_Shader` (§7.11), and `MeshFilter.m_GameObject`/`m_Mesh` (`17` §6). **A blind byte scan was
deliberately not used for the denominator**: it manufactures plausible-looking `PPtr`s out of float data
(§7.15.3 documents that exact failure mode), which would make the ratio meaningless.

**277,913 `PPtr`s examined: 637 null, 263,357 internal, 13,919 external.**

| Base | Index in range | Target file present on disk | Target `pathId` present in target's object table |
|---|---|---|---|
| **1-based**, `externals[m_FileID − 1]` | **13,919 of 13,919** | **13,919 of 13,919** | **13,919 of 13,919** |
| 0-based, `externals[m_FileID]` | 13,829 of 13,919 | 13,829 of 13,919 | **874 of 13,919** (6.3 %) |

The 0-based reading survives the *in-range* test almost completely and collapses on the one that matters. That
is the structural point `04` §3 and this document's own §1 keep making: an arithmetically-tolerable reading is
not a correct one. A 6.3 % fit is refuted, not "partially right" (`05` §4).

**Three further checks, each independent of the one above and of each other:**

1. **`m_FileID` attains `externalsCount`.** In `resources.assets`, `sharedassets0.assets`,
   `sharedassets2.assets` and `sharedassets7.assets`, the largest `m_FileID` observed equals that file's
   `externalsCount` exactly — which under 0-based indexing would be out of range. **4 files, on their own,
   falsify 0-based** without reference to any resolution statistic.
2. **Class agreement: 13,919 of 13,919.** Nothing in the externals table records what *class* a reference
   ought to have, yet every resolved target's `classId` matches the class its source field declares —
   `m_Script` → `MonoScript` (115), `m_Shader` → `Shader` (48), `m_Mesh` → `Mesh` (43), `m_GameObject` →
   `GameObject` (1). Zero exceptions.
3. **Name plausibility: 20 of 20.** The corpus declares **231 entries** across 39 files naming **20 distinct**
   `pathName`s, and **20 of 20 name a file that exists in the data directory** — 18 of this document's own
   corpus files, plus the two Unity engine builtin pseudo-files. A table read at a wrong offset resolves to
   garbage strings; this one resolves to the shipped file list.

### 7.17.3 What the entries actually contain **[C]**

`pathName` is an editor-side path, mapped onto a shipped file by **basename**, looked up first in the data
directory and then in its `Resources/` subdirectory. Two of the twenty are not this document's corpus files at
all but Unity's own builtin asset libraries, shipped alongside the game:

| `pathName` | Maps to | Declared by |
|---|---|---|
| `Library/unity default resources` | `<data>/Resources/unity default resources` | **39 of 39** files |
| `Resources/unity_builtin_extra` | `<data>/Resources/unity_builtin_extra` | 19 of 39 files |

The `guid` field is **all-zero for 18 of the 20** distinct `pathName`s — every ordinary `.assets`/`level*`
target — and carries a *constant, nonzero* value for exactly the two builtin pseudo-files
(`00000000000000000E00000000000000` for `Library/unity default resources`,
`00000000000000000F00000000000000` for `Resources/unity_builtin_extra`), identically in every file that
declares them. So the `guid` is **not** a usable key for the shipped files; resolution must go through
`pathName`. **`[C]` for the observation, `[H]` for why** — an all-zero GUID plausibly means "resolve by path,"
but nothing in this corpus tests that, since no non-builtin entry ever carries one.

**Entry order is not fixed and a loader must not assume it.** The first entry is `globalgamemanagers.assets`
in 27 of 39 files, `Resources/unity_builtin_extra` in 9, and `Library/unity default resources` in 3.
Per-file `externalsCount` ranges from 1 to 11.

### 7.17.4 `scriptTypes` is the list §4's `scriptTypeIndex` indexes — and §4's correction over-corrected **[C]**

§4 recorded a correction: gating the 16-byte `scriptId` on `scriptTypeIndex != -1` corrupted every
`MonoBehaviour`-heavy file, and the fix was to gate on `classId == 114`. **That fix is right and stands.** But
that correction also asserted `scriptTypeIndex` is "a plain 0-based index into an internal per-file script
list, **not a signed sentinel field**," and the second half of that is wrong. Both halves can be tested now
that the list itself is decoded, and the list is the `scriptTypes` array above:

| Check | Result |
|---|---|
| `scriptTypes` entries that resolve as a `PPtr` under §7.17.2's rule | **1250 of 1250** |
| …of which the target is a `MonoScript` (`classId == 115`) | **1250 of 1250** |
| Files where `scriptTypeCount` equals that file's `classId == 114` type-entry count | 37 of 39 |
| `classId == 114` type entries whose `scriptTypeIndex` indexes the array in range | 1250 of 1252 |

The two exceptions are fully explained rather than left as anomalies. They are one type entry each in `level3`
(entry 7) and `sharedassets0.assets` (entry 333), and both have `scriptTypeIndex == -1` **together with an
all-zero `scriptId` and an all-zero `oldTypeHash`** — a real "this type entry names no script" sentinel, 2 of
1252. So `-1` *is* a sentinel; what was wrong in the original reading was using it to decide whether the
16-byte field is *present on disk* (it always is, for `classId == 114`) rather than whether it is *meaningful*.
The earlier reasoning failed because the two facts — "is the field there" and "does the field mean anything" —
were conflated into one condition, and the corpus sample that exposed the first said nothing about the second.

That the `scriptTypes` entries resolve 1250 of 1250 to `MonoScript` is also a **fourth independent
confirmation of the 1-based rule**, on a field that is not a `PPtr` at all by declaration and was not part of
the 13,919 denominator.

### 7.17.5 Resolving §7.12's home-body and moon scaled-space `Material`s **[C]**

§7.12 could not resolve two of its sixteen rows: the home body's and its major moon's `MeshRenderer` →
`Material` reference has `m_FileID != 0`. Both are `m_FileID == 6` in `sharedassets9.assets`, which
§7.17.2's rule resolves to `externals[5]` = `sharedassets2.assets`:

| Body | `pathId` | `Material` `m_Name` | Size | `Texture2D`s it references |
|---|---|---|---|---|
| `Kerbin` | 10 | `NewKerbinScaledSpace` | 508 B | `KerbinScaledSpace300` / `KerbinScaledSpace301`, 8192×4096, `m_TextureFormat` 25 (`BC7`); plus `AerialRampKerbin2`, 512×16 |
| `Mun` | 11 | `MunScaledSpace` | 420 B | `NewMunSurfaceMapDiffuse`, 4096×2048, format 10 (`DXT1`); `NewMunSurfaceMapNormals`, 4096×2048, format 12 (`DXT5`) |

**This is a prediction that was made before the table was decoded and then confirmed by it.** §1's original
name-based survey put `KerbinScaledSpace300`/`301` in `sharedassets2.assets`, and §7.12 inferred from the
unresolved `m_FileID` that the `Material` must live there too. The structural path — which knows nothing about
either name — lands on exactly that file and on materials carrying exactly those textures. That agreement
between two independent methods is the falsification test this subsection rests on, in the same form §6.1
used for the scene-name table.

It also fills in §7.12's blank row for `Mun` (that document could not re-derive it structurally) and the
small third gradient texture (`AerialRampKerbin2`) matches the `≤512×16` atmosphere-strip pattern §7.12
already observed on other bodies.

**This narrows §8 item 9** (why the smaller moon's scaled-space assets are named after the larger one) without
closing it. `Minmus`'s material is `NewMunScaledSpace`, `pathId 581` **in `sharedassets9.assets`**, referencing
`NewMunSurfaceMap00`/`NormalMap`. `Mun`'s is `MunScaledSpace`, `pathId 11` **in `sharedassets2.assets`**,
referencing `NewMunSurfaceMapDiffuse`/`NewMunSurfaceMapNormals`. They are **distinct objects in distinct files
with distinct textures** — so this is not one body sharing another's material, which was the cheapest
available explanation and is now excluded. It is a separate asset that carries a misleading name.

**Scope caveat, stated plainly.** `Renderer`'s own field layout is not decoded in this document, so the
`m_Materials` `PPtr` above was located by §7.12's blind offset scan (offset 68 in the `MeshRenderer`, the same
offset for both bodies, both resolving to a correctly-named `Material`), not from a validated layout. It is
therefore **not** part of §7.17.2's 13,919 denominator. The resolution itself is `[C]` — a wrong offset does
not produce a `Material` whose name matches the body twice over — but the count is not.

### 7.17.6 Resolving `17`'s 37 external facility meshes, and refuting its `[P]` **[C]**

`17-ksc-facility-data.md` §6 accounted for every `MeshFilter` in the 33 facility tier prefabs as
`578 + 37 + 1 = 616`, and labelled the 37 external ones `[P]` as *probable engine-builtin primitives*
(cube/cylinder/sphere used as simple shapes or collision proxies), on the grounds that they use only 2
distinct `m_FileID` values and 8 distinct `pathId`s with one used 15 times. Re-running that accounting with
the externals table decoded reproduces `17` §6 exactly — **33 roots, 616 `MeshFilter`s, 578 internal, 37
external, 1 null, 616 of 616 accounted, 0 dangling** — and resolves all 37:

| `m_FileID` | Resolves to | `pathId` | Target `m_Name` | `byteSize` | Occurrences |
|---|---|---|---|---|---|
| 5 | `sharedassets0.assets` | 1608 | `RnD_ap_cylinderRoom_01` | 25,756 | **15** |
| 5 | `sharedassets0.assets` | 1273 | `Mesh1` | 2,056 | 4 |
| 5 | `sharedassets0.assets` | 1317 | `obj_tank_002` | 133,844 | 4 |
| 5 | `sharedassets0.assets` | 1377 | `obj_base` | 1,420 | 4 |
| 3 | `Library/unity default resources` | 10207 | `Sphere` | 33,848 | 3 |
| 5 | `sharedassets0.assets` | 1422 | `obj_base` | 1,420 | 3 |
| 5 | `sharedassets0.assets` | 1442 | `obj_tower` | 165,380 | 3 |
| 3 | `Library/unity default resources` | 10210 | `Quad` | 600 | 1 |

All 8 targets are `classId == 43` (`Mesh`), 8 of 8. Distinct external `Mesh` bytes: **364,324** (329,876 from
`sharedassets0.assets`, 34,448 from the builtin library).

**`17` §6's `[P]` is refuted for 33 of 37 and confirmed for 4 of 37**, and the correction is recorded in place
in that document. Only `m_FileID == 3` is the engine builtin library, contributing `Sphere` ×3 and `Quad` ×1.
`m_FileID == 5` is `sharedassets0.assets` — an ordinary shipped scene-asset file — contributing 33 references
to six ordinary authored meshes, two of which (`obj_tower` at 165,380 bytes, `obj_tank_002` at 133,844 bytes)
are larger than anything a primitive could be, and the one reused 15 times is `RnD_ap_cylinderRoom_01` at
25,756 bytes: research-complex architecture, reused across that facility's three tier prefabs and others.

**The failure mode is worth naming, because it is a new variant of one `05` §6 already records.** §6 reasoned
from *reference concentration alone* — few distinct targets, one heavily reused — because neither the target's
size nor its name was reachable without this table. Concentration is equally consistent with shared
set-dressing geometry pulled from a common scene file, and that is what it is. `05` §6's rule is "reference
counts do not predict file counts"; the variant here is **reference concentration does not predict object size
or kind**. The correct move, unavailable at the time and available now, is to resolve the reference before
characterising it.

### 7.17.7 What this does and does not unblock

- **`17` §10 item 3 is closed.** The 37 references are named, sized and classed. Rendering the higher-tier
  building prefabs completely now needs only `Mesh` decode, with one loader consequence stated plainly: the
  facility scene's geometry is **not** confined to `sharedassets9.assets`. A loader must resolve into
  `sharedassets0.assets` and into `<data>/Resources/unity default resources` as well.
- **§8 item 7 (`Shader`'s layout) is narrowed, not closed.** §7.11 noted that `shadertally` mostly returns
  `<external>` because most materials reference a shader in another file. Those references resolve now:
  **128 distinct external `Material.m_Shader` references across the corpus, 128 of 128 landing on
  `classId == 48`**, in `resources.assets` (51), `sharedassets0.assets` (40), `Resources/unity_builtin_extra`
  (28), `globalgamemanagers.assets` (6) and `Library/unity default resources` (3). The remaining blocker is
  purely `Shader`'s own on-disk layout, not reference resolution — the literal shader name is still not
  readable, and none is claimed here.
- **Not unblocked:** anything requiring `Renderer`'s own layout (§7.17.5's caveat), and the `refType` entry
  layout, which this corpus never exercises.

---

## 7.18 `Material.m_SavedProperties`: the rest of a material **[C for the layout and for the property maps; [P] as marked for two fields the corpus cannot vary]**

This closes part (a) and part (c) of §8 item 19. §7.11 decodes `Material` as far as `m_Name` and
`PPtr<Shader>` and then says the remaining region is "not decoded here"; that sentence is corrected in place
at §7.11 and the region is specified below.

**Provenance, stated exactly as this task requires.** `Material` is a **Unity engine** class, not a
game-authored one, so the *field order* below started as the public Unity 2019.4 layout recorded in
machine-generated type-tree dumps (AssetRipper's `TypeTreeDumps` archive) — factual data about Unity's own
format, the same provenance category §7.3 uses for `Texture2D`, §7.5 for `GameObject`, §7.9 for `Transform`
and `16` §3.1 for `Keyframe`, and treated the same way: a `[P]` starting hypothesis with no standing until
validated against this corpus's own bytes. **No AssetRipper source code was read** (it is GPL-3.0 and the
product repository is Apache-2.0); a machine-generated struct dump is data, not code. What the corpus
confirmed and what it could not confirm are separated explicitly in §7.18.4 — including the two fields where
this document declines to promote the hypothesis, because this corpus cannot falsify them.

### 7.18.1 Layout **[C]**

```
        (m_Name and m_Shader already consumed, §7.11)
string   m_ShaderKeywords            -- aligned string (§2); a single space-separated string, not a vector
uint32   m_LightmapFlags
bool     m_EnableInstancingVariants
bool     m_DoubleSidedGI                                                   -- [P], see §7.18.4
         align to 4
int32    m_CustomRenderQueue
int32    m_StringTagMap.size
m_StringTagMap.size x:
  string   first                     -- aligned string
  string   second                    -- aligned string
int32    m_DisabledShaderPasses.size
m_DisabledShaderPasses.size x:
  string                             -- aligned string
                                     -- m_SavedProperties (UnityPropertySheet) begins here:
int32    m_TexEnvs.size
m_TexEnvs.size x:
  string   first                     -- the shader property name, aligned string
  UnityTexEnv second:
    PPtr<Texture> m_Texture          -- 12 bytes, §7.5's shape; resolves through §7.17 when m_FileID != 0
    float m_Scale.x, m_Scale.y
    float m_Offset.x, m_Offset.y
int32    m_Floats.size
m_Floats.size x:
  string   first                     -- property name, aligned string
  float    second
int32    m_Colors.size
m_Colors.size x:
  string   first                     -- property name, aligned string
  float    second.r, second.g, second.b, second.a
```

There is **no `m_Ints` map** in this version's `UnityPropertySheet`, and no field between `m_Colors` and the
end of the object: the parse above lands on the object's last byte with nothing left over, on every instance
(§7.18.3, oracle 4).

### 7.18.2 What the property maps actually contain **[C]**

Corpus-wide over all **1,149** `Material` objects in the 39-file corpus: **3,371** `m_TexEnvs` entries across
**76** distinct property names, **18,344** `m_Floats` entries across **365** names, and **4,933** `m_Colors`
entries across **99** names. The names are ordinary shader-property identifiers, and the leading-underscore
convention holds without exception — **0 of 26,648** decoded property names contain a non-ASCII byte.

The `m_TexEnvs` names, by recurrence (occurrences, and how many of the 39 files they occur in):

| Property name (data literal) | Occurrences | Files |
|---|---|---|
| `_MainTex` | **807** | 16 |
| `_BumpMap` | 234 | 8 |
| `_BlendMaskTexture`, `_FarGrassTexture`, `_NearGrassTexture`, `_TarmacTexture` | 240 each | 1 |
| `_FarGrassNormal`, `_MidGrassNormal`, `_MidGrassTexture`, `_NearGrassNormal`, `_TarmacNormal` | 104 each | 1 |
| `_steepTex` / `_highTex` / `_lowTex` / `_midTex` | 51 / 46 / 40 / 37 | 2 each |
| `_DetailNormalMap`, `_EmissionMap` | 34 each | 5 |

`_MainTex` recurring **807** times in **16 unrelated files** at the same relative position is oracle 2 (§7.18.3);
§7.11 had already seen the literal `_MainTex` sitting in shader property data without being able to say where
it came from, and this is where it comes from. The most-recurring `m_Floats` names are `_Opacity` (633, in 14
files), `_UnderwaterFogFactor` (626, 14), `_RimFalloff` (604, 14), `_Cutoff` (534, 12) and `_Shininess`
(274, 14); the most-recurring `m_Colors` names are `_Color` (**1,100**, in 16 files), `_RimColor` (616, 14),
`_SpecColor` (523, 14), `_TemperatureColor` (270, 13) and `_BurnColor` (269, 13).

The `UnityTexEnv` scale/offset pair is overwhelmingly the identity: **3,047 of 3,371** entries are
`scale (1,1)`, `offset (0,0)`, over **69** distinct pairs in total, the next most common being `(10,10)/(0,0)`
(54) and `(2,2)/(0,0)` (25). A loader must still read them — the tiling values on the space-centre ground
materials are exactly the non-identity cases — but the distribution is itself evidence the four floats are
being read in the right place and in the right order, since a misaligned read of float-dense data does not
produce a single value on 90 % of instances (`05` §3).

Distributions of the scalar fields, all 1,149 materials:

| Field | Distribution |
|---|---|
| `m_LightmapFlags` | 6 distinct: `4` ×602, `5` ×521, `1` ×14, `2` ×8, `0` ×3, `6` ×1 |
| `m_CustomRenderQueue` | 11 distinct: `-1` ×990 (the "inherit from shader" sentinel), then `2000` ×102, `3000` ×37, `3002` ×11, `2450` ×3, and six singletons |
| `m_EnableInstancingVariants` | `false` ×790, `true` ×359 |
| `m_DoubleSidedGI` | `false` ×1,149 — **invariant**, see §7.18.4 |
| `m_StringTagMap` keys | 1 distinct key, `RenderType`, on 11 of 1,149 materials |
| `m_TexEnvs` entries per material | `1` ×576, `2` ×165, `4` ×152, `9` ×149, `5` ×37, `7` ×32, `3` ×27, `0` ×8, `10` ×2, `6` ×1 |

`m_CustomRenderQueue` landing on `-1` for 990 of 1,149 and otherwise on the round numbers `2000`/`3000`
(Unity's own public `Geometry`/`Transparent` queue bases) is corroboration independent of byte consumption:
an offset error would produce arbitrary integers here, not a sentinel plus a small set of documented
constants.

### 7.18.3 The four oracles **[C]**

**Oracle 1 — class agreement on every `m_TexEnvs` `PPtr`.** This is the same test §7.17.2 used to settle
1-based indexing, and it is the strong one: nothing in the property map records what class the target ought
to be, so a misaligned read produces references that do not land on a texture at all.

Of **3,371** `m_TexEnvs` entries: **693** are the null reference, **2,544** are internal (`m_FileID == 0`),
**134** are external and resolve through §7.17's table. **0 of 2,678** non-null references fail to resolve —
no dangling `pathId`, no out-of-range external index.

**2,668 of 2,678** resolve to `classId 28` (`Texture2D`). **The 10 that do not are not failures, and finding
that out is the point of reporting them individually rather than as a residual.** The field is declared
`PPtr<Texture>`, and `Texture` has several concrete subclasses:

| Target `classId` | Count | Property name and owner (data literals) |
|---|---|---|
| `187` (`Texture2DArray`) | 8 | `_AtlasTex` and `_NormalTex` on `KerbinLocalSpaceUltraQuality - 1 Blend` … `- 4 Blend`, `sharedassets9.assets` |
| `89` (`Cubemap`) | 1 | `_ReflectionTex` on `PoolWater`, `sharedassets9.assets` |
| `84` (`RenderTexture`) | 1 | `_MainTex` on `kerbalAvatars`, `sharedassets0.assets` |

Every one of the ten pairs a property name with exactly the texture class that name implies — a reflection
sampler holding a cubemap, an atlas sampler holding a texture array, an avatar thumbnail holding a render
target. That is a far stronger result than a clean 2,678-of-2,678 to a single class would have been, because
it is a *semantic* agreement the layout could not have produced by luck. **So the oracle's real score is
2,678 of 2,678 landing on a `Texture`-family class**, of which 2,668 are `Texture2D`. Consumers that assume
`Texture2D` must handle the other three classes or skip them deliberately; a loader that hard-casts will
break on the home body's four `Blend` materials, which §7.13.3 already identified as the ones bound to the
8192×4096 index-and-blend map.

The class-ID-to-name mapping for `187`/`89`/`84` is Unity's own public class-ID list, `[P]` in exactly the
sense §4 marks that table — the *structural* finding (ten references land on three classes that are not 28,
and each is confined to one property name) is `[C]` and independent of what those classes are called.

**Oracle 2 — property names must be real and must recur.** §7.18.2's table: `_MainTex` ×807 across 16 files,
`_Color` ×1,100 across 16 files, `_BumpMap` ×234 across 8 files, all at the same relative position inside the
maps, with 0 of 26,648 names containing a non-ASCII byte. A single instance proves nothing (`05` §6); these
are corpus-wide recurrences across unrelated containers.

**Oracle 3 — the resolved textures must parse.** Feeding every distinct resolved `Texture2D` back through
§7.3's layout: **900 of 900** parse without a structural error, and **0 of 900** carry an `m_TextureFormat`
outside Unity's own enum. (Restricted to the facility cohort of §7.18.5: **178 of 178**, 0 outside the enum.)

**Oracle 4 — exact byte consumption, as a histogram and not a tolerance.** Following `20` §2's treatment:
for every `Material`, `diff = objEnd − parseEnd` where `objEnd` is the object table's own
`byteOffset + byteSize` (§5).

| `diff` | Count |
|---|---|
| **0** | **1,149** |

One bucket. **1,149 of 1,149** materials consume their span exactly, with no slop bucket at all — not merely
inside §5's ≤7-byte inter-object padding tolerance, which is not used here. Zero parse errors of any kind.

### 7.18.4 The `20` §8 hazard, checked for deliberately rather than assumed away

`20-unity-mesh-format.md` §8 is the cautionary precedent for this exact shape of work: a `m_CompressedMesh`
layout that was **wrong by 20 bytes** consumed bytes exactly on 2,155 of 2,156 objects, because the region it
got wrong was all zeros on every instance and therefore invisible to inspection *and* to the consumption
oracle. `Material` has the same hazard shape — several of its sub-blocks are empty on almost every material —
so the empty-block census was run explicitly:

| Sub-block | Empty on | Exercised on |
|---|---|---|
| `m_ShaderKeywords` | 1,026 of 1,149 | **123** |
| `m_StringTagMap` | 1,138 of 1,149 | **11** |
| `m_DisabledShaderPasses` | 1,148 of 1,149 | **1** (in `resources.assets`) |
| `m_TexEnvs` | 8 of 1,149 | **1,141** |
| `m_Floats` | 195 of 1,149 | **954** |
| `m_Colors` | 1 of 1,149 | **1,148** |

**No sub-block is empty on every instance.** That is the material difference from `20` §8's situation: every
variable-length block in §7.18.1 is populated somewhere in the corpus, so each one's *position* is pinned by
at least one instance where getting it wrong would have derailed every subsequent read. The thinnest of them
is `m_DisabledShaderPasses`, exercised on exactly **1 of 1,149** — that single material is what separates
"this field exists here" from "this `int32` is a coincidental zero", and the claim would be `[H]` without it.

**Two fields this corpus genuinely cannot confirm, stated rather than glossed:**

1. **`m_DoubleSidedGI` is `false` on 1,149 of 1,149.** It sits in a run of `bool`s followed by `align to 4`:
   after `m_LightmapFlags`, any of one, two, three or four `bool`s consumes the same four bytes once the
   alignment is applied. The consumption oracle therefore **cannot** distinguish them, and only
   `m_EnableInstancingVariants` varies (359 `true`) and so is pinned by its own values. `m_DoubleSidedGI` is
   `[P]`: its presence and position are consistent with every byte in this corpus and with the public layout,
   and nothing here falsifies a reading with a different bool count in that slot, because the padding absorbs
   it. This is the same trap `20` §8 describes, caught here before publication rather than after. What would
   settle it: a corpus containing a material with double-sided global illumination enabled — this one does not
   have one. It does not affect a loader, since the four bytes are consumed either way and the value is
   constant.
2. **`m_StringTagMap`'s only key is `RenderType`, on 11 of 1,149.** The map's *layout* is exercised (11
   instances, each a real key/value string pair), but its key space is not, so nothing is claimed about what
   other tags a material may carry — `05` §6's "a constant is not a mask" applies to the value set, not to the
   structure.

Everything else in §7.18.1 is `[C]`: exercised, varying, and pinned by at least one of the four oracles.

### 7.18.5 Where the facility materials' textures physically live **[C for the census; [P] for the cohort boundary]**

This is part (c) of §8 item 19. §7.3/§7.4 already read all three storage mechanisms (inline pixel array,
`.resS` stream, `.resource` stream) and §7.17 resolves cross-file references, so this is a census, not new
format work — and `17` §6's correction is the precedent for measuring rather than assuming, since that
assumption turned out wrong for 33 of 37 objects.

**Corpus-wide first, so the facility numbers have a denominator.** All 1,149 materials, every `m_TexEnvs`
reference resolving to a `Texture2D`: **2,668** references onto **900** distinct texture objects.

| Storage mechanism | Distinct textures | Stored bytes | Resident bytes |
|---|---|---|---|
| `.resS` stream | **868 of 900** | 2,409,549,835 | 2,747,837,260 |
| inline pixel array | **17 of 900** | 128,625,416 | 128,625,416 |
| `.resource` stream | **0 of 900** | 0 | 0 |
| empty (`0×0`, no pixels at all) | 15 of 900 | 0 | 60 |
| **Total** | **900** | **2,538,175,251** (2,420.6 MiB) | **2,876,462,736** (2,743.2 MiB) |

**`.resource` streaming is never used by a material-referenced texture**, corpus-wide — `0 of 900` — even
though the corpus contains `.resource` files and §7.4 validated reads from them. The 15 `0×0` entries are real
objects with no pixel data of their own.

Top containers holding those textures (distinct textures / stored bytes / reference occurrences):
`sharedassets9.assets` **507 / 1,304,888,040 / 2,080**; `sharedassets0.assets` **245 / 827,923,968 / 334**;
`sharedassets2.assets` 31 / 269,189,835 / 61; `resources.assets` 42 / 38,483,568 / 66; `sharedassets4.assets`
12 / 52,326,992 / 14; then eight more containers with 1–18 textures each.

**The facility cohort.** Defined as every `Material` reachable from the ground-facility tier prefabs in
`sharedassets9.assets` — roots matched by `17` §5.2's name pattern, descended through `Transform`
(§7.9), renderer components collected from each node's `m_Component` list (§7.5), and each renderer's own
bytes blind-scanned for a `PPtr` landing on a `classId 21` object. **The cohort boundary is `[P]`, not `[C]`,
and deliberately so:** the blind scan is §7.15.3's known-weak technique and is used here only to bound a
cohort, because `Renderer`'s `m_Materials` array is §8 item 19 part (b) and is not this section's to decode.
Everything measured *about* the cohort's materials is `[C]` — those are read with §7.18.1's validated layout.
Two honest notes on the boundary: the name pattern matches **34** `GameObject`s where `17` §5.2's
scene-root enumeration finds **33** tier prefabs (the extra is `CrawlerwayLevel3`, which the tier arrays do
not reach — `17` §5.1 records the `Crawlerway` sequence as `1, 2, 4`), and the walk reaches **615** renderer
components against `17` §6's 616 `MeshFilter`s. Both differences widen or narrow the cohort by well under one
percent and neither changes a storage conclusion below.

| Facility cohort | Value |
|---|---|
| `Material` objects in the cohort | **197** |
| `m_TexEnvs` references resolving to a `Texture2D` | **353** |
| Distinct `Texture2D` objects referenced | **178** |
| Of those, parsing under §7.3 / with a known `m_TextureFormat` | **178 of 178 / 178 of 178** |
| `.resS`-streamed | **178 of 178** |
| inline | **0 of 178** |
| `.resource`-streamed | **0 of 178** |

**Every facility texture is `.resS`-streamed. None is inline and none uses `.resource`** — so a loader for
plan 036 needs exactly one of §7.4's three paths, and needs it for all 178.

They live in **two** containers, which is the same loader-scope point `17` §6's correction made for geometry:

| Container | Distinct textures | Stored bytes | Resident bytes | Reference occurrences |
|---|---|---|---|---|
| `sharedassets9.assets` | **171** | 182,595,700 | 457,269,768 | 344 |
| `sharedassets0.assets` | **7** | 5,614,376 | 5,614,376 | 9 |

Formats and dimensions:

| `m_TextureFormat` | Count | Stored bytes | Resident bytes |
|---|---|---|---|
| `10` (`DXT1`) | 84 | 76,918,544 | 76,918,544 |
| `12` (`DXT5`) | 66 | 102,150,656 | 102,150,656 |
| `28` (`DXT1Crunched`) | **28** | 9,140,876 | **283,814,944** |

Dimensions, over the 178: `1024×1024` ×87, `4096×4096` ×25, `2048×2048` ×23, `512×512` ×21, `256×256` ×11,
`1024×512` ×7, and one each of `1024×128`, `512×1024`, `256×128`, `2048×1024`. Largest single texture:
5,592,432 bytes stored, `2048×2048`, format `12`, in `sharedassets9.assets`.

**The total the consumer asked for, and the distinction that makes the number usable:**

- **Stored footprint: 188,210,076 bytes (179.5 MiB)** — the bytes actually occupying `.resS` on disk, i.e.
  the sum of `StreamingInfo.size` over the 178 distinct textures (§7.3's field, validated in §7.4).
- **Resident footprint: 462,884,144 bytes (441.4 MiB)** — the full mip chain at each texture's own block
  size once uploaded.

**Those two numbers differ by 2.5×, and the whole difference is the 28 crunched textures**, which expand from
9,140,876 stored bytes to 283,814,944 resident. Crunch is a lossless layer *on top of* `DXT1` (§7.4 excludes
crunched formats from its size-arithmetic check for exactly this reason: their stored size is not predictable
from dimensions), so a loader that budgets from `StreamingInfo.size` will under-budget facility textures by
275 MB. The non-crunched 150 textures have identical stored and resident sizes, which is itself a check on the
arithmetic: the mip-chain computation reproduces the stored total exactly for both non-crunched formats,
consistent with §7.4's per-object 2,045-of-2,045 result on the wider corpus.

No pixel data was extracted, written, or quoted anywhere in producing this section — the probe reports counts,
dimensions, formats and byte totals only (`CLAUDE.md` rule 6).

### 7.18.6 What this does and does not unblock

- **§8 item 19 part (a) is closed**, and §7.11's "not decoded here" is corrected in place.
- **§8 item 19 part (c) is closed**: all 178 facility textures are `.resS`-streamed, in two containers, at a
  441.4 MiB resident cost.
- **Not unblocked: part (b).** Which of a renderer's materials paints which submesh still requires
  `Renderer.m_Materials` as a decoded array. The cohort above was bounded by a blind scan precisely because
  that decode is not this section's, and its `[P]` label should be removed only by that work, not by this.
- **Not unblocked: `Shader`'s own layout** (§8 item 7) — and, as §8 item 19 already argues, it is not needed:
  every value a material carries is now addressable by property name, which is the key the product's material
  mapping uses.

---

## 7.19 `Renderer` / `MeshRenderer` field layout, `m_Materials` as a real array, and the material→submesh rule **[C]**

This closes §8 item 19 part (b) and lifts §7.17.5's scope caveat.

§7.12 found a `m_Materials`-looking `PPtr` at **offset 68** in a `MeshRenderer` by **blind offset scan**, on two
bodies, and §7.17.5 states plainly that this is not a validated layout and is excluded from §7.17.2's 13,919
`PPtr` denominator. That caveat was the right call and the reason this section exists: `17` §9 item 6 records a
`PPtr`-shaped hit at the same offset in two files resolving to two unrelated objects, and §7.15.3 measures the
false-positive floor that makes such a hit cheap. **The scan's offset turns out to be right and its reading
turns out to be incomplete** — 68 is `m_Materials[0]`, not a lone pointer; the array's `int32` length sits at
**64**, and **676 of 3,806** `MeshRenderer`s in this corpus carry more than one material, up to **27**. A loader
built on the scanned reading would silently drop every material but the first on one renderer in six.

**Provenance.** `Renderer` is a **Unity engine** class, so the field order below began as the public type-tree
shape for `2019.4.18f1` (AssetRipper's `TypeTreeDumps`, a machine-generated archive of Unity's own struct
layouts, exact version match) — the same starting-hypothesis category §7.3/§7.5/§7.9 and `16` §3.1 use, and
nothing more than a hypothesis until this corpus confirms it. AssetRipper's own *source code* was deliberately
not read (GPL-3.0 against the product repo's Apache-2.0). What the hypothesis got right and wrong is stated in
§7.19.5.

### 7.19.1 Layout **[C for the field positions and widths; [P]/[H] per field for the names, as marked]**

`MeshRenderer` is `classId 23`. Offsets are from the object's own start (`dataOffset + byteOffset`, §5); "align"
means advance to the next 4-byte boundary **relative to the object start**.

```
+0    PPtr<GameObject>  m_GameObject                       12 bytes, §7.5's shape          [C]
+12   byte  m_Enabled, m_CastShadows, m_ReceiveShadows, m_DynamicOccludee,                 [P]
      byte  m_MotionVectors, m_LightProbeUsage, m_ReflectionProbeUsage, m_RayTracingMode
      align to 4 -- a no-op at this stride
+20   uint32  m_RenderingLayerMask                                                         [H] for the name
+24   int32   m_RendererPriority                                                           [H] for the name
+28   uint16  m_LightmapIndex ; uint16 m_LightmapIndexDynamic                              [P]
+32   Vector4f m_LightmapTilingOffset                      16 bytes                        [P]
+48   Vector4f m_LightmapTilingOffsetDynamic               16 bytes                        [P]
+64   int32   m_Materials.size                                                             [C]
+68   m_Materials.size x PPtr<Material>                    12 bytes each                   [C]
      uint16  m_StaticBatchInfo.firstSubMesh                                               [C]
      uint16  m_StaticBatchInfo.subMeshCount                                               [C]
      PPtr<Transform>   m_StaticBatchRoot                  12 bytes                        [P]
      PPtr<Transform>   m_ProbeAnchor                      12 bytes                        [P]
      PPtr<GameObject>  m_LightProbeVolumeOverride         12 bytes                        [P]
      int32   m_SortingLayerID ; int16 m_SortingLayer ; int16 m_SortingOrder                [P]
      align to 4 -- a no-op
      PPtr<Transform>   m_AdditionalVertexStreams          12 bytes  -- classId 23 only     [P]
```

Total size is therefore **`128 + 12 × m_Materials.size`** bytes for a `MeshRenderer`, which is the arithmetic the
slop histogram in §7.19.4 tests.

**Why the `align` after the flag bytes does not matter, and why that is worth saying.** Whether this Unity build
serialises seven or eight bytes there, the align lands on +20 either way. So the offsets below it — including
the +64/+68 pair everything else rests on — are insensitive to that one genuinely uncertain detail. A layout
whose load-bearing offsets depend on an undecidable byte would not deserve `[C]`; this one does not.

**Per-field confidence is not uniform, deliberately.** Exact consumption (§7.19.4) fixes every field's *position
and width*; it says nothing about any field's *name or meaning*. Those are separated here:

| Field | What this corpus actually shows | Label |
|---|---|---|
| `m_Materials.size` / `m_Materials[]` | proved three ways, §7.19.2–§7.19.4 | **[C]** |
| `m_StaticBatchInfo` | content-proved on 51 of 3,806 renderers, §7.19.3 | **[C]** |
| `m_LightmapIndex` | `65535` on **3,750 of 3,806**, values 0–4 on the other 56 — a "no lightmap" sentinel plus real lightmap indices in the scenes that have them, exactly the distribution the name predicts | **[P]** |
| `m_RenderingLayerMask` | **`1` on 3,806 of 3,806** — invariant. `05` §6's "a constant is not a mask" applies with full force: nothing here tests what its bits select, and nothing may be claimed about them | **[H]** for the name |
| `m_RendererPriority`, `m_SortingLayerID`, `m_SortingLayer`, `m_SortingOrder`, `m_StaticBatchRoot`, `m_ProbeAnchor`, `m_LightProbeVolumeOverride`, `m_AdditionalVertexStreams` | **zero / null on 3,806 of 3,806**. Their *combined width* is fixed by exact landing; their *internal order* is not tested by a single byte in this corpus | **[P]** for order, and see §7.19.4's zero-region warning |
| the eight flag bytes | non-zero in **3,806 of 3,806** (never an all-zero region), so the region is exercised; but which byte is which is not separated by any measurement here | **[P]** |

### 7.19.2 Oracle one — every entry resolves to a `Material` **[C]**

Every `m_Materials` entry is resolved through §7.17's externals table where `m_FileID != 0`, 1-based per
§7.17.2, and its target's `classId` read from that file's own type table.

| Check, all 39 files | Result |
|---|---|
| `MeshRenderer` objects (`classId 23`) | **3,806** |
| `m_Materials` entries total | **5,490** |
| — null (`{0, 0}`) | 10 |
| — in-file (`m_FileID == 0`) | 4,517 |
| — cross-file (`m_FileID != 0`) | **963** |
| Non-null entries resolving to a real object in the named file | **5,480 of 5,480** |
| …of those, target `classId == 21` (`Material`) | **5,480 of 5,480** |

Zero exceptions. This is the same falsification test §7.17.2 used for its own 13,919 denominator, and it is sharp
for the same reason: nothing in the externals table records what class a reference *ought* to have, so 963
cross-file references landing on `Material` in the right file is not something a wrong offset produces. **These
5,480 references are now eligible to join §7.17.2's denominator**, which §7.17.5 excluded them from.

**`SkinnedMeshRenderer` (`classId 137`) shares this prefix exactly**, and is measured separately: **8,507**
objects, **8,507** `m_Materials` entries (every one of them carries exactly one material, `n = 1` on 8,507 of
8,507), 66 null, **7,374 cross-file**, and **8,441 of 8,441** non-null entries resolve to `classId 21`. Seven
thousand cross-file references landing on `Material` from a *different* class's objects is independent
corroboration that the shared `Renderer` prefix is read correctly, not a `MeshRenderer`-specific coincidence.
What §7.19 does **not** cover for `classId 137` is stated in §7.19.6.

### 7.19.3 Oracle two — array length against the sibling mesh's submesh count, and the index→submesh rule **[C]**

A renderer's `GameObject` also carries a `MeshFilter` (found through §7.5's `m_Component` list); that filter's
`m_Mesh` has its own submesh count, readable per `20` §3. The two quantities are stored in **three different
objects** and neither is computed from the other, so agreement between them is a real constraint.

The naive form of the check — array length equals the mesh's total submesh count — gives **3,284 of 3,341**, and
the 57 exceptions are not noise; they are the rule.

**`m_StaticBatchInfo` is the index→submesh rule.** When `subMeshCount != 0`, the renderer draws only the window
`[firstSubMesh, firstSubMesh + subMeshCount)` of a mesh shared with other renderers, and material index `i` maps
to submesh `firstSubMesh + i`. Two falsifiable predictions follow, and both hold without exception:

| Check | Result |
|---|---|
| Renderers with `m_StaticBatchInfo.subMeshCount != 0` | **51** |
| — `m_Materials.size == subMeshCount` | **51 of 51** |
| — `firstSubMesh + subMeshCount ≤ the mesh's own submesh count` | **51 of 51** |
| Renderers with `subMeshCount == 0` | 3,290 |
| — `m_Materials.size ==` the mesh's own total submesh count | **3,284 of 3,290** |

**The rule, stated for an implementer.** Material index `i` binds to submesh `m_StaticBatchInfo.firstSubMesh + i`
of the mesh named by the sibling `MeshFilter`'s `m_Mesh`. For an unbatched renderer `firstSubMesh` is 0 and this
degenerates to the identity mapping index `i` → submesh `i`, which is what `20` §10's consumer needs.

The 51 batched renderers are all in the four interior scenes `level12`, `level13`, `level15`, `level16` and
`level17`, and every one of them points at that scene's **`pathId 1`** — one combined mesh per scene (31, 43, 3,
39 and 3 submeshes respectively) with each node's renderer owning a contiguous slice of it. `level13`'s four
hangar-door nodes take 5 submeshes each at `firstSubMesh` 33, 21, 16 and 28; `level16`'s main-structure node
takes 13 starting at 12. Windows tile the mesh without any renderer's window running past its end. That is
structural evidence for the reading, not merely arithmetic that fits: a wrong pair of `uint16`s at this offset
would not produce 51 in-range, exactly-sized windows into five different meshes.

**The six residual exceptions, reported individually per `05` §5** — all unbatched, all carrying **more**
materials than the mesh has submeshes, none carrying fewer:

| File | renderer `pathId` | node | materials | mesh submeshes |
|---|---|---|---|---|
| `sharedassets9.assets` | 12542 | `building4` | 7 | 6 |
| `sharedassets9.assets` | 12594 | `building4` | 7 | 6 |
| `sharedassets9.assets` | 12640 | `building4` | 7 | 6 |
| `sharedassets9.assets` | 12965 | `RnD_ap_isle01_grp01` | 9 | 7 |
| `sharedassets9.assets` | 13672 | `RnD_ap_isle02_grp01` | 9 | 7 |
| `sharedassets9.assets` | 13362 | `AO_grp_4` | 2 | 1 |

These are **not** a decode failure. All of their materials resolve to real `Material` objects (they are inside
the 5,480 of 5,480 above) and all six objects consume their bytes exactly, so the array length is being read
correctly; the data genuinely stores more materials than there are submeshes to put them on. Three of the six
are the same node duplicated across three facility tier prefabs. **What the surplus materials do is a renderer
behaviour question, not a data question**, and this document does not answer it: `[H]`, settleable only by
behavioural observation (`11`), not by more bytes. What *is* safe for an implementer, and is all the consumer
needs: **submesh `j` takes material `firstSubMesh + j` where that index exists**, and the surplus entries beyond
the last submesh have no submesh to bind to. "Fewer materials than submeshes" does not occur anywhere in this
corpus outside the static-batch window rule — **0 of 3,341** — so the opposite failure mode (an unpainted
submesh) need not be handled.

**Cases the joint check cannot reach, all accounted for, none dropped:**

| Disposition | Count | Explanation |
|---|---|---|
| Owner has no `MeshFilter` sibling | **431** | 430 of them own a `classId 102` component instead (`TextMesh` by Unity's public Class ID Reference, `[P]` for the name) — a class that supplies its own geometry, so no `MeshFilter` is expected. All 430 are in `level4` and are credit-roll nodes (`"Beatriz Pineda"`, `"Names"`, `"Title (2)"`). The **1** remainder is `level4`'s `frame_lead`, a `Transform` + `MeshRenderer` node with neither a `MeshFilter` nor a `TextMesh` — it has nothing to draw. Recorded as observed, not explained further |
| `MeshFilter`'s `m_Mesh` is the null reference | **34** | the same null-`m_Mesh` construct `17` §6 already counts (1 of its 616) |
| Owner `GameObject` unresolvable | **0** | |
| **Total** | **3,341 + 431 + 34 = 3,806** | every `MeshRenderer` in the corpus accounted for |

### 7.19.4 Oracle three — exact byte consumption, and an explicit warning about the zero region **[C]**

| Check, all 39 files | Result |
|---|---|
| `MeshRenderer` objects parsing without a structural decode error | **3,806 of 3,806** |
| `objEnd − parseEnd` histogram | **a single bucket at 0, 3,806 of 3,806** — no tolerance |

Exact, not merely within §5's 7-byte inter-object padding tolerance — the same standard §7.5 reached for
`GameObject` and `20` §2 for `Mesh`. The test is sharp because the object ends immediately after a variable-length
array: a wrong `m_Materials.size` offset, or a wrong tail width, would have to land on a plausible count *and*
finish on the byte boundary, on every one of 3,806 objects with counts ranging from 1 to 27.

**The zero-region warning, stated explicitly because `20` §8 is the precedent for exactly this trap.** That
section records a layout that consumed bytes exactly on 2,155 of 2,156 objects while being wrong by 20 bytes,
undetectably, *because the region it got wrong was all zeros*. The same hazard exists here and is measured:

| Region | Non-zero on |
|---|---|
| the eight flag bytes at +12 | **3,806 of 3,806** |
| `m_LightmapTilingOffset` + `…Dynamic`, 32 bytes at +32 | **3,806 of 3,806** |
| the whole 60-byte tail after `m_Materials` | **51 of 3,806** |

The first two regions are exercised on every object, so a mis-sized field inside them would have shifted
`m_Materials` and destroyed §7.19.2's 5,480 of 5,480. The tail is the dangerous one, and the honest statement is:
**its first four bytes are content-proved** — those are `m_StaticBatchInfo`, non-zero on exactly the 51 batched
renderers and validated by §7.19.3's window checks — while **the remaining 56 bytes are zero on 3,806 of 3,806**.
What that proves: their combined width is 56 bytes, because exact landing at the object end would fail otherwise.
What it does **not** prove: the order of `m_StaticBatchRoot` / `m_ProbeAnchor` / `m_LightProbeVolumeOverride` /
the sorting fields / `m_AdditionalVertexStreams` within those 56 bytes. Permuting them would be undetectable
here, which is why they carry `[P]` in §7.19.1 and not `[C]`. A loader can safely skip 56 bytes; it may not
safely assume it knows which of those five fields is which.

### 7.19.5 Corpus validation, the facility cohort separately, and what the starting hypothesis got wrong

**The facility cohort** — the 33 tier prefabs `17` §5.2 closes on, walked the same way:

| Check, 33 tier prefabs in `sharedassets9.assets`, 1,556 descendant nodes | Result |
|---|---|
| `MeshRenderer` objects | **603** (reproducing `17` §8.3 exactly) |
| Parse lands exactly on the object's own end | **603 of 603**, single slop bucket at 0 |
| `m_Materials` entries | **1,283** (1,234 in-file, **49 cross-file**, 0 null) |
| Entries resolving to `classId 21` | **1,283 of 1,283** |
| Array length equals the sibling mesh's submesh count | **599 of 602** |
| Static-batched renderers in this cohort | **0** — the facility prefabs use no static batching |
| Exceptions | the 3 surplus-material rows from §7.19.3's table |
| Renderers whose mesh is the null reference | 1 — `17` §6's single null `m_Mesh` |

**The consumer's stated case closes exactly.** `20` §10 lists `VAB_lev1` at **27** submeshes and `VAB_lev3` at
**17**. Their renderers carry **27** and **17** materials respectively — the two largest material arrays in the
whole corpus, landing on the two meshes the consumer named, by a path that knows nothing about either name.

**What the starting hypothesis got right and wrong.** Right: the field order, every field width, and the position
of `m_Materials` at +64/+68 — which also independently re-derives §7.12's blind-scan offset of 68 from a validated
layout rather than from a scan, and is the agreement between two independent methods this section rests on.
Wrong, or rather *absent from it*: the type tree describes `m_StaticBatchInfo` as two `uint16`s and says nothing
about what they are for. **The index→submesh window rule in §7.19.3 is derived here, from this corpus**, by
noticing that the 51 renderers where the naive cardinality check fails are exactly the 51 where those two
`uint16`s are non-zero, and that they then tile a shared mesh without overlap. A reading taken from the type tree
alone would have recorded 51 unexplained cardinality anomalies and stopped.

The methodological point is the mirror image of §7.17.6's. There, reference *concentration* was over-read.
Here, a set of 51 apparent anomalies was the evidence for a rule, and the temptation `05` §4 warns against —
treating 3,284 of 3,341 as "right with exceptions" — would have lost it. **The residue was the finding.**

### 7.19.6 What this section does not cover

- ~~`SkinnedMeshRenderer` (`classId 137`), beyond the shared prefix.~~ **Closed — see §7.19.9.** The bone/
  blend-shape/bounds tail this bullet used to describe as undecoded is now specified: `m_Mesh` reaches a real
  `Mesh` on 8,507 of 8,507, and the whole object consumes its bytes exactly on 8,507 of 8,507.
- **The material→submesh rule for `classId 137`** still has nothing to test: `m_Mesh` is now reachable
  (§7.19.9), but `m_Materials.size` is 1 on 8,507 of 8,507, so no multi-submesh case exists in this corpus even
  though the mesh behind it is no longer hidden.
- **What a surplus material does**, §7.19.3's six rows: `[H]`, and a behavioural-observation question (`11`).
- **The internal order of the 56 all-zero tail bytes**, §7.19.4.
- **`m_RenderingLayerMask`'s bit meanings**, invariant at `1` across the corpus, per `05` §6.
- **Material *appearance*** — `m_SavedProperties`, §8 item 19 part (a). This section makes a renderer's materials
  reachable as a validated array; it does not make them readable.

### 7.19.7 Tooling

`assetprobe` modes `renderer`, `rendererksc`, `rendererhex` (`analysis-tools/assetprobe/Renderer.cs`):

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> renderer 23
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> renderer 137
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> rendererksc sharedassets9.assets
```

`renderer <classId>` runs all three oracles over the whole corpus and prints the slop histogram, the zero-region
census, the `m_Materials.size` histogram, the `m_StaticBatchInfo` distribution, and **every** cardinality
exception individually. `rendererksc` restricts the same analysis to the 33 tier prefabs and additionally prints
the `MeshFilter`/`MeshRenderer` accounting of §7.19.8 node by node. `rendererhex` dumps one renderer's raw bytes
with the parse overlaid, for inspecting a disagreement.

### 7.19.8 The 616 / 603 accounting, closed **[C]**

`17` §8.3 counts **616** `MeshFilter` and **603** `MeshRenderer` components across the 33 tier prefabs. Thirteen
nodes therefore have one and not the other, and `05`'s rule is to account for the residue rather than drop it.

| Check, 33 tier prefabs, 1,556 descendant nodes | Result |
|---|---|
| `MeshFilter` (`classId 33`) | **616** |
| `MeshRenderer` (`classId 23`) | **603** |
| Nodes carrying **both** | **603** |
| Nodes with a `MeshFilter` and **no** `MeshRenderer` | **13** |
| Nodes with a `MeshRenderer` and **no** `MeshFilter` | **0** |
| `616 − 603 = 13`, and `13 − 0 = 13` | consistent |

**All 13 individually, and the explanation is mundane.** Every one is a geometry node that exists to be collided
with or driven by script, never drawn — it carries a collider or an effect component in place of a renderer:

| Node name | `GameObject` `pathId` | Layer | Components besides `Transform` + `MeshFilter` |
|---|---|---|---|
| `collider` | 4843 | 15 | `MeshCollider` |
| `LP_main` | 6129 | 15 | `MeshCollider`, `MonoBehaviour` |
| `model_control_exterior_ground_collider_v44` | 2628 | 15 | `MeshCollider` |
| `model_crew_exterior_ground_collider_v44` | 2718 | 15 | `MeshCollider` |
| `model_launchpad_ground_collider_v46` | 5994 | 15 | `MeshCollider` |
| `model_sph_exterior_ground_collider_v46` | 2682 | 15 | `MeshCollider` |
| `model_tracking_exterior_ground_collider_v44` | 3343 | 15 | `MeshCollider` |
| `model_vab_exterior_crawlerway_collider_v46` | 2611 | 15 | `MeshCollider` |
| `model_vab_exterior_ground_collider_v44` | 5745 | 15 | `MeshCollider` |
| `OxygenTank` | 3926 | 15 | `CapsuleCollider` |
| `OxygenTank` | 5453 | 15 | `CapsuleCollider` |
| `OxygenTank` | 6080 | 15 | `CapsuleCollider`, `MonoBehaviour` ×2 |
| `PadFXReceiver` | 6082 | 30 | `MonoBehaviour` ×2, `BoxCollider` |

Eight of the thirteen carry a `MeshCollider` and nothing else, and seven of those say so in their own name
(`*_collider_v4N`); the eighth is a bare `collider`. A ninth, `LP_main`, carries a `MeshCollider` plus one
script. Three are `OxygenTank`, the same prop in three tier prefabs, with a primitive
`CapsuleCollider` standing in for its silhouette. The last, `PadFXReceiver`, sits alone on layer 30 (every other
one is on layer 15) with a `BoxCollider` and two scripts: a trigger volume for launch effects. All 13 are
`m_IsActive == true`, so "disabled node" is *not* the explanation — the explanation is that a mesh in this
corpus can be present for physics without being present for rendering.

**Consequence for a loader, which is the practical half:** iterate renderers, not mesh filters. A loader that
walks `MeshFilter`s and draws each one draws 13 collision proxies as visible geometry — including the large
ground slabs under the buildings. `17` §6's 616-mesh accounting is the *geometry* inventory; **603** is the
*drawable* inventory, and §7.19.3's rule binds materials only to the latter.

### 7.19.9 `SkinnedMeshRenderer`'s own tail: `m_Mesh`, bones, blend shapes, bounds **[C]**

§7.19.6 left `classId 137` decoded only through `m_Materials`, with the remainder described as an undecoded
"bone/blend-shape/bounds tail" of measured but unexplained length — 80 to 524 bytes across 15 slop buckets.
This closes it. Consumer: `036c-facility-catalogue.md`, which counts the 12 facility `SkinnedMeshRenderer`s as
a named gap ("an extractor that reads only `MeshFilter` silently ships buildings with pieces missing and no
diagnostic").

**Layout, from the shared-prefix end (`ParseEnd` of §7.19.1's `Renderer` parse) to the object's own end:**

```
int32   m_Quality
bool    m_UpdateWhenOffscreen
bool    m_SkinnedMotionVectors
        align to 4
PPtr<Mesh>              m_Mesh                                   12
vector<PPtr<Transform>> m_Bones            4 + n × 12
vector<float>           m_BlendShapeWeights 4 + n × 4
PPtr<Transform>         m_RootBone                                12
AABB m_AABB { Vector3f m_Center; Vector3f m_Extent; }             24
bool    m_DirtyAABB
        align to 4
```

Provenance is the same category as `Renderer.cs` and `Transform.cs`: the public Unity engine type tree
(AssetRipper/TypeTreeDumps, exact version match), not decompiled game code, treated as a starting hypothesis
until the corpus confirms it.

**The hand check that made this worth testing, before writing a parser for it.** §7.19.6's own 15 slop values
— 80, 92, 116, 200, 212, 224, 236, 248, 284, 296, 332, 344, 356, 488, 524 — are *all* congruent to 68 modulo
12. The layout above totals exactly 68 bytes when `m_Bones` and `m_BlendShapeWeights` are both empty
(4+1+1+2 pad+12+4+4+12+24+1+3 pad = 68), so "68 plus some number of extra 12-byte bone entries, zero
blend shapes" already explains every one of the 15 distinct totals with bone counts 1, 2, 4, 11, 12, 13, 14,
15, 18, 19, 22, 23, 24, 35, 38 — no free parameter, no case left over. That is what made the layout worth
implementing rather than one of several equally-plausible guesses.

**Corpus result, all 39 files, 8,507 `SkinnedMeshRenderer` objects:**

| Check | Result |
|---|---|
| Shared `Renderer` prefix parses (§7.19.1) | 8,507 of 8,507 |
| This tail parses structurally | 8,507 of 8,507 |
| Exact byte consumption, `objEnd − parseEnd` | **a single bucket at 0, 8,507 of 8,507** |
| `m_Mesh` resolves to a real object | 8,507 of 8,507 |
| — target `classId == 43` (`Mesh`) | **8,507 of 8,507** |
| `m_Bones` entries (28,861 total) resolve to a real object | 28,861 of 28,861 |
| — target `classId == 4` or `224` (`Transform`) | **28,861 of 28,861** |
| `m_RootBone` resolves to a real object | 8,507 of 8,507 (never null) |
| — target `classId == 4` or `224` (`Transform`) | **8,507 of 8,507** |
| `m_BlendShapeWeights` entries, corpus-wide | **0** — the field exists but is never populated here |
| `m_AABB.m_Center`/`m_Extent`, all finite | 8,507 of 8,507 |
| `m_AABB.m_Extent`, all components ≥ 0 | 8,507 of 8,507 |
| `m_DirtyAABB` true | **0 of 8,507** — always clean |

Zero exceptions on every check. The exact-consumption result is the strong one, for the reason §7.19.4 already
established for `MeshRenderer`: a wrong bone-array offset would have to land on a plausible count **and**
finish on the object's own byte boundary, across 8,507 objects whose bone counts range from 1 to 38 — and it
does, on all of them. `m_Mesh` and every `m_Bones`/`m_RootBone` entry landing on the *correct class* the same
number of times independently corroborates the field positions; a misaligned read produces references that do
not resolve to the classes this layout predicts, exactly as §7.17.2 and §7.19.2 used the same argument for
their own denominators.

**The facility cohort, specifically — `17` §8.3's 12 `SkinnedMeshRenderer`s:**

| Node | Bones | Mesh |
|---|---|---|
| 8 nodes | 15 | `Flag` |
| 3 nodes | 2 | `Rope` |
| (one further `Rope` node, 12th of 12) | 2 | `Rope` |

All 12 reproduce §7.19.5's own cohort-restriction technique, all 12 parse at zero slop, all 12 `m_Mesh`
references resolve to `Mesh`, and all 128 `m_Bones` entries plus 12 `m_RootBone` references resolve to
`Transform`. **This closes the gap 036c named**: a facility extractor can now reach these 12 meshes'
geometry through `m_Mesh` exactly as it reaches every `MeshFilter`-based mesh, and can build a bind-pose
skeleton from `m_Bones` + `m_RootBone` — which is as far as decision 8 (`036-facility-geometry.md`) commits
to for skinned content in this feature; posing from bind pose to an animated pose is unaffected by this
result, because it is a question about `Animator`/`Animation` state, not about locating the mesh.

**What this still does not cover, and why it does not need to.** `m_BlendShapeWeights`'s *element* layout —
whether it would be indices, deltas, or something else if populated — is untested, because it is empty
corpus-wide; nothing here can distinguish an empty `vector<float>` from an empty `vector<anything-4-bytes>`.
Since the count is 0 on 8,507 of 8,507, a loader needs only the count field to know there is nothing to read,
which is exactly what decision 8 requires and no more. `m_DirtyAABB`'s only observed value is `false`, so its
meaning as a "recompute me" flag is `[P]`, not `[C]` — a single constant is not a test of what a bit means
(`05` §6), consistent with `m_RenderingLayerMask`'s `[H]` treatment in §7.19.1.

**Tooling.** `assetprobe` modes `skinnedtail`, `skinnedtailksc`, `skinnedtailhex`
(`analysis-tools/assetprobe/SkinnedMeshRenderer.cs`):

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> skinnedtail
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> skinnedtailksc sharedassets9.assets
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> skinnedtailhex sharedassets9.assets 17846
```

`skinnedtail` runs the whole-corpus checks above. `skinnedtailksc` restricts them to the 33 tier prefabs'
descendant cohort (the same scene-root walk `rendererksc` uses) and lists each of the 12 skinned nodes with
its bone count and resolved mesh name. `skinnedtailhex` dumps one object's raw bytes with both the shared
`Renderer` prefix and this tail's parse overlaid, for inspecting a disagreement by hand.

---

## 7.20 `AudioClip` field layout and its streamed-resource pointer **[C for the field positions, widths and the pointer; [P] as marked for three invariant flag bytes]**

`AudioClip` is `classId 83`. This section establishes the object's own layout and the pointer it carries into
the `.resource` blobs; **the container those bytes land in — FMOD's FSB5 bank — is specified in `08` §2.2**,
and the two were derived together because each is the other's oracle. Nothing here decodes audio.

This is §7.3/§7.4's pattern in a new setting: a fixed field block, then a streamed-resource pointer
(`source`, `offset`, `size`) into a sibling payload file, validated by resolving the pointer and checking what
it lands on. **The one thing that does not carry over is the width.** `Texture2D`'s `StreamingInfo` at this
Unity version stores `offset` and `size` as `uint32` (§7.3, and the comment there is explicit about it);
`AudioClip`'s `StreamedResource` stores both as **`uint64`**. Assuming the texture widths here shifts
`m_CompressionFormat` by eight bytes and leaves a slop of 8 on every object.

**Provenance.** Same category as §7.3/§7.19: the field *order* began as the public, independently-produced
description of Unity's own engine class (AssetStudio, MIT) and FMOD's published codec enum — third-party
descriptions of third-party formats, not the original game's code. Every number below is this corpus's.

### 7.20.1 Layout **[C]**

Offsets are from the end of `m_Name`; "align" means advance to the next 4-byte boundary relative to the
object's own start (`dataOffset + byteOffset`, §5).

```
     string   m_Name                 -- aligned string (§2); NamedObject's first field (§7)
+0   int32    m_LoadType             -- 0 / 1 / 2 observed
+4   int32    m_Channels
+8   int32    m_Frequency
+12  int32    m_BitsPerSample
+16  float32  m_Length               -- seconds
+20  byte     m_IsTrackerFormat      -- [P], see §7.20.5
     align                           -- 3 bytes
+24  int32    m_SubsoundIndex        -- [P], see §7.20.5
+28  byte     m_PreloadAudioData
+29  byte     m_LoadInBackground     -- [P], see §7.20.5
+30  byte     m_Legacy3D
     align                           -- 1 byte
         StreamedResource m_Resource:
+32    string   m_Source             -- aligned string; the `.resource` blob's file name
       uint64   m_Offset             -- NOT uint32; contrast §7.3
       uint64   m_Size
     int32    m_CompressionFormat    -- 0 or 1; see §7.20.4
```

### 7.20.2 Oracle three — exact byte consumption **[C]**

| Check, all 39 files | Result |
|---|---|
| `AudioClip` objects found | **187** |
| Parsing without a structural decode error | **187 of 187** |
| `objEnd − parseEnd` slop histogram | **a single bucket at 0, 187 of 187** — no tolerance |

The same standard §7.19.4 and `20` §2 hold to. The test is sharp because the object ends immediately after a
variable-length string followed by 20 fixed bytes: a wrong width anywhere before `m_Source` would decode its
length prefix as something implausible, and a wrong width after it would miss the end by that amount on every
object at once.

### 7.20.3 Oracle two — the resource pointer lands exactly on a bank **[C]**

§7.4's check, in a new setting. Resolve `m_Source` against the directory the `.assets` file lives in, then
require that `m_Offset` land on an `FSB5` signature and that `m_Offset + m_Size` lie inside the blob.

| Check | Result |
|---|---|
| Clips with a non-empty `m_Source` | **187 of 187** — every clip is streamed; none is inline |
| Referenced blob exists at the resolved path | **187 of 187** |
| `offset + size` within the blob's on-disk length | **187 of 187** |
| `offset` lands **exactly** on the four ASCII bytes `FSB5` | **187 of 187** |

The last row is the one that matters. A magic that four arbitrary bytes satisfy with probability 2^-32 landing
on all 187 pointers is not a plausibility check, it is the `05`-style oracle this section rests on, and it
also rules out any off-by-one or wrong-width reading of the `uint64` pair: an eight-byte shift would have
produced a wildly out-of-range offset, and a four-byte shift a misaligned one.

`m_Source` is never a `.resS` file and never empty — audio and textures use disjoint payload containers in
this corpus (**187 of 187** `.resource`, against §7.18.5's **178 of 178** `.resS` for the facility textures).

### 7.20.4 Oracle one — two unrelated files describing the same clip, and they agree **[C]**

This is the strongest result in the section, because the two descriptions are written in different files, in
different formats, by different tools, and no single-parse error can make them agree. The `SerializedFile`
stores the clip's channels, frequency and duration; the FSB5 sample header (`08` §2.2.2) stores channel count,
a frequency index and a sample count, independently.

| Check, all 187 clips | Result |
|---|---|
| `m_Frequency` == the bank sample's frequency | **187 of 187** |
| `m_Channels` == the bank sample's channel count | **187 of 187** |
| `m_Length` == bank `numSamples / frequency` | **187 of 187**, max abs. difference **1.02 × 10⁻⁵ s** |
| `m_CompressionFormat` consistent with the bank's codec `mode` | **187 of 187** |

The duration row is worth reading twice: `m_Length` is a `float32` in one file and is *not stored at all* in
the other — it is reconstructed from a 30-bit sample count and a 4-bit frequency index packed into a 64-bit
bitfield in a different file — and the two match to within `float32` resolution on every clip. That
simultaneously confirms this section's field offsets and `08` §2.2.2's bit positions.

The last row fixes the enum: **`m_CompressionFormat = 0` ⇔ FSB5 `mode 2` (PCM16)** on 114, and
**`m_CompressionFormat = 1` ⇔ `mode 15` (Vorbis)** on 73, with no cross-pairing. `[C]` for these two values;
Unity's `AudioCompressionFormat` enum has more members and this corpus exercises only these two, so a loader
must not assume the mapping is exhaustive.

### 7.20.5 The `20` §8 hazard, measured rather than assumed away

`20` §8 records a layout that consumed bytes exactly on 2,155 of 2,156 objects and was still wrong by 20
bytes, because the region it got wrong was all zeros. §7.19.4 checks for that shape deliberately and so does
this section. The 12 bytes from `m_IsTrackerFormat` to the alignment before `m_Resource` are the candidate:

| Byte, relative to `m_IsTrackerFormat` | Non-zero on |
|---|---|
| +0 (`m_IsTrackerFormat`), +1…+3 (pad) | **0 of 187** |
| +4…+7 (`m_SubsoundIndex`) | **0 of 187** |
| +8 (`m_PreloadAudioData`) | **187 of 187** |
| +9 (`m_LoadInBackground`) | **0 of 187** |
| +10 (`m_Legacy3D`) | **121 of 187** |
| +11 (pad) | **0 of 187** |

**What this proves:** the run is exactly 12 bytes wide, because §7.20.2's single slop bucket at 0 would fail
otherwise, and two byte positions inside it carry content that varies or is set.

**What it does not prove**, stated plainly rather than glossed: ten of the twelve bytes are zero on every
object in the corpus. Any permutation of `m_IsTrackerFormat`, `m_SubsoundIndex` and `m_LoadInBackground`
among the zero positions is undetectable here, and so is a different split of those ten bytes into fields.
Hence `[P]` on those three names in §7.20.1 while the widths and the total stay `[C]`. `m_PreloadAudioData`
and `m_Legacy3D` are content-proved. A loader may safely skip the run as 12 bytes; it may not safely assert
which zero byte is which. Settling it needs an object where one of them is set — this corpus has none — or a
behavioural observation (`11`).

The two further invariants, `m_BitsPerSample = 16` on **187 of 187** and `m_IsTrackerFormat = false` on
**187 of 187**, are recorded as measurements, not promoted, per `05` §6.

### 7.20.6 Field distributions **[C]**

| Field | Distribution, 187 clips |
|---|---|
| `m_LoadType` | `1` ×151, `2` ×30, `0` ×6 |
| `m_Channels` | `2` ×149, `1` ×38 |
| `m_Frequency` | `44100` ×101, `48000` ×70, `11000` ×13, `11025` ×2, `22050` ×1 |
| `m_BitsPerSample` | `16` ×187 |
| `m_CompressionFormat` | `0` ×114, `1` ×73 |
| `m_Legacy3D` | `true` ×121, `false` ×66 |
| `m_Length` | 0.031 s … 341.333 s; 5,662.5 s of audio in total |
| `m_Resource.m_Size` | 736 … 7,897,888 bytes; **190,382,560** bytes in total |

Which files hold clips, and which blob each points at — the two columns correspond one to one, so **an
`.assets` file's clips always stream to that file's own `.resource` sibling**, 187 of 187:

| `.assets` file | Clips | Blob |
|---|---|---|
| `sharedassets0.assets` | 108 | `sharedassets0.resource` |
| `sharedassets9.assets` | 57 | `sharedassets9.resource` |
| `sharedassets5.assets` | 9 | `sharedassets5.resource` |
| `sharedassets6.assets` | 5 | `sharedassets6.resource` |
| `resources.assets` | 4 | `resources.resource` |
| `sharedassets7.assets` | 4 | `sharedassets7.resource` |

**A correction to a preliminary reading, recorded per `04` §5.** A first pass at this work looked for
`.resource` files and found **two** (`resources.resource` and `sharedassets0.resource`), on the strength of
their size. There are **six**, and the four that were missed between them hold 75 of the 187 clips —
including all 57 in `sharedassets9.assets`, which is the ground-facility container `17` works in. The failure
mode is worth naming because it is cheap to repeat: the two blobs were found by *noticing large files in a
directory listing*, not by enumerating what the objects actually point at. Walking the pointers finds all six
with no judgement call involved, and is what §7.20.3's denominator is built from.

### 7.20.7 What this section does not cover

- **Decoding audio.** Out of scope by design: `08` §2.2 identifies the codec and reads the metadata, and
  stops. Vorbis in an FSB5 bank does not carry standard Vorbis setup headers, which is a separate and much
  larger problem (`08` §2.2.6).
- **`m_LoadType`'s three values.** Unity's `AudioClipLoadType` enum, `[P]` by the same provenance as the class
  IDs in §4; nothing in this corpus distinguishes them structurally, and the split (151/30/6) is an authoring
  choice. A behavioural question (`11`), not a data one.
- **The three `[P]` zero-byte names**, §7.20.5.
- **Whether any `AudioClip` can be inline rather than streamed.** 0 of 187 here, so the inline branch is
  untested; `Texture2D` has both branches (§7.3) and a loader should assume `AudioClip` can too.

### 7.20.8 Tooling

`assetprobe` modes `audioclip`, `audiores`, `audioone`, `audioscan` (`analysis-tools/assetprobe/AudioClip.cs`):

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> audioclip
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> audiores [list]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> audioone <name-substring>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> audioscan <blob-file-name>
```

`audioclip` runs layer one alone — the slop histogram, every field distribution, and §7.20.5's zero-region
census. `audiores` resolves every pointer, parses the bank behind it and runs all five oracles including the
blob-coverage tiling. `audioone` prints one clip's fields beside its bank's header fields. `audioscan` is the
independent magic census `08` §2.2.5 cross-checks against.

**The tool prints statistics and clip names only.** It writes no audio to disk and prints no sample value, per
`CLAUDE.md`'s rule 6 — a decoded clip is redistributable game content in a way a byte count is not, and this
is the point in the project where that distinction is easiest to lose.

---

## 7.21 Primitive collider layouts: `BoxCollider`, `SphereCollider`, `CapsuleCollider` **[C for positions, widths and all fields except one; [P] for the `m_Enabled` name]**

Needed so facility prefabs can be rebuilt with their primitive collision volumes. `MeshCollider` (`classId 64`,
48 bytes on every instance) was already handled via its mesh reference. The three primitives
(`65` box, `135` sphere, `136` capsule) were not decoded at all. §7.16 had already read one field, the sphere's
radius at `+28`, without writing up the layout it assumed; this section writes it up and tests it.

Derived from the bytes of the shipped files only. No type-tree dump, no decompiled code. Denominator: every
object of the three classes in every SerializedFile under `KSP_x64_Data` (`.assets` and `level*`):
**647 box, 60 sphere, 374 capsule = 1,081**. The facility file `sharedassets9.assets` alone holds 454 / 24 / 203.

### 7.21.1 Layout **[C]**

Common 28-byte prefix, then a per-class tail. Little-endian; all floats `float32`.

```
+0   PPtr<GameObject>     m_GameObject   12 bytes
+12  PPtr<PhysicMaterial> m_Material     12 bytes   {0,0} when unset
+24  u8                   m_IsTrigger
+25  u8                   m_Enabled      [P] for the name, see §7.21.2
+26  u8[2]                padding (align 4)

BoxCollider      (65,  52 bytes):  +28 Vector3f m_Size     +40 Vector3f m_Center
SphereCollider   (135, 44 bytes):  +28 float m_Radius       +32 Vector3f m_Center
CapsuleCollider  (136, 52 bytes):  +28 float m_Radius       +32 float m_Height
                                   +36 int32 m_Direction (0 = X, 1 = Y, 2 = Z)
                                   +40 Vector3f m_Center
```

The field names are Unity's public serialised names. A loader matches offsets, not names, so the names matter
only for readability.

### 7.21.2 Evidence

| Test | Result |
|---|---|
| One `byteSize` per class (fixed width, no arrays or strings) | 52: 647/647 · 44: 60/60 · 52: 374/374 |
| `m_GameObject` resolves in-file to `classId 1` | 1,081 / 1,081 |
| `m_Material` is `{0,0}` or resolves in-file to `classId 134` (`PhysicMaterial`) | 950 null + 131 → 134 = 1,081 / 1,081; 0 external, 0 other class |
| Bytes `+24`, `+25` ∈ {0,1}; bytes `+26..27` zero | 1,081 / 1,081 |
| `+24` is the trigger flag: every `PadFXReceiver` box (§7.19.8: a launch-effects trigger volume) has `+24 = 1` | 11 / 11 |
| Sphere and capsule radius > 0 | 60/60, 374/374 |
| Capsule `+36` ∈ {0,1,2} as an `int32` | 374/374 (99 / 221 / 54) |

**Box order, size before center.** The first Vector3 is non-negative in 646 of 647. The second has a negative
component in 249 of 647. The one exception is `level17` pathId 11538, size `(0.47, 4.72, −0.14)` and center
`(0, 0, 0)`: an authored negative extent. Under the reverse order, 249 boxes would have a negative size and
this one would have a zero-volume size, so the reverse order is refuted. **A loader must accept a negative size
component**; treat it as its absolute value.

**Why `m_Enabled` is only [P].** `+25` is 1 on 1,054 of 1,081 (0 on 2 boxes and 25 capsules). "Almost always 1"
fits an enabled flag but no independent test like the `PadFXReceiver` one separates it from other per-component
booleans. Behaviourally: a component with `+25 = 0` should be built but left inactive, never discarded.

**Capsule height.** 45 of 374 capsules have `m_Height < 2 × m_Radius`. This is valid data, not a parse error.
Such a capsule is a sphere of `m_Radius`; do not clamp or reject it.

### 7.21.3 Coordinate space **[C]**

`m_Center`, `m_Size`, `m_Radius` and `m_Height` are in the owning GameObject's **local** space, before that
GameObject's `Transform` (§7.9) is applied. The file stores no world-space form. Measured evidence: §7.16's
[C] law `displayR = SphereCollider.m_Radius × Transform.m_LocalScale.x` holds on 17/17 bodies, so the stored
radius is unscaled and the Transform's scale applies on top. A builder therefore attaches the collider to the
node rebuilt from that GameObject's Transform and copies these values unchanged.

### 7.21.4 Tooling

`assetprobe` mode `collider` (`analysis-tools/assetprobe/Collider.cs`) runs every test in §7.21.2 over the whole
corpus and prints each distribution with its denominator, plus every negative box size individually:

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> collider
```

---

## 7.22 The biome map: per-body latitude/longitude → biome lookup **[C for the layout, the colour→attribute resolution, the body binding and the grid alignment; [P]/[H] as marked]**

*Derived from the bytes of `sharedassets9.assets` and cross-checked against `GameData/Squad/Resources/ScienceDefs.cfg`
and `GameData/Squad/Localization/dictionary.cfg`. No loader or decompiled source was consulted.*

This answers the Periapsis research request "per-body biome data" (2026-10-13). The short answer: **the install
does store a per-body lat/lon → biome map**, with names, display-name keys and one colour per biome. It is not
among §7.13's 25 byte-maps, because it is a separate `scriptId`. It is not §7.15's land-class component either;
§7.15's correction says so.

**How it was found.** A raw string search for player-facing biome names was run over `KSP_x64_Data/` and
`GameData/`. §7.1 warns that raw string search is unreliable for *locating* structure, so it was used only to
get candidate offsets. Those offsets were attributed to objects by the object table (new `objat` mode). The
hits in `sharedassets9.assets` fall at intervals of ≈6.29 MB and ≈25.17 MB. Those are exactly
`2048×1024×3` and `4096×2048×3`. Each hit sits a few hundred bytes before the end of a 6- or 25-MB
`MonoBehaviour` with a null `m_GameObject`. That makes it a standalone data asset (§7.13's reverse-direction
technique), with `scriptId 73A9E60A5D22A2F57FEA5F80B93AAEA1`.

### 7.22.1 Layout **[C]**

Offsets are relative to `customDataStart` (§7.8). The first block is **§7.13.1's byte-map layout,
field for field**. An attribute array and a fixed 80-byte tail follow it:

```
+0    int32     formatVersion        -- 1 in 15 of 15
      string    name                 -- aligned string (§2); inner name, independent of m_Name (§7.13.2)
      int32     width
      int32     height
      int32     bytesPerTexel        -- 3 in 15 of 15
      int32     payloadLength        -- == width * height * 3
      byte[]    payload              -- row-major RGB, no per-row padding
      int32     rowStride            -- == width * 3
      int32     attributeCount
      attributeCount x {
        float32[4]  colour           -- RGBA; RGB are exact multiples of 1/255, A == 1.0
        string      name             -- aligned string; the biome's identifier
        string      displayName      -- aligned string; a "#autoLOC_6002xxx" localization key
        byte[8]     unknownA         -- all zero, 145 of 145 attributes
        int32       flag             -- 0 or 1
      }
      byte[80]  tail                 -- int32 0, float32 -1.0, float32 k, int32 4, then 64 zero bytes
```

**Corpus validation, all 15 instances:**

| Check | Result |
|---|---|
| `formatVersion == 1`, `bytesPerTexel == 3` | **15 of 15** |
| `payloadLength == width × height × 3` | **15 of 15** |
| `rowStride == width × 3` | **15 of 15** |
| Layout ends **exactly** on the object's end (tail length 80) | **15 of 15** |
| Colour RGB channels are exact multiples of 1/255 (within 10⁻³ of an integer after ×255) | **145 of 145** attributes |
| **Every texel's RGB equals some attribute's colour × 255, exactly** | **66,060,288 of 66,060,288** texels |

The last row is the oracle. Three things hold at once. The array length is declared independently of the
geometry and must land on the object's end. The attribute array has variable-length strings and must
still leave exactly the 80-byte tail. And 66 million texels must each hit one of between 3 and 17 colours
that the same object declares 25 MB later. A wrong attribute stride, a wrong colour offset or a wrong
channel order breaks the third check immediately. Random data cannot pass it.

### 7.22.2 The 15 instances and their bodies **[C]**

Each instance's `m_Name` is `<body>_biome`. The binding to a body does **not** rest on that name. A reverse
reference scan (`refsto`, §7.13) of the 15 `pathId`s finds **exactly one referrer each, and each referrer is
the `CelestialBody` component (§7.6) of the matching body**: 15 of 15. The `PPtr` sits 60 bytes before the end
of the `CelestialBody` object on 14 of 15 bodies. On the home body it sits 648 bytes before the end, because
that object is larger (§7.6).

| Body (data literal) | Map | Attributes | Tail `k` |
|---|---|---|---|
| `Kerbin` | 4096 × 2048 | 11 | 1/128 |
| `Eve` | 4096 × 2048 | 15 (14 distinct colours, §7.22.3) | 1/128 |
| `Duna` | 4096 × 2048 | 14 | 1/128 |
| `Laythe` | 4096 × 2048 | 10 | 1/128 |
| `Tylo` | 4096 × 2048 | 9 | 1/128 |
| `Dres` | 4096 × 2048 | 8 | 1/1024 |
| `Mun` | 2048 × 1024 | 17 | 1/128 |
| `Minmus` | 2048 × 1024 | 9 | 1/128 |
| `Eeloo` | 2048 × 1024 | 11 | 1/128 |
| `Vall` | 2048 × 1024 | 9 | 1/128 |
| `Moho` | 2048 × 1024 | 12 | 1/1024 |
| `Pol` | 2048 × 1024 | 4 | 1/1024 |
| `Bop` | 2048 × 1024 | 5 | 1/1024 |
| `Gilly` | 1024 × 512 | 3 | 1/1024 |
| `Ike` | 1024 × 512 | 8 | 1/1024 |

**Total: 145 attributes on 15 bodies.** The two bodies with no map are the star and the gas giant. Neither
has a surface. This also means `Moho` and `Dres` have biomes, although they have no land-class component
(§7.15).

This document does not reproduce the full list of names. An implementation reads them from the asset at load
time. `assetprobe biomemaps` prints them for inspection. The home body's set (data literals, in serialized
order) shows the shape: `Water`, `Grasslands`, `Highlands`, `Shores`, `Mountains`, `Deserts`, `Badlands`,
`Tundra`, `Ice Caps`, `Northern Ice Shelf`, `Southern Ice Shelf`. Compare §7.15.2's land classes
(`BaseBeach`, `Savannah`, …). Only `Tundra` appears in both lists.

### 7.22.3 Resolving a texel to a biome **[C for exact colour match; [P] for first-match on a duplicate colour]**

A texel's three bytes `(R, G, B)` name the attribute whose `round(colour × 255)` equals them. Over the whole
corpus this is **exact**: 0 unmatched texels of 66,060,288. There are no intermediate or anti-aliased
colours, so a lookup never needs a nearest-colour search. The stored map contains no blending; each texel
belongs to exactly one biome.

**One duplicate colour exists.** On `Eve`, attributes `[6] Impact Ejecta` and `[11] Craters` both have colour
`(167, 101, 250)`. The 31,603 texels with that colour cannot be told apart by the map. The data gives no rule
for choosing between the two. **`[P]`: resolve to the first attribute in serialized order.** Under that rule
`Craters` owns 0 texels on that body, so it is unreachable from the map. This is recorded as observed data,
not explained. Elsewhere, two attributes on *different* bodies share a colour (e.g. pure white), which is
harmless because lookups are per body.

**Sampling between texels — `[H]`, a design choice the data cannot settle.** The data establishes that the map
is categorical. Bilinear interpolation of RGB would therefore produce colours that match no attribute. Only
point (nearest-texel) sampling preserves the exact-match property. Whether the original does anything else
near boundaries is behaviour, not data (`11`). **Recommendation: nearest texel.** If a blended edge is ever
wanted, vote among the four neighbouring texels' *attributes*. Never interpolate colours.

### 7.22.4 Orientation: the biome map shares its body's elevation-map pixel grid **[C for the 9 bodies with an elevation map; [P] for the other 6]**

The data contains no absolute lat/lon anchor for this map. It does have a **relative** anchor: the same body's
elevation map (§7.13, bound by `_Height` and listed in §7.14.5's table). Low-lying biomes must coincide with
low elevation. New `biomealign` mode: resample the biome map onto the elevation grid (nearest neighbour; 4096
vs 2048 resolutions differ by exactly 2× where they differ). For all four axis flips and **every** column
shift, it scores (mean elevation outside the chosen low-lying biomes − mean inside) / σ. The claim under test
is "no flip, shift 0".

| Body | Low-lying attributes tested | Best mapping | Score at best | Best score ≥ 16 cols away |
|---|---|---|---|---|
| `Kerbin` | `Water` | no flip, shift **0** | 1.372 | 1.090 |
| `Laythe` | the four seas/bays | no flip, shift **0** | 1.409 | 0.809 |
| `Eve` | seas, lakes, `Lowlands` | no flip, shift **0** | 1.321 | 0.968 |
| `Mun` | lowlands/basins | no flip, shift **0** | 1.556 | 1.400 |
| `Tylo` | `Lowlands`, `Mara` | no flip, shift **0** | 0.638 | 0.571 |
| `Eeloo` | lowlands, canyons, craters | no flip, −1 col (score at 0: 1.197) | 1.199 | 0.577 |
| `Dres` | lowlands, canyons, craters | no flip, +1 col (score at 0: 1.412) | 1.412 | 1.355 |
| `Moho` | the lowlands, canyon, sinkhole | no flip, −1 col (tie with 0) | 1.546 | 1.312 |
| `Vall` | `Lowlands` | no flip, −2 cols (tie with 0) | 0.489 | 0.357 |
| `Duna` | lowlands, basins, `Midland Sea` | no flip, **+11 cols** (score at 0: 1.526) | 1.540 | 1.259 |

**9 of 9** bodies peak at no flip and within ±2 columns of shift 0. Several of those are exact ties with 0. For
every body, every flipped orientation scores far lower at its own best shift. **`Duna` is the one residual**: its
peak is +11 columns (≈ 1° of longitude), 0.014 σ above shift 0. That difference is too small to call an offset,
and it is recorded rather than smoothed away. `[P]` for Duna's exact zero.

*Negative results from this test.* A first run paired `Minmus` with `snowydwarfplanet_height` and found no
alignment under any mapping (best 0.24). That was a pairing error, not a format finding. §7.14.5's table binds
that map to `Eeloo`, which then aligns at 1.20 against 0.58. `Minmus`, `Gilly`, `Bop`, `Pol` and `Ike` have no
elevation map to test against (§7.14.5). For those bodies, sharing the grid is `[P]` by uniformity of format.

**Consequence for an implementation:** sample a body's biome map with **exactly the same (u, v) mapping already
used for that body's elevation map**. Do this per body, in normalised texture coordinates, so the 2× resolution
difference (e.g. `Mun` 2048 vs 4096, `Tylo` 4096 vs 2048) needs no special case. Row 0 is the first stored row.
On the home body that row is solid `Southern Ice Shelf` and the last row is solid `Northern Ice Shelf`. That
independently fixes row 0 = south on the home body, provided the attribute names mean what they say (`[P]`).
This document does not restate the elevation-map lat/lon convention. That convention is a Periapsis decision
(plans 006/059, `EquirectUv`), and the biome map inherits it unchanged.

**A failed absolute oracle, recorded so it isn't retried.** The shipped saves contain 20 distinct `WAYPOINT`
records. 12 of them carry a biome name in their `name` (e.g. "Suggested … Splashdown"). Scoring every
(row direction × 0.5° longitude offset) mapping against those 12 expectations peaks at **7 of 12**, and 16
different mappings tie at 7. The score histogram is flat. These waypoints were placed by third-party content
in a modded save, and they do not discriminate. Separately, the saves contain no `SPLASHED` top-level vessel
that could serve as a water oracle (46 distinct landed vessels, 0 splashed).

### 7.22.5 Per-attribute keys: names, display names, science **[C for names and display keys; [H] for `flag` and `unknownA`]**

- **`name` is the gameplay key, and spaces are dropped when it is used.** `ScienceDefs.cfg` holds result-text
  keys of the form `<Body><Situation><Suffix>` (situations `SrfLanded`, `SrfSplashed`, `FlyingLow`, `FlyingHigh`,
  `InSpaceLow`, `InSpaceHigh`). **35 of 42** such keys have a suffix that equals an attribute `name` of that body
  with spaces removed (e.g. `Ice Caps` → `IceCaps`). The other 7 are `KSC`, `LaunchPad`/`Launchpad`, `Runway`
  (facility sub-locations that are not in any map), `KerbinInSpaceHighlands` (a situation the key form does not
  otherwise use with a biome), and `MunSrfLandedNorthWestCrater`/`SouthWestCrater` (the map spells them
  `Northwest Crater`/`Southwest Crater`; the lowercase *w* means a case-sensitive match fails). `[C]` that the
  space-stripped name is the key; whether matching is case-insensitive is behaviour (`11`), `[H]`.
- **`displayName`** is always a `#autoLOC_6002xxx` key. 145 of 145 resolve in `Localization/dictionary.cfg`.
  One data quirk: `Vall`'s `Northeast Basin` uses key `#autoLOC_6002055`, which it shares with `Duna`'s and
  `Mun`'s `Northern Basin`. In the dictionary that key resolves to "Northeast Basin", so the other two bodies
  would *display* the wrong name if the key were used as is. Recorded, not explained.
- **No science multiplier is stored per biome.** `unknownA` (8 bytes) is zero on 145 of 145 attributes. As
  either one `float64` or two `float32`s it is 0, which is not a plausible multiplier. If this slot was meant
  for one, it was never populated. **Negative result for "per-biome science multipliers in the shipped data".**
  `docs/25` §5's negative result (no `BIOME_RESOURCE` nodes) stands alongside it.
- **`flag`** is an `int32` 0/1, and it is per attribute, not per body. On `Kerbin` it is 1 on 10 of 11
  attributes (0 on `Highlands`). On `Duna` it is 1 on 10 of 14. On `Vall` it is 1 on 6 of 9. On the other 12
  bodies it is 0 throughout. Neither area nor name explains which attributes get a 1, and no systematic test against other
  properties was run. `[H]`, meaning unknown; an implementation should ignore it.
- **Tail.** `int32 0`, `float32 −1.0`, `float32 k`, `int32 4`, then 64 zero bytes. `k` is 1/128 on 9 bodies
  and 1/1024 on 6, and the split does not follow map resolution (both values occur at 2048 × 1024). Nothing in
  the data distinguishes a threshold from a blend width. `[H]`; not needed for a lookup.

### 7.22.6 What this closes and what it does not

**Closed:** request questions 1–3. The map exists. This section documents where it is, its format,
how a value resolves (exact colour match), how to sample it (nearest; inherit the elevation grid), and the
per-biome keys (identifier, display key; no multiplier). **Not done:** request question 4, decoding §7.15's
196-byte land-class block and quads C/D. That question was asked as a fallback for the case where no biome map
exists. A biome map does exist, so it is no longer on the critical path. It stays in §8.

### 7.22.7 Tooling

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> biomemaps 73A9E60A5D22A2F57FEA5F80B93AAEA1 [dumpDir]
dotnet run --project analysis-tools/assetprobe -- x biomealign <sharedassets9.assets> <elevation inner name> <dumpDir> <body>_biome <attr,attr,...>
dotnet run --project analysis-tools/assetprobe -- <file-or-dir> objat <file-name> <absOffset,...>
python -I analysis-tools/biomewaypoints.py <install-root> <dumpDir>
python -I analysis-tools/biomeorient.py <install-root> <dumpDir>      # the vessel oracle; finds 0 splashed vessels
```

`biomemaps` validates every instance and prints the attribute table with per-attribute texel counts. Given
`dumpDir`, it also writes the raw payload and a colour→name list for the two orientation tools. Those dumps
are game content; keep them in a scratch directory and never commit them.

## 7.23 Procedural terrain modifiers: the five bodies with no height map **[C for the byte layouts and the per-body values; [P] for field roles; [H] for everything the noise function does]**

*Plan 347.* §7.14.5 binds 10 bodies to a §7.13 elevation map. Five solid bodies have none: ids 4, 7, 9, 15 and 16 (7 is the small moon of the home body; 4 is a moon of the third planet, 9 a moon of the desert world, 15 and 16 moons of the gas giant). Plan 339 found that no terrain is built for them and that their relief "comes from procedural modifiers whose fields are not decoded". This section decodes the fields. **It does not give the noise function**: that is code, and the bytes hold only its parameters.

### 7.23.1 Method and census **[C]**

Every PQS root (§7.6, scriptId `27D4...`, 18 objects) was walked to all descendants (§7.14); the 360 `MonoBehaviour`s below them were grouped by scriptId and the shared §7.14.1 header read (`assetprobe procmods census`). The families that carry a vertical displacement are the ones whose parameter values are metre-scaled and whose nodes are named `_Height`, `_HeightNoise`, `_FineDetail` or `VertexPlanet`. The census, with "instances under the 18 roots" as the denominator:

| scriptId (first 8 hex) | own bytes | instances | order keys (§7.14.1 +20) | on bodies (ids) |
|---|---|---|---|---|
| `085CCAA0` | 64 | 12 | 10 12 20 21 30 50 | 4 9 15 16; and 2 5 8 10 13 14 |
| `F3AF0E07` | 64 | 7 | 11 20 21 59 102 | 9; and 2 3 6 10 14 17 (all have a height map) |
| `567D219F` | 60 | 8 | 10 11 19 21 22 | 4 9 15 16; and 10 12 13 17 |
| `DAF1E029` | 36 | 1 | 80 | 16 |
| `BD064A53` | 36 | 5 | 11 21 22 25 60 | 16; and 2 10 14 17 |
| `BDC90123` | 700 | 1 | 100 | 7 |

All 27 instances of the first three families have `enabled == 1` (§7.14.1 +16) and all 27 are read (`Install_Terms_HaveSaneStoredParameters`). The other families under the five bodies' roots (`_Color`, `Scatter`, `_PQSROCControl`, `QuadMeshColliders`, `_CelestialBody`, `_Material_*`, the anomaly objects `0C1973EC...`, and on id 15 two enabled crater decals `A8E17262...` plus two disabled `B1DB8FD7...`) are colour, collision, scenery or local decals and carry no global height term. The decals belong with the launch-site and anomaly work (§7.14.6, plan 346) and are not read here.

### 7.23.2 The noise-term layouts **[C]**

Offsets are from the start of the component's own data (the §7.14.1 header first). Doubles sit at 4-aligned, not 8-aligned, offsets where the layout puts them there (§7.14.4's note).

```
Rolling term (085CCAA0..., F3AF0E07...), 64 bytes, 19 instances:
+24 int32   0
+28 int32   seed
+32 double  amplitude, metres
+40 double  octaves            (integer valued: 1 .. 8, 12)
+48 double  persistence        (0.5 .. 0.8; some are a float widened to a double, e.g. 0.800000012)
+56 double  frequency          (0.5 .. 25)

Octave term (567D219F...), 60 bytes, 8 instances:
+24 int32   0       +28 int32 1
+32 float32 amplitude, metres
+36 int32   seed
+40 float32 frequency          (1.5 .. 18)
+44 float32 lacunarity         (1.5 .. 3)
+48 float32 persistence        (0.5 .. 0.7)
+52 int32   octaves            (4 .. 8)
+56 int32   0

Offset term (DAF1E029...), 36 bytes:    +24 int32 0   +28 double metres
Identity term (BD064A53...), 36 bytes:  +24 int32 0   +28 double 1.0   (5 of 5 instances)
```

Exact byte consumption on every instance (19 of 64, 8 of 60, 1 of 36, 5 of 36 bytes). Field roles are `[P]`: they follow from the value ranges (a metre-scaled amplitude, an integer 1 to 12, a 0.5 to 0.8 persistence, a lacunarity 1.5 to 3 where one is stored, a frequency) and from the shape of conventional noise parameters; the bytes themselves say only "int, double, double, double, double". The octave term's `+28 int32 1` does not vary (8 of 8). The identity term is read as no change (`[H]`: it is a multiplier or a 1 m offset; either is below any scale here).

### 7.23.3 The values of ids 4, 9, 15 and 16 **[C]**

Terms are listed in ascending order key, which is the order they are added in (`[P]`: §7.14.1's `+20` is an ordering key). Amplitude in metres.

| id | order | family | seed | amplitude | octaves | persistence | frequency | lacunarity |
|---|---|---|---|---|---|---|---|---|
| 4 | 10 | rolling | 12 | 8,000 | 3 | 0.5 | 0.5 | - |
| 4 | 19 | octave | 111,111,112 | 150 | 6 | 0.5 | 4 | 2.5 |
| 9 | 10 | rolling | 2,297 | 12,000 | 2 | 0.5 | 1 | - |
| 9 | 19 | octave | 8,893,284 | 1,600 | 8 | 0.5 | 3 | 2.5 |
| 9 | 20 | rolling (F3AF) | 56,899,452 | 100 | 8 | 0.5 | 12 | - |
| 15 | 10 | rolling | 3,339,066 | 24,000 | 3 | 0.5 | 0.8 | - |
| 15 | 19 | octave | 45,756 | 600 | 8 | 0.5 | 5 | 2.5 |
| 16 | 10 | octave | 546,345 | 2,600 | 4 | 0.5 | 1.5 | 2.5 |
| 16 | 11 | identity | - | 1.0 | - | - | - | - |
| 16 | 20 | rolling | 2,312 | 3,000 | 6 | 0.5 | 2 | - |
| 16 | 21 | rolling | 5,645,667 | 800 | 8 | 0.5 | 6 | - |
| 16 | 80 | offset | - | -700 | - | - | - | - |

The sum of a body's stored amplitudes (8,150 / 13,700 / 24,600 / 5,700 for ids 4 / 9 / 15 / 16, the last after its -700) is the largest height its terms can add: a bound the data gives, not a measurement of the original's tallest point.

### 7.23.4 The planet term of id 7 **[C] layout, [H] meaning**

One component, `BDC90123...`, 700 bytes, `enabled == 1`, order 100 (flags 96): the only height component under that root. Layout from the start of its own data (offsets 4-aligned; doubles at 4 mod 8 occur):

```
+28   int32   seed 23123
+32   double  5000      (the metre-scale value: an amplitude)
+40   double  6000
+48..+75      28 bytes of zeros
+76   double  0.1 (a float widened)
+84   double  2.0      +92 double -2.0      +100 double 0.4
+108  double  1.0      +116 double 1.0      +124 double 10
+132  double  0.4      +140 double 1.0      +148 double 1.0   +156 double 4
+164  double  0.5      +172 double 0.5      +180 double 50    +188 double 4
+196  double  0.55     +204 double 1.5      +212 double 0.001
+220  int32   4
+224  double  0.5  +232 0.5  +240 1.0  +248 12  +256 0.7  +264 4
+272  int32   0     +276 int32 4 (the number of band records)
+280  four band records, then  +692 double 0.1  (ends at +700, exact)
```

A band record is `[string name][double altStart][double altEnd][float x4 colour][float x4 colour][double x5][int32 flag]` (aligned strings, §2). The four records, in order, hold altitude ranges **[0, 0.001], [0.001, 0.45], [0.45, 0.9] and [0.9, 2.0]**, two RGBA colours each, five doubles (0.2/1/4/0.6/4, then 0.2/1/4/0.6/4, 0.3/1/4/0.6/3, 0.4/1/4/0.6/2) and a flag 1, 1, 1, 0. The names are four ordinary terrain-band names (data strings the loader reads). Consumed: 700 of 700 bytes.

`[C]`: the seed, the 5,000 and 6,000 doubles, the four ranges. `[P]`: the ranges are fractions of the 5,000 amplitude, because the highest is open-ended at 2.0 and the lowest is 0.001 wide, so a **level floor at the datum** is implied (a 0.001-wide band is a clamp, not a slope range) and nothing much above 1.15 of the amplitude is expected. `[H]`: which stored double is a frequency or a persistence of which noise. 4, 10 and 50 recur as frequencies and 0.4, 0.5 as persistences; this project uses 4 and 0.4 (a broad field), 10 and 0.4 (a ruggedness field) and 50 and 0.5 (fine detail), read at `+156/+132`, `+124/+100`, `+180/+164`. There is a single instance, so no cross-body test can separate the groups. Plan 349: the 0.001-wide lowest band is used as the level floor's clamp (ground that would rise under 0.001 of the amplitude is the datum) and the rise out of the floor is eased in over a short width; the width and the ease are `[H]`.

### 7.23.5 What the noise convention is checked against **[P]**

Two checks bound the convention that matters here, "a rolling term spans 0 to its amplitude":

1. The home body (id 5) carries one rolling term, order 20, amplitude 485 m, 8 octaves, persistence 0.6, frequency 24. Plan 256 measured the home body's positive rolling layer from the reconstruction readings (`OBS-2026-10-14` section 1, itself capped at `[P]`) as **mean 241.6 m, sd 52.9 m**. The record's mean over the stored amplitude is 0.498, which is the mean of a term spanning 0 to its amplitude (a signed term would have a mean near 0). With one stretch constant, `ProceduralBodyTerrain.NoiseSpread = 1.10`, this project's noise gives mean 243.9 m and sd 53.8 m over the sphere (`Install_HomeBodyNoiseTerm_ReproducesTheRecordedRollingLayer`). The spread is the only fitted constant.
2. Body 16's offset of -700 m is a subtraction from terms that sum to a positive mean; authored against signed terms it would be an odd choice (`[H]`, indirect).

This fixes the amplitude convention; it does not decode the noise. The lattice, the hash and the fade are this project's (value noise on the unit-sphere direction), so a hill is where the stored amplitude allows one, not where the original has it. Every statement about the shape of these bodies' ground is `[H]`.

### 7.23.6 Tooling

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data> procmods census
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data>/sharedassets9.assets procmods bodylist <PQS root GameObject name>
dotnet run --project analysis-tools/assetprobe -- <...>/sharedassets9.assets procmods table <scriptId> <layout>   # layout letters i f d p .
dotnet run --project analysis-tools/assetprobe -- <...>/sharedassets9.assets procmods <scriptId> [body|-] words
```

Reader: `data/Scene/ProceduralTerrainReader.cs`. Model and noise: `data/Scene/ProceduralBodyTerrain.cs`.

---

## 8. Not yet decoded

0. ~~**`10-presentation-layer.md` §1.3 / ADR-013 rests on a premise this document has withdrawn**~~ **Closed
   (plan 109, 2026-10-10):** ADR-013 in `07-architecture-decisions.md` was corrected in place to say stored per-body
   elevation data exists (§7.13–§7.15), and the implementation consumes those maps (plan 006). Nothing here still
   cites the withdrawn premise. Original text: that decision recorded elevation as unavailable from the shipped
   data; per-body elevation maps are now specified and corpus-validated.
1. ~~Compiled `CelestialBody`/PQS component data.~~ **Closed for identification.** `GameObject`'s own layout
   (§7.5) and the corpus-wide `scriptId`-recurrence technique (§7.6) together locate every stock body's
   `CelestialBody` and PQS instances by structural evidence alone. **PQS's own terrain-texture data is also
   closed (§7.7, §7.10): a texture reference via `Material` for colour, nothing texture-shaped anywhere in
   the height-generating hierarchy for elevation — checked exhaustively, not just in PQS's own fields.** What
   remains: decoding the *internal field layout* (numeric fields — μ, radius, orbital elements) of the
   `CelestialBody`/PQS `MonoBehaviour`s themselves (`15-celestial-body-data.md` has made a start on
   `CelestialBody`; PQS's own fields are still untouched), plus the still-unidentified auxiliary scriptIds
   (§7.6) and the dozen `_Height`/`_HeightNoise` component types (§7.10) — no public schema exists for any of
   them.
2. ~~Reading actual pixel data.~~ **Closed.** `Texture2D`'s own fields (§7.3) and the `.resS`/`.resource` read
   they point at (§7.4) are both decoded and corpus-validated at zero anomalies. What remains is pure
   implementation (block decode, loader wiring), not reverse-engineering — see §7.4's closing note.
3. **Class IDs without a confirmed name** (§4's table) — plausible from public documentation, not
   independently checked against this corpus's own content.
4. **Whether `SerializedFile` inside a decompressed `UnityFS` bundle (`08` §1.4) uses the identical header/
   type-table/object-table layout documented here.** Very likely, since it's the same underlying format, but
   not directly tested — the two `08` bundles most likely to matter (core, effects) haven't been decompressed
   and probed with this document's parser.
5. **Whether any header field can legitimately be big-endian** (§2) — every file in this corpus has
   `endianness = 0`; a build with the flag set has not been observed here.
6. **The 23 `Transform` reciprocity exceptions** (§7.9) — a Transform whose father's own `m_Children` doesn't
   list it back. 99.95% pass rate across 48,884 checked; the exceptions themselves haven't been examined
   individually. Settling this needs pulling the specific 23 objects and checking whether they share a common
   cause (e.g. a scene-load-order artefact) or are independent anomalies.
7. **`Shader`'s own on-disk layout, hence the literal shader name string** (§7.11) — genuinely hard, not just
   unstarted: the public type-tree's abstract field order does not match a simple sequential read for this
   class, and AssetStudio's own parser shows why (a deeply nested `SerializedShader` structure — passes,
   programs, per-property tables — precedes anything nameable). Settling this needs porting a meaningful
   fraction of that nested structure, not a quick statistical scan; `pathId`-level shader identity (§7.11's
   table) is available without it and may be sufficient for most purposes. **Narrowed by §7.17.7:** the
   cross-file half of this problem is gone — all 128 distinct external `Material.m_Shader` references in the
   corpus now resolve, 128 of 128 onto `classId == 48` — so the sole remaining blocker is `Shader`'s own
   on-disk layout.
8. ~~**`SerializedFile`'s externals table**~~ **Closed (§7.17).** Layout specified and validated by exact
   landing at `20 + metadataSize` on **39 of 39** files; indexing proved 1-based by exhaustive fit
   (**13,919 of 13,919** external `PPtr`s fully resolve, against **874 of 13,919** for 0-based), with three
   further independent checks (class agreement 13,919 of 13,919; `pathName` plausibility 20 of 20; the
   `scriptTypes` array 1250 of 1250). Both blocked consumers are resolved: §7.12's `Kerbin`/`Mun` scaled-space
   `Material`s (§7.17.5) and `17` §10 item 3's 37 facility meshes (§7.17.6). **What remains open from it** is
   narrow and named in §7.17.1/§7.17.3: the per-entry `refType` layout is `[H]` because `refTypeCount == 0` in
   39 of 39 files so it is never exercised, and what the all-zero `guid` *means* is `[H]` because no
   non-builtin entry ever carries a nonzero one. Neither blocks a loader.
9. **Why `Minmus`'s scaled-space `Material`/texture are named after `Mun`** (§7.12) — observed as fact via a
   cross-referencing-proof single-pass tool, not explained. **Narrowed by §7.17.5**, which resolves `Mun`'s own
   scaled-space `Material` and shows it to be a *different object in a different file* with *different*
   textures — so the cheapest explanation, that the smaller moon shares the larger one's material, is
   excluded. Settling what remains needs either a full pixel decode (does the texture actually look like
   `Minmus`, regardless of its name?) or is simply an uncorrectable shipped-asset quirk with no further
   explanation available from data alone.
10. **Whether the "second texture is a normal map" finding generalises to the 3 `BC7`-format cases**
    (`Eeloo`, `Moho`, `Eve`, §7.12) — the `DXT5` cases (8 of 11 checked) show a consistent packed-channel
    signature and 2 more are confirmed by literal name, but `BC7`'s block format is structurally different
    and wasn't decoded. Settling this needs a `BC7` block decoder, a real undertaking (`04`'s own comparison:
    `BC7`/`SerializedShader` are both flagged in this document as "hard, not just unstarted").
11. **Why `Ike`'s scaled-space `Material` has only one resolvable texture reference** (§7.12), unlike every
    other body checked. Not yet distinguished between "genuinely has no second texture" and "this document's
    blind scan missed it at a non-standard offset."
12. **How a §7.13 map texel value becomes a quantity** — *elevation answered `[P]` (plan 238, 2026-10-14).* 
    For the home body's elevation map, `metres = filteredByte/255 × A + B` with the stored `_Height` doubles 
    (`A = 5000`, `B = -1500`) is right: a fit of the map layer measured in the reconstruction (`OBS-2026-10-14`, 
    provenance in its §0) at 2,121 grid points against our own sampling gives A = 5,000.7, B = -1,499.4, R² 0.9986 
    (residual rms 33.6 m, p95 66.2 m, max 318 m). The earlier "short by 2×" was the procedural layers the map does not 
    hold: they add a mean 278 m (sd 143 m, up to 1.9 km on the grid), and a height-only model explains 42 % of that 
    variance, below the 50 % bar, so no detail model is applied. Still open: the land-class index and colour 
    quantities, and a procedural-detail model (it depends on position, not on map height). Capped at `[P]` until the 
    shipped game agrees.
13. **The 196 undecoded bytes inside each land-class record** (§7.15.1, between colour B at `E+16` and quad C
    at `E+228`), and the meaning of quads C and D. The record *boundaries* are exact (`E+324`, 11 of 11), so
    the unknown is bounded and well-located, which is the useful half.
14. **The trailing 5-record, stride-92 array in the land-class component** (§7.15.2) — observed, not decoded.
15. **What `_PQSROCControl` actually governs** (§7.14.3). Its own fields are fully consumed and contain no
    reference of any kind, so whatever content it switches on is not reachable from this component. Settling
    this needs finding the data it names elsewhere, not re-scanning it.
16. **`_CoastlineLOD`'s two `double`s (`1.0`, `2.0`)** are identical on all three ocean bodies (§7.14.4), so
    the data cannot distinguish thresholds from multipliers from unedited defaults. Behavioural observation
    only.
17. **The `+12` `flags` bitfield shared by every PQS sub-component** (§7.14.1) — seven observed values built
    from bits {2, 32, 64, 512}. Which bit means what is not derivable from the distribution alone.
18. **Whether the scaled-space (distant-view) world compression is linear** — unstarted, but answerable from
    data already in hand rather than from behaviour. §7.12 located every body's `m_Layer == 10` scaled-space
    `GameObject`, `MeshRenderer`, `Material`, and textures; `15-celestial-body-data.md` §4 independently
    decoded every body's real physical radius from a completely different component. Neither document has
    yet read the scaled-space `GameObject`'s own `Transform.m_LocalScale` (`14` §7.9's layout) and divided it
    by that body's real radius. If the ratio is the same constant across all 16 bodies, the compression is a
    flat linear divisor; if it varies with body size or distance from the reference body, it is not. This is
    a pure structural cross-check — the same oracle method §3.1/§4.2 of `17-ksc-facility-data.md` used for
    the launch-site coordinates — and needs no behavioural observation, no community/modding knowledge, and
    no code of any kind, only the two datasets this project has already independently produced.
19. **How a `Material`'s appearance is stored — `m_SavedProperties` — and how a `Renderer` binds materials
    to submeshes.** **Closed in full: parts (a) and (c) by §7.18, part (b) by §7.19.** Requested by the product repo's `docs/plans/036e-facility-materials.md`: plan 036 can now
    read the ground facilities' *geometry* (`20-unity-mesh-format.md`, zero anomalies on 2,156 of 2,156) and
    place it (`17` §5), but the buildings come out untextured, and the blocker is entirely inside this
    document's two acknowledged gaps. Three parts, in the order they unblock each other:

    **(a) `Material.m_SavedProperties`.** ~~Open.~~ **Closed — §7.18.1/§7.18.2.** The whole region is
    specified and validated on all **1,149** `Material` objects in the corpus: exact byte consumption as a
    single-bucket slop histogram (**1,149 of 1,149** at `diff = 0`, no tolerance), class agreement on
    **2,678 of 2,678** non-null `m_TexEnvs` references (2,668 `Texture2D`, plus 10 that land on
    `Texture2DArray`/`Cubemap`/`RenderTexture` under property names that imply exactly those classes — the
    field is `PPtr<Texture>`, §7.18.3), property-name recurrence (`_MainTex` ×807 in 16 files, `_Color`
    ×1,100 in 16 files, 0 of 26,648 names non-ASCII), and **900 of 900** resolved textures re-parsing under
    §7.3. Two fields are held at `[P]` rather than promoted, with the reason stated: `m_DoubleSidedGI` is
    `false` on 1,149 of 1,149 and sits inside an alignment run that hides its byte count — the `20` §8 trap,
    named at §7.18.4 rather than glossed. The original statement of the task follows.

    §7.11 decodes `Material` as far as `m_Name` and `PPtr<Shader>` and
    then says *"`m_ShaderKeywords`, `m_LightmapFlags`, …, `m_SavedProperties` follow — not decoded here."*
    That trailing region is where the texture references, colours and floats live, so without it a material is
    a name and a pointer. Needed: the fields between `m_Shader` and `m_SavedProperties`; the
    `m_TexEnvs` / `m_Floats` / `m_Colors` vector layouts and their per-entry shape (property name plus
    value); and corpus-wide validation. **An oracle is already available and is the same one §7.17.2 used:**
    every `m_TexEnvs` entry's `PPtr` must resolve, through §7.17's now-decoded externals table, to a
    `classId 28` (`Texture2D`) object — a misaligned read produces references that do not resolve to textures.
    Two further checks come free: property names must recur across unrelated materials at the same relative
    position (§7.11 already observed `_MainTex` and `Sprite Texture` sitting in shader property data), and
    exact byte consumption of the whole `Material` object against the object table's `byteSize`, with a slop
    histogram rather than a tolerance — §7.3's `Texture2D` treatment is the model.

    **(b) `Renderer`'s field layout, hence `m_Materials` as a real array.** ~~Open.~~ **Closed — §7.19.**
    `MeshRenderer` (`classId 23`) is specified at `128 + 12n` bytes, parsing **3,806 of 3,806** objects with the
    slop histogram a single bucket at zero, and **5,480 of 5,480** non-null `m_Materials` entries resolving to
    `classId 21`. The index→submesh rule is `m_StaticBatchInfo.firstSubMesh + i` (identity when unbatched),
    which is also what explains the 51 renderers carrying *fewer* materials than their mesh has submeshes:
    they are statically batched into a shared per-scene mesh and use a window into it — **51 of 51** satisfy
    both halves of that rule. §7.12's blind-scan offset 68 is **confirmed but was incomplete**: it read
    `m_Materials[0]` as a lone pointer, where **676 of 3,806** renderers carry more than one, up to 27.
    §7.19.8 closes `17` §8.3's **616 / 603** discrepancy: all 13 are `MeshFilter`-without-`MeshRenderer`
    (zero the reverse), every one an active collision or FX node. The original text of this request follows.

    §7.17.5's scope caveat is explicit
    that `Renderer`'s own layout is not decoded, that the `m_Materials` `PPtr` was located by §7.12's **blind
    offset scan** (offset 68 in the `MeshRenderer`, two bodies tested), and that it is therefore *not* part of
    §7.17.2's validated 13,919 denominator. One scanned `PPtr` is not a `vector<PPtr<Material>>`, and the
    consumer needs the array: `20` §10 records facility meshes with **27 submeshes**, so up to 27 materials
    per renderer. Needed: the layout up to and including `m_Materials`, the array's length encoding, and **the
    rule that maps a material index to a submesh index** — without it, per-submesh assignment is a guess. Note
    §7.15.3's measured false-positive floor for blind scans, and `17` §9 item 6 (the same offset producing two
    unrelated objects in two files), as the reasons a scan alone is not evidence here. The validation is a joint
    constraint: the array length must be consistent with the sibling `MeshFilter`'s mesh's own submesh count,
    and every entry must resolve to `classId 21`.

    **(c) Where facility material textures physically live.** ~~Open.~~ **Closed — §7.18.5.** All **178**
    distinct textures the 197 facility-cohort materials reference are **`.resS`-streamed: 178 of 178**, with
    **0 inline and 0 `.resource`** — corpus-wide the split is 868 `.resS` / 17 inline / 0 `.resource` / 15
    empty, over 900 distinct textures. They sit in **two** containers (`sharedassets9.assets` 171,
    `sharedassets0.assets` 7), the same loader-scope point `17` §6's correction made for geometry. Formats:
    `DXT1` ×84, `DXT5` ×66, `DXT1Crunched` ×28. **Byte footprint, the number the consumer asked for: 179.5
    MiB stored, 441.4 MiB resident** — the 2.5× gap is entirely the 28 crunched textures, so budgeting from
    `StreamingInfo.size` under-counts by 275 MB. The original statement of the task follows.

    §7.3/§7.4 already read `Texture2D` inline,
    `.resS`-streamed and `.resource`-streamed, and §7.17 now resolves cross-file references — so the question
    is only which of those three each facility material's textures use, and in which containers. `17` §6's
    correction is the precedent for why this is worth measuring rather than assuming: it turned 4 supposed
    engine-builtin primitives into 33 authored meshes in a different file.

    **What is *not* needed, which removes the hard item from the critical path:** `Shader`'s own on-disk layout
    (item 7). The product maps every material onto Unity's Standard shader **by property name**
    (`unity/Assets/Periapsis/Scripts/MaterialBuilder.cs`), so shader *identity* can stay undecoded
    indefinitely. Item 7 remains genuinely hard and remains open on its own merits; it is simply not a
    prerequisite for textured buildings, and §7.11's own note that *"`pathId`-level shader identity may be
    sufficient for most purposes"* turns out to be right for this consumer.

---

## 9. Measurements

| Measurement | Value |
|---|---|
| Files in this corpus | 39 |
| Header `fileSize` self-check | 39 of 39 match actual length |
| Distinct `version` values | 1 (`21`) |
| Distinct `unityVersion` strings | 1 (`"2019.4.18f1"`) |
| Distinct `targetPlatform` values | 1 (`19`) |
| Distinct `enableTypeTree` values | 1 (`false`) |
| Object-table tiling exact (≤7-byte pad tolerance) | 39 of 39 |
| Largest file | `sharedassets9.assets`, 552,175,132 bytes, with a 1,309,714,512-byte `.resS` and a 55,960,960-byte `.resource` |
| Smallest file | `sharedassets1.assets`, 4,121 bytes, 1 object |
| `Texture2D` objects readably named, `sharedassets0.assets` / `sharedassets2.assets` / `sharedassets9.assets` | 923 / 53 / 513 |
| Occurrences of the data literal `Kerbin` in `resources.assets`, all inside one `TextAsset` | 13 |
| Occurrences of the data literal `Kerbol`, all `Texture2D` names in `sharedassets9.assets` | 4 |
| `Texture2D` objects, whole corpus: structural parse / tiling-exact / format-plausible | 2216 / 2216 / 2216 |
| `Texture2D` objects externally streamed vs. inline | 2080 / 136 |
| Streamed objects: `StreamingInfo.size == m_CompleteImageSize`, and offset+size within the referenced file | 2080 / 2080 each |
| Streamed objects: computed mip-chain byte size == `StreamingInfo.size` exact (non-crunched formats) | 2045 of 2045 |
| `GameObject` objects, whole corpus: structural parse / exact tiling / component-refs-resolve | 55,812 / 55,812 / 96,983 each |
| `GameObject`s whose first component is `Transform`/`RectTransform` | 55,812 of 55,812 |
| `CelestialBody`-scriptId owners found corpus-wide | 17 (exact stock roster) |
| PQS-scriptId owners found corpus-wide | 18 (15 surface + 3 ocean) |
| Recurring `Material` refs found inside every PQS instance (blind byte scan) | 5 of 18/18 |
| Sampled PQS materials' `Texture2D` refs resolved to plausible terrain names | 23 of 23 sampled |
| `MonoBehaviour` base-class fields, whole corpus: structural parse / `m_GameObject` accounted for | 12,631 / 12,631 each |
| Total objects, whole corpus, all classIds | 163,311 across 25 distinct classIds |
| Occurrences of `classId 156` (`TerrainData`) or `218` (`Terrain`) | 0 of 163,311 |
| `m_GameObject` resolutions strictly verified as `classId == 1`, not just "some object" | 12,475 of 12,475 |
| `Transform` objects, whole corpus: structural parse / exact tiling / references resolve | 49,328 / 49,328 / 49,328+48,903 |
| `Transform` father→child reciprocity | 48,861 of 48,884 |
| Distinct `scriptId`s found on any `_Height`/`_HeightNoise` node, across every stock body | 12 |
| Of those 12, instances actually attached under a body's height hierarchy that reference a `Texture2D` | 0 |
| PQS `Material`s resolved to their own `m_Shader` `pathId`, sampled across 5 bodies | 26 materials → 6 distinct shader `pathId`s |
| Scaled-space (`m_Layer==10`) owners found corpus-wide | 16 of 16 orbiting bodies (`Sun` correctly absent) |
| Scaled-space `Material` resolved internally (single-pass tool) | 14 of 16 (`Kerbin`/`Mun` external) |
| Scaled-space bodies using a generic category-based texture name rather than their own name | 10 of 16 |
| Second-texture "not diffuse, matches packed-normal-map signature" check: `R` pinned at 255 | 8 of 8 `DXT5`-format cases checked, 0 exceptions |
| Second texture confirmed normal map by literal name (`Jool`, `Minmus`) | 2 of 2 |
| Second-texture check inconclusive (`BC7` format, decoder not implemented) | 3 (`Eeloo`, `Moho`, `Eve`) |
| §7.13 map assets found (two scriptIds, identical layout) | 25 (24 + 1) |
| Map assets: `formatVersion == 1` / `payloadLength == w×h×bpp` / exact byte consumption / trailing `int32 == w×bpp` | **25 / 25 / 25 / 25**, zero anomalies |
| Largest single data object in the corpus | `8KIndex`, 8192×4096×3 = 100,663,296 bytes of payload |
| `8KIndex` texels profiled | 33,554,432 (all of them) |
| `8KIndex` distinct values in channel 0 / channel 1 / channel 2 | **27 / 159 / 26** of 256 |
| `8KIndex` distinct `(c0,c1,c2)` tuples across 33.5 M texels | **1,145** |
| `8KIndex` texels where channel 1 is `0` or `255` | 32,361,103 of 33,554,432 = **96.44%** |
| PQS instances walked for sub-components / `MonoBehaviour`s found under them | 18 / 342 |
| Of those, in the PQS-mod cohort (leading `PPtr` resolves to a PQS, or is null) | 279 of 318 with ≥24 own bytes |
| Cohort: `+16` is `0` or `1`, no other value | **279 of 279** (`1` ×266, `0` ×13) |
| Cohort: `+12` distinct values, all bitmask-shaped | **7** (`0`,`32`,`34`,`64`,`66`,`96`,`512`) |
| Cohort: leading `PPtr` names the component's own ancestor PQS | **178 of 181** non-null |
| The 3 that do not: `_Material_AerialPerspective` on each ocean PQS → the body's surface PQS | 3 of 3 ocean bodies |
| `_TextureAtlas` instances corpus-wide | **1** (home body only), 88 bytes consumed exactly |
| `_PQSROCControl` instances / bodies | 15 of 15 solid-surface bodies |
| `_PQSROCControl`: mesh/prefab/`Material` references found by blind `PPtr` scan | **0** |
| `_PQSROCControl`: instances with `enabled == 0` | 1 (the home body) |
| `_PQSROCControl` 60-byte vs 56-byte split explained by name length, matching `15` §3's Group B exactly | 5 / 10 |
| `_CoastlineLOD` instances, and bodies | 3 — exactly `Kerbin`, `Eve`, `Laythe` |
| `_Height` instances whose `+28` `PPtr` resolves to a §7.13 elevation map | **11 of 11** |
| Component types referencing a §7.13 map asset (`refsto`) | 9 distinct scriptIds |
| Land-class/scatter component instances | 13 (of 15 solid-surface bodies; `Moho`, `Dres` absent) |
| Land classes in the home body's instance | 11 |
| Land-class records: bytes from name end to first scatter name (11 classes, names 6–15 chars, 8 distinct aligned lengths) | **324, 11 of 11, zero variation** |
| Scatter records: `Material` `PPtr` at `+56`, `Mesh` `PPtr` at `+68` | confirmed within and across bodies |
| Externals-table metadata tail: parses, and lands exactly at `20 + metadataSize` | **39 of 39 / 39 of 39** |
| Files where the metadata end coincides with `dataOffset` | 2 of 39 (so `dataOffset` is *not* the metadata end) |
| Externals entries, whole corpus / distinct `pathName`s | **231 / 20** |
| Distinct `pathName`s naming a file present in the data directory | **20 of 20** |
| Externals entries with `type != 0` / with a non-empty leading `cstring` | 0 of 231 / 0 of 231 |
| Files with `refTypeCount != 0` / non-empty `userInformation` | 0 of 39 / 0 of 39 |
| Per-file `externalsCount` range; files declaring `Library/unity default resources` | 1–11; **39 of 39** |
| Distinct `pathName`s whose `guid` is all-zero in every occurrence | 18 of 20 (the 2 exceptions are the builtin pseudo-files, each with one constant nonzero value) |
| `PPtr`s examined at corpus-validated layouts: null / internal / external | 637 / 263,357 / **13,919** of 277,913 |
| External refs fully resolving, **1-based** (in range, file present, `pathId` present) | **13,919 / 13,919 / 13,919** |
| External refs fully resolving, 0-based (same three checks) | 13,829 / 13,829 / **874** — refuted |
| Files where `max(m_FileID) == externalsCount` (0-based impossible on their own) | 4 (`resources.assets`, `sharedassets0.assets`, `sharedassets2.assets`, `sharedassets7.assets`) |
| External refs whose target `classId` matches the class the source field declares | **13,919 of 13,919** |
| `scriptTypes` entries resolving as a `PPtr` / of those, `classId == 115` (`MonoScript`) | **1250 of 1250 / 1250 of 1250** |
| Files where `scriptTypeCount` == `classId==114` type-entry count | 37 of 39 (the 2 exceptions are `scriptTypeIndex == -1` sentinels, §7.17.4) |
| `MonoBehaviour` type entries whose `scriptTypeIndex` is in range of `scriptTypes` | 1250 of 1252 |
| Distinct external `Material.m_Shader` refs / of those landing on `classId == 48` | **128 / 128** |
| Facility tier prefabs re-accounted with externals decoded (`17` §6's 616) | 33 roots, **578 internal + 37 external + 1 null = 616 of 616**, 0 dangling |
| The 37 external facility meshes: distinct targets / all `classId == 43` | 8 / **8 of 8** |
| Of the 37: engine-builtin primitives vs. ordinary shipped meshes | **4 vs. 33** (refutes `17` §6's `[P]`) |
| Distinct external `Mesh` bytes referenced by the tier prefabs | 364,324 (329,876 from `sharedassets0.assets`, 34,448 builtin) |
| `Material` objects, whole corpus: structural parse / exact byte consumption (`diff = 0`, single bucket) | **1,149 / 1,149**, zero slop |
| `m_TexEnvs` entries: total / null / internal / external | 3,371 / 693 / 2,544 / 134 |
| Non-null `m_TexEnvs` refs resolving at all / to a `Texture`-family class / specifically to `Texture2D` | **2,678 / 2,678 / 2,668** of 2,678 |
| The 10 non-`Texture2D` targets, by class and property name | `Texture2DArray` ×8 (`_AtlasTex`/`_NormalTex`), `Cubemap` ×1 (`_ReflectionTex`), `RenderTexture` ×1 (`_MainTex`) |
| Distinct property names: `m_TexEnvs` / `m_Floats` / `m_Colors` | 76 / 365 / 99, over 3,371 / 18,344 / 4,933 occurrences |
| Property names containing a non-ASCII byte | **0 of 26,648** |
| Most-recurring texture / colour property name | `_MainTex` ×807 in 16 files / `_Color` ×1,100 in 16 files |
| `m_TexEnvs` scale/offset pairs: identity `(1,1)/(0,0)` vs. distinct pairs overall | 3,047 of 3,371; 69 distinct |
| `m_CustomRenderQueue` `-1` sentinel / distinct values | 990 of 1,149 / 11 |
| Sub-blocks empty on **every** instance (the `20` §8 hazard) | **0 of 6** — thinnest is `m_DisabledShaderPasses`, exercised on 1 of 1,149 |
| `m_DoubleSidedGI` distinct values (why it stays `[P]`) | 1 (`false`, 1,149 of 1,149) |
| Material-referenced textures, whole corpus: distinct / re-parse under §7.3 / unknown format | **900 / 900 of 900 / 0** |
| Storage split over those 900: `.resS` / inline / `.resource` / empty | **868 / 17 / 0 / 15** |
| Whole-corpus material-texture footprint: stored / resident | 2,538,175,251 (2,420.6 MiB) / 2,876,462,736 (2,743.2 MiB) |
| Facility cohort: materials / texture refs / distinct textures | 197 / 353 / **178** |
| Facility textures `.resS`-streamed / inline / `.resource` | **178 of 178 / 0 / 0** |
| Facility textures by container | `sharedassets9.assets` 171, `sharedassets0.assets` 7 |
| Facility texture formats | `DXT1` ×84, `DXT5` ×66, `DXT1Crunched` ×28 |
| **Facility texture footprint: stored / resident** | **188,210,076 (179.5 MiB) / 462,884,144 (441.4 MiB)** |
| Of that gap, the share contributed by the 28 crunched textures | 9,140,876 stored → 283,814,944 resident (all of it) |

---

## 10. Tooling

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> header
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> objects [filename]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> names <classId> [name-filter]
dotnet run --project analysis-tools/assetprobe -- <file-or-dir-path> strings <needle>
dotnet run --project analysis-tools/assetprobe -- <file-or-dir-path> correlate <needle>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> texture2d [filename]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> texture2dv <filename> <texture-name>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> fmttally
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> resscheck
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> gameobject [filename]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> components <name-filter>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scriptowners <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scanpptr <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scanpptrpath <classId> <pathId,pathId,...> [onlyRefClassId]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> namesforpaths <pathId,pathId,...>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> monobase
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scriptbases <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> transform
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> walkchildren <name-filter> [maxDepth]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> resolveshaders <pathId,pathId,...>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> shadertally
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> materialdebug [count]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scaledspacechain <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> matprops [filename]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> mattex [facility [container]]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> dxtpeek <filename> <texture-name> [sampleBlocks]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> ancestry <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> customtable <scriptId-hex> [labelDepth] [maxOffset]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> refnames <scriptId-hex> [labelDepth]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> blobprobe <filename> <pathId> [hexBytes]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> blobchannels <filename> <pathId> <dataStart> <stride>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> mapassets <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> refsto <pathId,pathId,...>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> pqsbase [pqs-scriptId-hex]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> objstrings <filename> <pathId> [minLen]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> objrgb <filename> <pathId> [components]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> objfloats <filename> <pathId> <lo> <hi>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> externals [filename]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> extresolve
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> extlookup <filename> <fileId> <pathId,pathId,...>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> extrefs [classId] [filename]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> extmesh <filename> <name-regex>
```

The §7.17 modes, all in `analysis-tools/assetprobe/Externals.cs`:

`externals` prints one file's (or the whole corpus's) script-type count, externals table and `refType`/
`userInformation` fields, together with the landing check against `20 + metadataSize` — it is the mode that
produced §7.17.1's 39-of-39 result and, on its first run with the wrong base, the constant `-4` that located
the base. `extresolve` is the closure oracle: it indexes every file by **metadata prefix only** (so the 552 MB
file participates without being read whole 39 times), walks every `PPtr` reachable from a corpus-validated
layout, and scores **both** indexing bases side by side rather than assuming one — plus the class-agreement and
`scriptTypes` checks. Printing both bases in one run is the point; a mode that implemented only the right
answer could not have produced §7.17.2's refutation table. `extlookup` answers a single question by hand —
"what does `m_FileID` *N* name in this file, and what do these `pathId`s name over there" — which is how
§7.17.5's two rows were read. `extrefs` enumerates every external reference of one source class corpus-wide,
deduplicated with occurrence counts, and is what produced §7.17.7's 128-of-128 shader figure. `extmesh` walks
the scene-root subtrees matching a name regex and re-runs `17` §6's `MeshFilter` accounting with the externals
resolved — it exists rather than extending `facilitytally` because that mode reports the *disposition* of an
unresolved `m_Mesh` but cannot name it, which is exactly the gap §7.17.6 closes.

The §7.18 modes, and why they are two modes rather than one: `matprops` runs the whole of §7.18.1–§7.18.4 in
one pass — the slop histogram with **every** bucket printed rather than a pass/fail count (`20` §2's
treatment), the empty-sub-block census that is the only way to see the `20` §8 hazard, the property-name
recurrence tallies with per-name file counts, and the class-agreement oracle, which prints each non-`Texture2D`
target **individually with its property name and owning material** so a reader can judge whether "not class
28" means a misread or a `Texture` subclass — reporting those ten as a bare residual would have hidden the
section's strongest evidence. `mattex` is separate because it is a *census*, not a validation: it resolves
each `m_TexEnvs` reference through §7.17, classifies the target under §7.3/§7.4, and reports storage
mechanism, container, format, dimensions and both byte totals, with `facility` restricting the scope to the
tier-prefab cohort. It reports **stored and resident bytes separately** rather than one "size", because for
the crunched formats those differ by 31× and a loader budgeting from the wrong one is wrong by 275 MB on the
facility cohort alone. Neither mode writes a byte of pixel data anywhere.

The §7.13–§7.15 modes, and why each exists rather than extending an older one:

`ancestry` is the prerequisite for everything in §7.14 — it walks `Transform.m_Father` (§7.9) up from each
instance of a `scriptId` to print the ancestor `GameObject` name chain, which is the only way to say which
*body* a node named `_Height` or `Scatter` belongs to. `scriptowners` cannot: it reports the owning
`GameObject`, which for these components is never named after the body. `customtable` prints one column per
instance and one row per 4-byte offset, showing hex/`i32`/`f32`/`f64` side by side, with columns labelled by
body — this is what makes a shared field visible as a constant column and a per-body field as a varying one, in
one screen, and it is how §7.14's header was found. `refnames` is `scanpptr` plus two things it lacked: the
referenced object's own `m_Name`, and a body label on the source instance. `blobprobe` characterises one large
unknown payload, and its central feature is the **exact-fit oracle** — it tests every small offset for an
`int32` that, read as an array length times a candidate element size, consumes the object precisely; that is
what turned a 100 MB blob into a decoded header in one run. `blobchannels` profiles an interleaved payload's
per-channel value distributions and counts distinct tuples over every texel, which is the statistic that
separates an index map from an image (§7.13.3). `mapassets` runs §7.13.1's four-way validation table.
`refsto` is the **reverse** reference lookup — given asset `pathId`s, which components point at them, at what
offset — and its absence is precisely why §7.10's forward-only sweep drew a false negative. `pqsbase` walks
every PQS descendant to validate §7.14.1's header corpus-wide, and reports the components it *excludes* from
the cohort rather than silently dropping them. `objstrings` and `objrgb` read a single object by the two
properties that survive variable-length records — aligned-string offsets and `float32` runs constrained to
`[0,1]` — which is what a fixed-offset table cannot do (§7.15). `objfloats` dumps one instance's fields over an
offset range with `i32`/`f32`/`f64` in parallel, so a `float32` that is really the low half of a `double` is
visible as such; it is the mode that decoded the atmosphere block in `16-atmosphere-data.md`.

`objects` runs the full corpus-validation table in §6 when no filename is given. `names` is the §7 technique.
`texture2d` runs the §7.3 corpus-validation table when no filename is given, or prints one file's decoded
fields when given one. `texture2dv` prints every field of one named texture in one file, annotated with its
byte offset — the mode used to read the raw bytes during the §7.3 correction. `fmttally` counts occurrences of
each `m_TextureFormat` value in the corpus (used to prioritise which formats §7.4's size formula needs to
cover). `resscheck` runs the §7.4 `.resS`/`.resource` validation table. `gameobject` runs the §7.5
corpus-validation table when no filename is given, or prints one file's decoded `GameObject`s when given one.
`components` is the §7.5/§7.6 search tool: finds `GameObject`s whose `m_Name` contains the given filter
and lists each attached component's resolved class name, byte size, and (for `MonoBehaviour`) `scriptId`.
`scriptowners` is §7.6's reverse-lookup tool: given a `scriptId`, finds every instance corpus-wide and the name
of whichever `GameObject` owns it. `scanpptr` is §7.7's blind byte-pattern scan: given a `scriptId`, tries
every 4-byte-aligned offset inside each instance as a `PPtr` and reports which offsets resolve to a real
object, grouped by recurrence. `scanpptrpath` is the same scan restricted to specific `pathId`s of a given
`classId` (used to check what a `Material` a `PQS` instance references in turn points at) and optionally
filtered to a specific referenced `classId`. `namesforpaths` resolves `Texture2D` names for a list of `pathId`s
(note `pathId`s are per-file, §5 — pass a single-file corpus if collisions across files matter). `monobase`
runs §7.8's corpus-wide validation table across every `MonoBehaviour` in the corpus. `scriptbases` prints,
for every instance of a given `scriptId`, the base-field decode and the byte offset where that script's own
custom data begins (`customDataStart`) — the starting point for decoding a game-authored `MonoBehaviour`'s
own fields. `transform` runs §7.9's corpus-validation table. `walkchildren` is §7.10's hierarchy-walk tool:
finds every `GameObject` whose name matches the filter, then recursively prints its `Transform` descendants
(name and attached components, with `scriptId`+size for each `MonoBehaviour`) up to `maxDepth` — the tool that
found `_HeightNoise`/`_Height` and confirmed no `Texture2D` reference exists anywhere under them.
`resolveshaders` is §7.11's tool: given a list of `Material` `pathId`s, prints each one's `m_Name` and its
`m_Shader`'s resolved `pathId` (or resolved name, when the shader happens to be a simple enough case for the
naive read to work — not guaranteed, see §7.11's caveat). `shadertally` counts every distinct resolved shader
across the whole corpus (mostly returns `<unresolved>`/`<external>` for the reason §7.11 explains — most
materials reference a shader in a *different* file via the `SerializedFile` externals table, which this tool
does not decode). `materialdebug` prints the raw `m_Shader` `PPtr` and its resolved `classId` for the first N
`Material` objects found — the diagnostic used to discover the `Shader`-layout mismatch in §7.11.
`scaledspacechain` is §7.12's single-pass, cross-reference-proof tool: for every owner of a given scriptId,
independently re-derives that owner's `GameObject`, its `MeshRenderer`, that `MeshRenderer`'s `Material` (any
offset, reported even when external), and that `Material`'s `Texture2D` — printing the owner name at every
hop specifically so separate command outputs never need to be matched up by hand again. `dxtpeek` is a
minimal `DXT5` block-endpoint decoder (§7.12) — not a full per-pixel decoder, just enough to sample a handful
of blocks' average colour and check whether a texture's channels move together (diffuse-like) or one channel
is pinned while others vary independently (packed/normal-map-like); does not handle `BC7` or other formats.
`typewalk`/`typeraw` are the diagnostic modes used to derive §4's layout and are mainly useful for
debugging a new file that doesn't tile correctly.
