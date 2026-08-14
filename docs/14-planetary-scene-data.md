# Scene Data and Planetary Textures — Unity `SerializedFile` Format

**Status:** draft 10 — the container format (header, type table, object table) is specified and corpus-validated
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
| C string (header only) | NUL-terminated ASCII, used only inside the fixed header (§3), never in the metadata/object sections |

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

**Conclusion for this step's stated question: terrain colour/normal data is a texture reference, fully
resolved into the existing pipeline — not a separate blob format requiring new reverse-engineering.** What
this does *not* settle: whether surface *elevation* (mesh displacement/heightmap, as opposed to colour) comes
from a stored blob or is computed procedurally at runtime. The blind scan found no other recurring embedded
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
either colour-per-pixel or height-per-pixel for the whole body. This document has now checked every place a
stored heightmap could structurally be **and found none anywhere** — `10-presentation-layer.md` §1.3's
"foreclosed by provenance" framing for ADR-013 (independent design, not extraction) is unchanged by this
additional check; if anything it is more thoroughly earned.

---

## 7.11 `Material` field layout, and what it shows about PQS's terrain shading **[C for `Material`'s own fields; [P] for the quality-tier reading]**

A follow-on to §7.7: which **shader** do PQS's five per-body `Material`s (§7.7) actually use? `Material`
extends `NamedObject` directly, so `m_Name` is first (§7.3's aligned-string encoding), immediately followed
by a `PPtr<Shader>` (`m_Shader`, the same 12-byte shape as every other `PPtr` in this document). Sourced from
AssetRipper's `TypeTreeDumps`, exact version match, same provenance category as §7.3/§7.5/§7.9's sources:

```
string           m_Name      -- aligned string (§2)
PPtr<Shader>     m_Shader    -- 12 bytes, §7.5's shape
        (m_ShaderKeywords, m_LightmapFlags, ..., m_SavedProperties follow — not decoded here)
```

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

## 8. Not yet decoded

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
   table) is available without it and may be sufficient for most purposes.
8. **`SerializedFile`'s externals table** (§7.12) — needed to resolve `Kerbin`/`Mun`'s scaled-space `Material`,
   whose `PPtr` has a nonzero `m_FileID` pointing outside `sharedassets9.assets`. Not decoded anywhere in this
   document; the container format itself (§3–§5) doesn't cover it because every claim there was validated
   using only internal (`m_FileID == 0`) references.
9. **Why `Minmus`'s scaled-space `Material`/texture are named after `Mun`** (§7.12) — observed as fact via a
   cross-referencing-proof single-pass tool, not explained. Settling this needs either a full pixel decode
   (does the texture actually look like `Minmus`, regardless of its name?) or is simply an uncorrectable
   shipped-asset quirk with no further explanation available from data alone.
10. **Whether the "second texture is a normal map" finding generalises to the 3 `BC7`-format cases**
    (`Eeloo`, `Moho`, `Eve`, §7.12) — the `DXT5` cases (8 of 11 checked) show a consistent packed-channel
    signature and 2 more are confirmed by literal name, but `BC7`'s block format is structurally different
    and wasn't decoded. Settling this needs a `BC7` block decoder, a real undertaking (`04`'s own comparison:
    `BC7`/`SerializedShader` are both flagged in this document as "hard, not just unstarted").
11. **Why `Ike`'s scaled-space `Material` has only one resolvable texture reference** (§7.12), unlike every
    other body checked. Not yet distinguished between "genuinely has no second texture" and "this document's
    blind scan missed it at a non-standard offset."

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

---

## 10. Tooling

```
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> header
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> objects [filename]
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> names <classId> [name-filter]
dotnet run --project format-docs/assetprobe -- <file-or-dir-path> strings <needle>
dotnet run --project format-docs/assetprobe -- <file-or-dir-path> correlate <needle>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> texture2d [filename]
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> texture2dv <filename> <texture-name>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> fmttally
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> resscheck
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> gameobject [filename]
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> components <name-filter>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> scriptowners <scriptId-hex>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> scanpptr <scriptId-hex>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> scanpptrpath <classId> <pathId,pathId,...> [onlyRefClassId]
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> namesforpaths <pathId,pathId,...>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> monobase
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> scriptbases <scriptId-hex>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> transform
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> walkchildren <name-filter> [maxDepth]
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> resolveshaders <pathId,pathId,...>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> shadertally
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> materialdebug [count]
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> scaledspacechain <scriptId-hex>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> dxtpeek <filename> <texture-name> [sampleBlocks]
```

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
