# Archives and Audio

**Status:** draft 2 — **new in draft 2: §2 is rewritten.** Draft 1's §2 described only the 86 *loose* audio
files under `GameData` and, read as a statement about the game's audio, was wrong by a factor of three; the
correction and its failure mode are recorded in place in §2.1. §2.2 specifies where the other **187** clips
actually live: FMOD **FSB5** banks inside six `.resource` blobs, one single-sample bank per clip, reached by
the `AudioClip` pointer `14` §7.20 decodes. Corpus-validated at zero anomalies — **187 of 187** pointers
landing exactly on an `FSB5` magic, **187 of 187** banks tiling their own declared extent, and **0 unclaimed
and 0 overlapping bytes across all six blobs (190,382,560 bytes)**, cross-confirmed by an independent
magic scan that finds the same 187 banks and the same **114 PCM16 / 73 Vorbis** split. Audio *decode*: PCM16 is plain; Vorbis decodes through the setup-header table in the install's player library (§2.2.9, plan 399; §2.2.7 records what was out of scope in draft 2). §1 is unchanged from draft 1: both container formats identified and
characterised, neither requiring an original specification.
**Derived from:** the shipped binaries only — `GameData/**/*.ksp`, `GameData/**/*.wav`, `*.ogg` for §1 and
§2.1; for §2.2, all 187 `AudioClip` objects across the 39 `KSP_x64_Data/` `SerializedFile`s (the corpus `14`
defines) and the six `.resource` blobs they point at, reference install, Steam build `03190`.
**Deliberately not consulted:** the game's own loaders.

Confidence labels as in `04-specification-standard.md`.

---

## 1. `.ksp` archives are Unity AssetBundles **[C]**

The extension is proprietary; the container is not. Every `.ksp` file begins with the ASCII signature
`UnityFS`, followed by a format revision, a Unity version string, and `CAB-<hash>` block names — the standard
Unity AssetBundle layout.

```
0x00  "UnityFS"    signature, NUL-terminated
0x08  uint32       format version (6 observed)
      "5.x.x"      minimum player version, NUL-terminated
      "<version>"  the Unity version that produced the bundle, NUL-terminated
      ...          block/directory info, then compressed blocks
      "CAB-…"      internal block naming
```

They carry the in-game encyclopaedia, fonts, and two core content bundles.

### 1.1 Five Unity versions ship simultaneously **[C]**

The producing-version string is not uniform. Across the ~240 bundles in a stock install:

| Producing Unity version | Rough share |
|---|---|
| 2019.2.2f1 | the large majority |
| 2019.4.18f1 | a handful, including two core bundles |
| 2017.1.1p4 | a group of encyclopaedia pages |
| 2017.1.3p1 | two expansion pages |
| **5.4.0p4** | the effects bundle — far older than the rest |

This matters more than it looks. **AssetBundles are version-sensitive**, and a bundle produced by Unity 5.4
is not loadable by a modern engine's `AssetBundle` API. So the convenient option — running on Unity and
letting the engine load these directly — **does not work across this range**, and cannot be made to work by
choosing a different engine version.

> **Corrected 2026-10-13 (`27` §2.1, §6.1).** The paragraph above was reasoned from version strings, not tested,
> and it overstated the case. In Unity 6000.3.21f1 the **2019.x** core bundle loads with the ordinary
> `AssetBundle.LoadFromFile` and its 19 shaders render correctly. The 5.4 effects bundle also *loads*, but its
> contents (10 TextMeshPro shaders in the 5.x text form) come back unusable. The true statement is narrower: **the
> 2019-era bundles load directly in a modern engine; the 5.4 one does not yield usable objects.** The error was
> treating "version-sensitive" as "incompatible" without running the load.

### 1.2 Implementation consequence

Two viable routes, and the choice is a real one:

1. **Read the bundles independently.** UnityFS is a documented format with mature open-source readers, and
   the content inside is ordinary serialised Unity objects. This is the route that covers all five versions
   uniformly.
2. **Skip them.** The encyclopaedia is reference material, not gameplay, and fonts are replaceable. What
   cannot be skipped without investigation is the two core bundles and the effects bundle, whose contents
   have not yet been enumerated.

### 1.3 Directory structure, read **[C]**

A bundle-directory reader is committed (`muprobe bundles`). It parses the header, decompresses the
blocks-info block, and lists the contained nodes. **219 of 228 bundles read successfully**; the 9 failures are
an unhandled edge case in the reader, not evidence of a second format.

Two facts fall out immediately:

- **Every bundle compresses its blocks-info with LZ4HC** (`flags & 0x3F == 3`) — 228 of 228. No LZMA anywhere,
  which matters because LZ4 block decompression is about forty lines of code and LZMA is not.
  > **Corrected 2026-10-13 (`27` §3.1).** "No LZMA anywhere" holds for the blocks-info block only. That was the
  > only block this directory reader decompressed, so it was the only one measured. The **data** blocks, which
  > carry the serialised objects, are **LZMA** (compression `1`) in the core bundles, the effects bundle and the
  > encyclopaedia pages. Reading node payloads therefore does need an LZMA decoder.
- **Header integers are big-endian**, unlike every other format in this game. Easy to miss and it makes the
  header read as garbage if assumed little-endian.

Header layout:

```
"UnityFS\0"
uint32  format version (6)
cstring minimum player version ("5.x.x")
cstring producing Unity version
int64   total file size
uint32  compressed blocks-info size
uint32  uncompressed blocks-info size
uint32  flags   — 0x3F compression, 0x40 combined info, 0x80 info at end of file
        blocks-info block (LZ4HC), containing:
          byte[16] hash, block table, then a node table of
          (int64 offset, int64 size, uint32 flags, cstring path)
```

Nodes are named `CAB-<hash>`, optionally paired with a `CAB-<hash>.resS` resource stream carrying raw texture
and audio bytes.

### 1.4 What the non-encyclopaedia bundles hold

| Bundle | Producing Unity | Nodes (uncompressed) |
|---|---|---|
| core | 2019.2.2f1 | serialised file 2.3 MB + resource stream **18.5 MB** |
| fonts | 2019.2.2f1 | 156 KB + 4.3 MB resource stream |
| effects | **5.4.0p4** | 192 KB, no resource stream |
| expansion core | 2019.2.2f1 | 10 KB |

The core bundle is substantial — roughly 21 MB uncompressed, versus 3 MB on disk. That is not incidental
content.

**Still open:** the node payloads are Unity *SerializedFile* objects — a type-tree plus object table — and
reading them needs a further parser well beyond the directory level. So the question "is anything in here
load-bearing for gameplay?" remains genuinely open, but it is now one clearly-scoped parser away rather than
unbounded.

The effects bundle being a Unity 5.4 artefact makes it the oldest asset in the game by a wide margin,
consistent with having been built once and never rebuilt — and its lack of a resource stream suggests small,
simple contents.

### 1.5 Serialized-file version 15 (Unity 5.4) **[C]** (plan 2031)

The node payload of a bundle is a serialized file whose header carries a version number at `0x08`. Across the
install's bundles it takes five values, and the version determines the layout of the object table and the type table.

**Census** (install `KSP-modtest`, every UnityFS container under `GameData`, `docs/analysis-tools/shaderprobe versions`):
260 bundles, **261 serialized nodes**. One bundle (`SquadExpansion/MakingHistory/AssetBundles/makinghistory_scene`,
version 21) holds two nodes, a build-player node and its `sharedAssets` node; the readers take the first, as they did
before. Nodes by version: **15: 6** (all Unity `5.4.0p4`: `KerbalEngineer/AssetBundles/{AssetBundles, images, models, prefabs}`
and the stock `Squad/squadcorefx.ksp` with its `KSPedia` copy), **16: 0**, **17: 12** (2017.1.x), **20: 217** (2019.2.x),
**21: 26** (2019.4.18f1). The four KerbalEngineer bundles are every version 15 mod bundle.

**How it was checked.** (a) The probe reader in `docs/analysis-tools/shaderprobe` reads the metadata of all 261 nodes
and stops exactly at `20 + metadataSize` in every one (`shaderprobe meta`, 261 of 261 [C]). (b) The data reader
(`data/Bundles/BundleFile.cs`) decodes every object of the 260 bundles through its type tree and checks that each
consumes exactly its byte size: **70,561 objects, 0 failures** (`BundleSerializedVersion2031Tests`, install tier) [C].
(c) `app-launcher-icon` (KerbalEngineer's images bundle, a `Texture2D` of format 5) decodes to 38 x 38 RGBA with
more than a tenth of its pixels opaque [C: one texture, the test's own threshold].

**What version 15 changes, against versions 17 to 21:**

| Part | Version 15 | Versions 17 to 21 |
|---|---|---|
| Header (`0x00`–`0x13`), unity version string, target platform, type-tree flag | identical | identical |
| Type entry | `int32 classId`, then `scriptId[16]` **only when classId < 0**, then `oldTypeHash[16]`, then the type tree | `int32 classId`, `byte isStrippedType`, `int16 scriptTypeIndex`, `scriptId[16]` when classId is 114, `oldTypeHash[16]`, type tree |
| Object record (4-aligned) | `int64 pathId`, `uint32 byteStart`, `uint32 byteSize`, `int32 typeClassId`, `int16 classId`, `int16 scriptIndex`, `byte stripped` | `int64 pathId`, `uint32 byteStart`, `uint32 byteSize`, `int32 typeIndex` |
| Type-tree node | 24 bytes (version, level, flags, two string offsets, size, index, meta flag) | 24 bytes (version 17 and 18), 32 bytes from version 19 |
| Metadata tail (scripts, externals, user information) | identical | identical |
| Object body | type-tree decoded, as above | type-tree decoded |

Corrected details, with the reason the first reading was wrong:

- **The object record's `int32` is the type's class id, not an index.** Read as an index it sends a MonoBehaviour to the
  wrong type (its type has a negative class id, `-12` to `-1`, and its script hash). The type is found by class id. In
  all six version 15 files the class ids in a type table are unique (checked per file), so the lookup is unambiguous
  in this corpus. [C for the corpus; a file with two types of one class id would need a rule the corpus does not show.]
- **A MonoBehaviour's class is `int16` 114 in the record, not the type's negative id.** `BundleObject.ClassId` takes
  the record's value, so the `MonoBehaviour` objects read as class 114, as in versions 17 to 21.
- **The script index in the record is not used by the reader.** In the 222 objects of the five files read in detail (the
  four KerbalEngineer bundles and the stock `squadcorefx.ksp`), all 148 non-MonoBehaviour objects carry `-1` and all 74
  MonoBehaviours carry 0 to 12; the type entries all carry script index 0 in this version. [C: the values; what the index
  names is `[H]`.]
- **The stripped byte is 0 in all 222 of those objects**; the reader reads and ignores it. [C]

Versions 16 has no sample in the install and stays refused (`[H]` for its layout: it would combine the two).

**Not a version problem: FAR's `CountPixels`.** FAR's `farshaders_windows.far` is version 21 (2019.4.18f1) and reads
(6 objects). Its `CountPixels` is a **`ComputeShader`** (class 72, container key `countpixels`), which the native host's
bundle object switch (`modhost/Runtime/BundlePrefabs.cs`, `Resolve`) does not make, so `AssetBundle.LoadAsset` returns
null. That is a host gap, recorded in `docs/plans/known-bugs.md`, not fixed by plan 2031.

---

## 2. Audio

Audio ships in **two entirely separate ways**, and draft 1 of this document described only the first of them.
§2.1 is that content, unchanged and still correct within its scope; §2.2 onward is the other way, which
carries the overwhelming majority of the game's audio and is a different format.

### 2.1 Loose `GameData` audio is standard **[C]**

| Format | Files |
|---|---|
| `.wav` | 85 |
| `.ogg` | 1 |

Sampled WAV header:

```
RIFF … WAVE
fmt   : PCM (format 1), 2 channels, 48000 Hz, 24-bit, block align 6
data  : uncompressed samples
```

Uncompressed 24-bit stereo PCM at 48 kHz. Nothing unusual, no proprietary wrapper, no custom chunk. Any
standard decoder handles both formats.

The single `.ogg` is worth noting only so a loader does not assume `.wav` universally from the `AUDIO/clip`
key described in `01`.

**Correction to draft 1's scope, recorded per `04` §5.** Draft 1's heading was "Audio is standard" and the
section said nothing about scope. Read as a statement about the game's audio it is **wrong**, and the reason
the earlier reasoning failed is worth naming: the census that produced the table above globbed
`GameData/**/*.wav` and `*.ogg`, and audio that is neither a `.wav` nor an `.ogg` nor under `GameData` was
invisible to it by construction. **86 loose files against 187 embedded clips** — the loose files are the
minority, and none of the music, the ambiences or the voice lines is among them. What follows is the rest.

### 2.2 Most audio is FMOD FSB5 banks inside the `.resource` blobs **[C]**

The main body of the game's audio is not in `GameData` at all. It is `AudioClip` objects in the
`SerializedFile`s under `KSP_x64_Data/` (`14` §7.20), each carrying a `(source, offset, size)` pointer into a
sibling `.resource` blob — the audio analogue of the `.resS` texture streaming `14` §7.3/§7.4 specifies.

**The blobs are not one big audio stream.** Each `AudioClip`'s pointer lands on a **complete, self-contained
FMOD FSB5 bank holding exactly one sample**, and the blob is nothing but those banks laid end to end. That
was a hypothesis when this work started and is now measured: **187 of 187** pointers land exactly on an
`FSB5` signature, **187 of 187** banks declare `numSamples == 1`, and the banks tile their blobs with **zero
unclaimed and zero overlapping bytes** (§2.2.5).

Six blobs are referenced, one per `.assets` file that contains clips (`14` §7.20.6):

| Blob | Length | Clips |
|---|---|---|
| `sharedassets0.resource` | 119,044,416 | 108 |
| `sharedassets9.resource` | 55,960,960 | 57 |
| `resources.resource` | 5,563,264 | 4 |
| `sharedassets5.resource` | 5,529,152 | 9 |
| `sharedassets7.resource` | 4,180,896 | 4 |
| `sharedassets6.resource` | 103,872 | 5 |

**Provenance.** FSB5 is FMOD's own container, a third-party format like `UnityFS` in §1 and Unity's
`SerializedFile` in `14` §1 — so the public description of its header and sample-header bitfield was a
legitimate starting hypothesis, and nothing more than that until this corpus confirmed each field. The
original game's code was not consulted. Every number below comes from `assetprobe`'s `audiores` mode
(`14` §7.20.8).

### 2.2.1 Bank header **[C]**

All integers little-endian. `dataSize`, `sampleHeadersSize` and `nameTableSize` are the three that must tile
the bank, which is what makes this layout checkable without reading a single payload byte.

```
0x00  char[4]   "FSB5"          magic
0x04  uint32    version         1 on 187 of 187
0x08  uint32    numSamples      1 on 187 of 187
0x0C  uint32    sampleHeadersSize
0x10  uint32    nameTableSize   0 on 187 of 187
0x14  uint32    dataSize
0x18  uint32    mode            the codec enum, §2.2.4
0x1C  byte[8]   zero
0x24  byte[16]  hash
0x34  byte[8]   reserved
0x3C                            sample headers begin here when version == 1
                                (version 0 inserts a further uint32, putting them at 0x40 --
                                 not exercised by this corpus, 0 of 187)
      byte[sampleHeadersSize]   sample headers, §2.2.2
      byte[nameTableSize]       name table, §2.2.3
      byte[dataSize]            sample payload
```

So `headerSize = 0x3C + sampleHeadersSize + nameTableSize`, and the bank's total extent is
`headerSize + dataSize`.

### 2.2.2 Sample header: a 64-bit bitfield, then an optional chunk chain **[C]**

Each sample begins with one little-endian `uint64`:

| Bits | Field |
|---|---|
| 0 | `hasExtraChunks` |
| 1–4 | frequency **index** into the table below |
| 5–6 | channel count **minus one** |
| 7–33 | data offset within the payload section, **in units of 32 bytes** |
| 34–63 | sample count (frames, not bytes) |

Frequency index table, as exercised: `2` = 11000, `5` = 22050, `8` = 44100, `9` = 48000. Index `0` means
"not in the table" and the real rate arrives in a `FREQUENCY` extra chunk — 2 of 187 clips, both 11025 Hz,
which is exactly the rate the 4-bit table cannot express. **That is the detail that proves the bit split**:
the two clips whose `m_Frequency` is not a table entry are precisely the two carrying the override chunk, and
nothing about a mis-read bitfield would arrange that.

When bit 0 is set, a chain of extra chunks follows, each a little-endian `uint32` header then its payload:

| Bits | Field |
|---|---|
| 0 | `hasMoreChunks` |
| 1–24 | chunk size in bytes, payload only |
| 25–31 | chunk type |

Chunk types present, counted over 187 clips: **type 11** (Vorbis setup/seek data) ×73 — one per Vorbis clip,
no exceptions; **type 4** ×7; **type 5** ×2; **type 2** (`FREQUENCY`) ×2. Types 4 and 5 are `[H]` as to
meaning; they are consumed by size and skipped, and doing so costs nothing because §2.2.5's tiling holds.

### 2.2.3 Name table **[C], and it is a clean negative**

`nameTableSize == 0` on **187 of 187**. The banks carry no sample names at all: a clip's name lives only in
the `SerializedFile`'s `m_Name` (`14` §7.20.1), and the blob is anonymous. A reader that expects to identify
a bank by its internal name will find nothing — the `AudioClip` object is the only index into the blob.

### 2.2.4 The codec enum, and the codec split **[C]**

`mode` is FMOD's published codec enum. **Exactly two values occur**, and the tally below is built by walking
`AudioClip` pointers, not by scanning for the magic:

| `mode` | Codec | Clips | `AudioClip.m_CompressionFormat` |
|---|---|---|---|
| `2` | PCM16 | **114** | `0` on 114 of 114 |
| `15` | Vorbis | **73** | `1` on 73 of 73 |

The pairing is exact in both directions with no cross-case, which is `14` §7.20.4's fourth agreement row.

**Correction to a preliminary count, per `04` §5.** A first pass estimated the split at roughly 61 Vorbis and
51 PCM16 by scanning two blobs for the `FSB5` magic behind a sanity gate. Both halves of that were wrong, and
for the same reason: **it looked at two of the six blobs**, so its denominator was 112 where the real one is
187. The scan *technique* was sound — §2.2.5 shows it produces no false positives at all here — but a scan
can only count what it is pointed at, and pointing it at a directory listing's two largest files is a
judgement call the pointer walk does not have to make.

Broadly, PCM16 carries short effects and voice lines and Vorbis carries music and long ambiences, consistent
with the length distribution in `14` §7.20.6 (`0.031 s` to `341 s`).

### 2.2.5 Blob coverage, and the independent magic scan **[C]**

The strongest structural result here. Take every `AudioClip`'s `(offset, size)`, sort by offset, and walk:

| Blob | Length | Clips | Covered | **Unclaimed** | **Overlapping** |
|---|---|---|---|---|---|
| `resources.resource` | 5,563,264 | 4 | 5,563,264 | **0** | **0** |
| `sharedassets0.resource` | 119,044,416 | 108 | 119,044,416 | **0** | **0** |
| `sharedassets5.resource` | 5,529,152 | 9 | 5,529,152 | **0** | **0** |
| `sharedassets6.resource` | 103,872 | 5 | 103,872 | **0** | **0** |
| `sharedassets7.resource` | 4,180,896 | 4 | 4,180,896 | **0** | **0** |
| `sharedassets9.resource` | 55,960,960 | 57 | 55,960,960 | **0** | **0** |

**Every byte of all six blobs is claimed by exactly one clip**, 190,382,560 bytes in total. Not "mostly
covered with a small remainder" — zero remainder, zero double-claim, no padding between banks. This is the
acceptance bar `04` §3 asks for and it settles the one-bank-per-clip hypothesis outright: there is no room in
the blob for anything else to be there.

A second, independent census confirms it from the other direction. Scanning each blob byte by byte for the
four-byte `FSB5` magic, with **no** sanity gate of any kind, finds:

| Blob | Raw magic hits | Clips pointing into it |
|---|---|---|
| `resources.resource` | 4 | 4 |
| `sharedassets0.resource` | 108 | 108 |
| `sharedassets5.resource` | 9 | 9 |
| `sharedassets6.resource` | 5 | 5 |
| `sharedassets7.resource` | 4 | 4 |
| `sharedassets9.resource` | 57 | 57 |

**187 and 187**, and the per-blob codec tallies match the pointer walk exactly (73 Vorbis / 114 PCM16 either
way). Zero false positives — the string `FSB5` never occurs inside compressed or PCM payload anywhere in
190 MB — and zero banks missed. Two methods that share no code agreeing on every blob is the falsification
test this section rests on.

### 2.2.6 Bank self-consistency, and what the arithmetic does and does not close **[C for the tiling; [P] for the payload padding rule]**

| Check, 187 banks | Result |
|---|---|
| `headerSize + dataSize` == the `AudioClip`'s declared `m_Size` | **187 of 187** |
| `headerSize` is a multiple of 32 | **187 of 187** |
| `dataSize` is a multiple of 32 | **187 of 187** |
| Bytes actually walked in the sample-header block, residue against `sampleHeadersSize` | in `[0, 32)` on **187 of 187** |

The header region is padded so the payload starts 32-byte aligned; the residue table is the padding, and it
is never large enough to hide a field. The sample-header walk therefore consumes the block exactly, up to
that alignment.

**One thing is measured and not closed.** For PCM16 the payload size is predictable — `numSamples × channels
× 2` — and the comparison against `dataSize` gives a two-bucket histogram: `dataSize` equals that value
rounded up to a multiple of 32 on **4 of 114**, and that value **plus a further 32 bytes** on **110 of 114**.
So the audio byte count is right to within one 32-byte block on every PCM clip, which is what makes the
field identification safe, but the exact padding rule is not a single expression — the obvious candidate
("round up to the next strictly greater multiple of 32") fits only **80 of 114**. Recorded as an open
question rather than rounded away, per `05`; it is padding, so nothing structural depends on it.

### 2.2.7 Out of scope: decoding

**Audio decode is not attempted and is not reverse-engineering that this project needs to do.** PCM16 is
plain interleaved 16-bit little-endian PCM and any standard path handles it. **FSB Vorbis is different**: the
payload does not carry standard Vorbis identification, comment and setup headers — it references a stripped,
shared codebook held outside the bank — so an off-the-shelf Vorbis decoder cannot open it, and reconstructing
those headers is a distinct and much larger task than anything in this document. What is established here is
where each clip's bytes are, how many there are, at what rate and in how many channels, and which of the two
codecs applies. That is the container work; the codec work is separate and unstarted.

> **Superseded by §2.2.9 (plan 399): the Vorbis banks decode.** What follows is what plan 315 did before that.
>
> **What the implementation does about it (plan 315, 2026-10-16).** `data/Audio` decodes loose `.wav` files (16/24/32-bit integer, 32/64-bit float) and the embedded PCM16 banks (114 clips; checked against the loose copy of `sound_decoupler_fire`: same frames, max sample difference 0). The 73 Vorbis banks are reported and not played, except that two engine-loop names resolve to loose clips as a project-chosen stand-in. The cost is audible: every engine ignition, shutdown and flameout voice, both jet loops and the ion engine are Vorbis. Decoding them is open question 4 below and the largest gap in the sound of the engine.

No audio has been extracted, written to disk, or reproduced in this document, per `CONTRIBUTING.md` §1's
"no game data redistributed, ever". The analysis tool prints counts and clip names only (`14` §7.20.8).

### 2.2.9 Vorbis banks: setup headers and decoding (plan 399) **[C]**

Plan 399 settles what §2.2.7 left open. **All 73 Vorbis banks (71 clips by name, two names occur in two files) decode**, each to its bank's declared frame count (`AudioTests.EveryEmbeddedVorbisClipDecodesToItsDeclaredLength`: 71 of 71, all audible, every one with blocksizes 256 and 2048). Derived from the bytes of the shipped files and from the public Ogg and Vorbis format specifications; no code was read.

**The bank.** The Vorbis payload is a run of audio packets, each a little-endian `uint16` size and then that many bytes (a zero size or the end of the payload ends it). These are ordinary Vorbis audio packets. What a standard decoder also needs, the identification, comment and setup headers, is not in the bank. The identification header is rebuilt from what the bank states: channel count and rate from the sample header, and blocksize exponents 8 and 11 (256 and 2048 samples), the one pair that makes the decoded length equal the bank's frame count on 71 of 71 clips (seven other pairs are tried after it and none was needed). The comment header is empty.

**The setup header.** Extra chunk type 11 (§2.2.2) starts with a `uint32` that is the **CRC-32** (the reflected polynomial 0xEDB88320, the zlib one) of the setup header packet the bank needs; 22 distinct values over the 73 banks. The install's player library (`UnityPlayer.dll`, a PE32+ image) carries a table of 32-byte little-endian records, 191 of them, found at 8-byte alignment by their shape:

| Offset | Field |
|---|---|
| 0 | `uint64` image address A |
| 8 | `uint32` size S of the setup header, bytes |
| 12 | `uint32` CRC-32 of that header |
| 16 | `uint64` image address B, 0 for a whole header |
| 24 | `uint32` size of the part at B |
| 28 | `uint32` k |

An address is the image base plus a relative address; the bytes are in the section that holds it. **31 records are whole**: the header is the S bytes at A (they begin `05 "vorbis"`), and their CRC-32 equals field 12. **160 are stripped**: the header is the S bytes starting at B, with the k bytes at offset (size of the part at B) replaced by the k bytes at A. The bytes at B are a standard header's codebook section (the codebook count and `BCV` codebooks, with a placeholder floor, residue, mapping and mode block after it), and the bytes that follow the part at B in the image are the real floor, residue, mapping and mode data; k is 1 to 33. All 160 rebuilt headers hash to their stored CRC-32, so the rebuild is confirmed, not guessed: **191 of 191 records verify, and all 22 setup ids the banks name are in the table.** (How it was found: no contiguous slice of the image hashes to a stripped record's CRC-32, but the S bytes from B do once the byte at offset 2148 of the first record is changed to the byte at A, which a single-byte patch search showed; the other 159 records then verified without exception.)

**Decoding.** The rebuilt header, the identification header and the packets are written into an in-memory Ogg stream (one page per audio packet, the last page's granule position the bank's frame count) and read by NVorbis (MIT licence, a public Ogg and Vorbis decoder, compatible with Apache-2.0). Nothing is written to disk and no header byte is kept in this repository: the table is read from the player's own file at run time (`data/Audio/FsbVorbis.cs`, `SetupHeaderTable`). A loose `.ogg` (`editorLoop01.ogg`) goes through the same reader.

**Negative results.** A stripped record's A is not a header (several records' A pointers are consecutive bytes of one small array, which is why it is the patch); the 33 `05 "vorbis"` runs in the image are the whole headers and the codebook parts, not all the setups.

### 2.2.8 Open questions

1. **The PCM16 payload padding rule** (§2.2.6): two buckets, no single expression fits. Would be settled by
   more PCM16 banks — this corpus has 114 — or by an FSB5 writer's behaviour, which is a behavioural
   question about FMOD's tool, not about the game.
2. **Extra-chunk types 4 and 5** (§2.2.2), 7 and 2 occurrences. Skipped by declared size with no ill effect;
   identifying them needs a bank that exercises them more, or codec-level work this document does not do.
3. **Whether a bank can hold more than one sample.** `numSamples == 1` on 187 of 187, so the multi-sample
   branch of §2.2.2's header chain is untested here. A reader should implement it — it is a loop either way —
   but cannot validate it against this corpus.
4. ~~**Vorbis setup-header reconstruction** (§2.2.7).~~ **Closed by plan 399, §2.2.9:** 191 of 191 setup records rebuilt and verified, 71 of 71 clips decode.

---

## 3. `.loadmeta` is the configuration container **[C]**

Craft metadata sidecar files use the format specified in `01`, with no variation:

```
shipName = Unfinished Contract Sat 1
description =
version = 1.11.0
partCount = 11
partNames = HECS2.ProbeCore
partNames = solarPanels4
...
partModules = ModuleDataTransmitter
partModules = ModuleCommand
...
saveMD5 =
lastWriteTime = 637410587514450307
```

It exercises two properties `01` calls out as easy to get wrong: **empty values** (`description`, `saveMD5`)
and **repeated keys as sequences** (`partNames`, `partModules`). Everything is at file scope — no nodes at
all — so this is the simplest possible instance of the container.

`lastWriteTime` is a .NET tick count (100-nanosecond intervals since 0001-01-01), worth recording because a
writer must reproduce that convention rather than a Unix timestamp.

---

## 4. Consolidated status of every shipped format

| Format | Kind | Status |
|---|---|---|
| `.cfg` | text container | specified — `01` |
| `.craft` | text container | same format — `01` §10 |
| `.sfs` | text container | same format — `01` §10 |
| `.loadmeta` | text container | same format — §3 |
| `.mu` | binary model | 96.2% — `02` |
| `.mbm` | texture | specified — `03` §2 |
| `.dds`, `.png` | texture | standard — `03` |
| `.wav`, `.ogg` | audio, loose in `GameData` | standard — §2.1 (86 files) |
| `.resource` | audio, FMOD FSB5 banks | specified — §2.2; 187 clips, 6 blobs, zero unclaimed bytes; decode out of scope |
| `.ksp` | Unity AssetBundle | identified, contents not enumerated — §1 |

**Every text format in the game is one format.** That was not obvious at the outset and is the single most
useful structural fact in this specification set: one parser, validated at zero anomalies across 1,048 files
of game data, vessels, saves and metadata, covers all of it.
