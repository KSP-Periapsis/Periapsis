# Archives and Audio

**Status:** draft 1 — both formats identified and characterised. Neither requires an original specification;
what follows records which variants and versions actually ship, since that is what constrains an
implementation.
**Derived from:** the shipped binaries only (`GameData/**/*.ksp`, `GameData/**/*.wav`, `*.ogg`).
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

---

## 2. Audio is standard **[C]**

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
| `.wav`, `.ogg` | audio | standard — §2 |
| `.ksp` | Unity AssetBundle | identified, contents not enumerated — §1 |

**Every text format in the game is one format.** That was not obvious at the outset and is the single most
useful structural fact in this specification set: one parser, validated at zero anomalies across 1,048 files
of game data, vessels, saves and metadata, covers all of it.
