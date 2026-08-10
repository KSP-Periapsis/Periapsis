# Scene Data and Planetary Textures — Unity `SerializedFile` Format

**Status:** draft 1 — the container format (header, type table, object table) is specified and corpus-validated
at zero anomalies. Locating the *compiled celestial-body/PQS component data* inside the object graph is not
yet done; locating body-surface and scaled-space *textures* by name is done and several candidate files are
identified. Reading actual texture pixel data (the external `.resS`/`.resource` streams) is not attempted.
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

## 8. Not yet decoded

1. **Compiled `CelestialBody`/PQS component data.** Nothing in this document identifies which `MonoBehaviour`
   objects carry per-body physical/orbital parameters, or what those objects' `scriptId` hashes are. The
   natural next step is applying §7's `NamedObject`-reading technique to `classId == 1` (`GameObject`) to find
   objects literally named after a body, then inspecting whichever `MonoBehaviour` components attach to them
   — but that has not been done.
2. **Reading actual pixel data.** Texture2D's own serialised fields beyond `m_Name` (width, height, format,
   and a `StreamingInfo` reference — externally-stored data's path/offset/size into a `.resS`/`.resource`
   file) are undecoded. `enableTypeTree = false` (§3) means there is no embedded schema to lean on; the field
   layout would have to come from Unity's own public `Texture2D` serialization layout for 2019.4.18f1,
   applied the same way §4 already treats class IDs as `[P]` public information, then validated against this
   corpus the same way everything else in this document was.
3. **Class IDs without a confirmed name** (§4's table) — plausible from public documentation, not
   independently checked against this corpus's own content.
4. **Whether `SerializedFile` inside a decompressed `UnityFS` bundle (`08` §1.4) uses the identical header/
   type-table/object-table layout documented here.** Very likely, since it's the same underlying format, but
   not directly tested — the two `08` bundles most likely to matter (core, effects) haven't been decompressed
   and probed with this document's parser.
5. **Whether any header field can legitimately be big-endian** (§2) — every file in this corpus has
   `endianness = 0`; a build with the flag set has not been observed here.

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

---

## 10. Tooling

```
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> header
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> objects [filename]
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> names <classId> [name-filter]
dotnet run --project format-docs/assetprobe -- <file-or-dir-path> strings <needle>
dotnet run --project format-docs/assetprobe -- <file-or-dir-path> correlate <needle>
```

`objects` runs the full corpus-validation table in §6 when no filename is given. `names` is the §7 technique.
`typewalk`/`typeraw` are the diagnostic modes used to derive §4's layout and are mainly useful for debugging a
new file that doesn't tile correctly.
