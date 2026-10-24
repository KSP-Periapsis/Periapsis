# Texture Formats and Reference Resolution

**Status:** draft 2 — the `.mbm` container is fully specified for the shipped variant; reference resolution
is confirmed exhaustively (including a clean-room reimplementation that reproduced §3 counts exactly);
path/subpath and empty-table clarifications in §3.1 from that trial (G6–G7).
**Derived from:** the shipped texture and model binaries only. No loader source consulted. Draft 2 also
incorporates clean-room implementer feedback (`clean-room-implement/GAPS.md` Round 2).

Confidence labels as in document 02: **[C]** confirmed, **[P]** probable, **[H]** hypothesis.

---

## 1. Summary, and a correction to document 02

Document 02 concluded from reference counts that `.mbm` was "the most-used texture format in the game" and
"on the critical path." **That was wrong, and this document corrects it.** Reference counts and file counts
diverge almost completely here:

| Extension | References inside `.mu` files | Files actually shipped |
|---|---|---|
| `.mbm` | 714 | **2** |
| `.png` | 393 | 632 |
| `.tga` | 234 | **0** |
| `.dds` | 0 | **1061** |

The shipped texture corpus is overwhelmingly **DDS**, a public Microsoft format. `.mbm` survives on exactly
two files. `.tga` is referenced 234 times and does not exist on disk at all.

The reason is §3: texture references in model files do not resolve by filename. `.mbm` is therefore a
low-priority curiosity rather than a blocker — good news, since it means the texture layer of an independent
engine is almost entirely standard formats.

---

## 2. The `.mbm` container **[C]**

A trivially simple uncompressed container. Header is 20 bytes:

| Offset | Size | Field | Observed |
|---|---|---|---|
| 0x00 | 4 | magic — length-prefixed ASCII string `KSP` (byte `0x03`, then `K`,`S`,`P`) | constant |
| 0x04 | 4 | width, uint32 LE | 1024 |
| 0x08 | 4 | height, uint32 LE | 1024 |
| 0x0C | 4 | format, uint32 LE | 0 |
| 0x10 | 4 | bits per pixel, uint32 LE | 32 |
| 0x14 | — | pixel data | width × height × (bpp / 8) bytes |

Note the magic reuses the same **7-bit length-prefixed string** convention as the model container
(document 02 §2) — evidence that both formats were written through the same .NET `BinaryWriter`-based
serialisation layer.

Size arithmetic closes exactly: 20 + (1024 × 1024 × 4) = 4,194,324 bytes, which is the exact size of both
shipped files, with no trailing bytes and no mipmap chain.

**Channel order is RGBA with alpha last [C]**, verified by sampling the image interior — mid-image pixels
read `(13, 14, 24, 255)`, a dark blue-grey at full opacity, consistent with the upholstery texture the file
depicts. Sampling only the first pixel would have been inconclusive, since the top edge is
`(255, 255, 255, α)` where every interpretation looks plausible.

Rows are stored top-to-bottom **[P]** — consistent with the sampled content but not independently verified
against a rendered reference.

### 2.1 What the two-file sample cannot settle

Both shipped files are 1024 × 1024, `format = 0`, `bpp = 32`. Consequently:

- The **`format` field's meaning is unknown.** A single observed value of `0` carries no information. In
  formats of this shape the field is usually a normal-map or colour-space marker.
- **No 24-bpp sample exists**, so whether `bpp = 24` means tightly-packed RGB or padded RGBX is unknown.
  Since the field exists at all, a 24-bpp variant presumably occurs somewhere — likely in mod content rather
  than stock.

Both are safe to leave unimplemented until a sample appears; a loader should reject unexpected values loudly
rather than guess, because guessing wrong produces subtly wrong colour rather than a clean failure.

---

## 3. Texture reference resolution **[C — the important finding]**

Texture references stored in model files are **not filenames**. They are stems with an advisory extension
that is usually wrong.

Tested against every texture reference in all 702 model files:

| Outcome | Count |
|---|---|
| Resolved by the literal filename as stored | **19** |
| Resolved only after substituting a different extension | **1322** |
| Unresolved | **0** |

That is 1.4% literal accuracy. The substitutions actually required:

| Count | Substitution |
|---|---|
| 704 | `.mbm` → `.dds` |
| 376 | `.png` → `.dds` |
| 232 | `.tga` → `.dds` |
| 8 | `.mbm` → `.png` |
| 2 | `.tga` → `.png` |

The history this implies is straightforward: the shipped art was mass-converted to DDS at some point, and
the model files — which embed the pre-conversion names — were never rewritten. The extension in a `.mu`
texture reference is a fossil of the authoring pipeline.

### 3.1 The resolution rule

`directory` is the **model file’s directory** (the folder containing the `.mu`). `reference` is the string
stored in the model’s texture table (`02` §5.4), which may include subdirectory components (e.g.
`Assets/DustParticle.mbm`).

```
resolve(directory, reference):
    // reference may be "name.ext" or "sub/dir/name.ext" (forward slashes in data)
    if exists(directory / reference):            return it
    parent := directory / dirname(reference)     // "." if reference has no directory part
    stem   := filename(reference) without extension
    for ext in [.dds, .png, .tga, .mbm]:
        if exists(parent / (stem + ext)):        return it
    fail
```

**Path rules [C]:**

1. Join is relative to the **model directory**, never to `GameData` root and never by searching parent trees.
2. If `reference` contains a subdirectory, **extension substitution applies only to the final path segment**
   (the filename). The subdirectory is preserved. Example: stored `Assets/foo.mbm` → try
   `directory/Assets/foo.mbm`, then `directory/Assets/foo.dds`, `.png`, `.tga`, `.mbm` in that order.
3. Path separators in stored strings are forward slashes; on disk, use the host OS join after splitting on
   `/`.

This achieves **100% resolution across the entire shipped corpus** with zero misses (1341 of 1341
references in 702 files). Any loader that treats the stored reference as a filename relative to CWD, or that
strips directories before searching, will fail a large fraction of stock content.

**Empty reference sets [C]:** a model may contribute **zero** texture references (no tag-12 table, or
`count = 0` — see `02` §5.4). That is success with denominator 0 for that file, not a resolution failure.

### 3.1.1 `MODEL` texture lines replace a texture by name (plan 353)

A part config's `MODEL` block may carry `texture = <name>, <GameData-rooted path>` lines: the model's texture called `<name>` is the file at the path instead. The rule above is
for the references the model stores; this one is checked first, by the name stem (case-insensitive, extension ignored), and the path resolves as a stem the same way (section 3.1 on the
folder it names). In the stock install 12 `MODEL` blocks carry 19 lines and all 19 resolve. Nine lines on five parts name a texture that **also exists beside the model as a tiny
placeholder** (the HECS2 probe core: `hecsDiffuse.dds` 16 x 16, 496 bytes beside `HECS2.mu`, against the 512 x 512 file in `probeCoreHex_v2/`; likewise the Octo2 probe core, the rover
body and two Serenity nose cones with rotor blades), so resolving beside the model alone draws the placeholder. The reader is `data/Parts/PartTextureMap` (the `MODEL` block that names
the part's model; a part-level `model` key has none). `PartTextureMap353Tests` holds the counts and the HECS2 sizes.

### 3.1.2 Textures of a part in a third-party folder (plan 629) **[H]**

The rules above find a texture beside its model; a pack that keeps its pictures elsewhere (a shared folder, another pack's, the stock folders') names them by a `GameData`-rooted URL or by
bare name. `data/Parts/PartAssetResolver` is the one entry the heads use for a model's texture: (1) beside the model, through the part's `texture = old, new` lines (above); (2) as a
`GameData`-rooted URL, any of `.dds .png .tga .jpg .jpeg .mbm` (extension on the reference ignored, case of the path ignored, `.dds` tried first); (3) by file name alone over every picture of
`GameData`: a file in the model's own top-level folder first, else the one file of that name when there is only one (two files of one name in two other folders stay unresolved, not guessed).
Rules 2 and 3 apply only to a model outside `Squad/` and `SquadExpansion/`, so the stock folders' results do not depend on what else is installed. Model paths stay with
`PartModelPathResolver` (every reader that wants a part's model file asks it; `LadderData.ModelPathOf` falls back to it). Census on the modded copy of the install (two packs, 139 parts):
356 texture references, 0 unresolved by rule 1 alone, so rules 2 and 3 are not yet exercised by a real pack; they are exercised by hand-made folders in `ModAssets629Tests`.

### 3.2 Ambiguity is negligible but real

Across 1694 distinct (directory, stem) pairs, only **1** has more than one candidate extension present —
`Serenity/Parts/Science/RobotArmScanner/Assets/DustParticle`, which ships as both `.dds` and `.png`.

So search order is almost irrelevant in practice, but `.dds` first is the correct default: it wins 1312 of
1322 substitutions, and it is the format the shipped art was actually converted into. Worth logging when a
stem is ambiguous, since mod content will hit this far more often than stock content does.

A clean-room reimplementation of §3.1 (Round 2 trial) reproduced every row of the §3 / §7 tables exactly,
including the single ambiguous stem — evidence that the rule as written is complete for stock.

---

## 4. DDS usage **[C]**

DDS is a public, documented Microsoft container, so this section records only which subset the game actually
uses — that is the part that constrains an implementation.

**Pixel formats — only two, both standard block compression:**

| Files | FourCC | Equivalent |
|---|---|---|
| 873 | `DXT5` | BC3 — RGB + interpolated alpha |
| 188 | `DXT1` | BC1 — RGB, optional 1-bit alpha |

No uncompressed DDS, no DXT3, no BC4/BC5/BC7, no DX10 extended header. Both formats are supported natively
by every current GPU and by every mainstream engine, so no software decoder is required.

**Mipmaps:** present on 1011 of 1061 files, absent on 50. Chains are full (9–13 levels for the common
sizes), so a loader should upload the stored chain rather than generate its own — regenerating would discard
whatever filtering the artists' tooling applied.

**Dimensions:** all powers of two, some non-square.

| Files | Size |
|---|---|
| 324 | 1024 × 1024 |
| 241 | 512 × 512 |
| 106 | 256 × 256 |
| 105 | 2048 × 2048 |
| 57 | 512 × 256 |
| 31 | 128 × 128 |
| 22 | 1024 × 2048 |

The 105 files at 2048 × 2048 are the practical memory driver: at DXT5 with mipmaps that is roughly 5.6 MB
each.

**Orientation caveat [P]:** DDS stores rows top-down while OpenGL-convention texture coordinates address
bottom-up. Whether the game's meshes have UVs authored for one convention or the other cannot be determined
from the texture files alone — it is a property of the mesh UV data. This is a concrete thing to verify early,
because getting it wrong produces vertically mirrored textures on every part, which is obvious but easy to
"fix" in the wrong layer.

---

## 5. PNG usage **[C]**

632 PNG files ship. Standard format, nothing to specify. They are the resolution target for 8 `.mbm`
references and 2 `.tga` references, and are presumably also used directly by systems that reference textures
outside the model container — flags, agency logos, UI art, and the terrain and blend-mask art referenced
from materials rather than from `.mu` files.

---

## 6. Consolidated implementation requirements

| Requirement | Source | Priority |
|---|---|---|
| Stem-based reference resolution with extension fallback | §3 | **blocking** — 98.6% of textures otherwise unreachable |
| DXT1 / DXT5 (BC1 / BC3) sampling | §4 | **blocking** — 1061 files |
| Stored mipmap chain upload | §4 | high |
| PNG decode | §5 | high |
| Verify UV vertical orientation against mesh data | §4 | high, cheap, easy to misdiagnose later |
| `.mbm` decode, 32-bpp RGBA variant | §2 | low — 2 files |
| `.mbm` 24-bpp and `format` field | §2.1 | defer until a sample exists |
| `.tga` decode | §3 | **not required** — zero files ship |

---

## 7. Corpus measurements

| Measurement | Value |
|---|---|
| DDS files | 1061 |
| PNG files | 632 |
| MBM files | 2 |
| TGA files | 0 |
| Distinct (directory, stem) texture identities | 1694 |
| Stems with more than one candidate extension | 1 |
| Texture references in `.mu` files | 1341 |
| References resolving by literal filename | 19 |
| References requiring extension substitution | 1322 |
| References unresolvable | 0 |
| DDS pixel formats in use | 2 (DXT5, DXT1) |
