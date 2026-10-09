# 103-radial-decoupler-plate.md — The last .mu residual is a box collider; the large radial decoupler draws whole

**Status:** DONE (2026-10-10). Tag 6 is a version-0 box collider [P]; the `.mu` corpus extracts 702 of 702 with 0 header
recoveries, and the large radial decoupler draws textured with its `base`.
**Branch:** `103-radial-decoupler-plate`
**Fixes:** known-bugs "Large radial decoupler draws magenta and without its plate".

## Goal

`radialDecoupler1-2` (six on stock `Kerbal X`) draws with its own textures and its mounting plate, and the `.mu`
container is parsed byte-exactly across the whole corpus: 702 of 702 files.

## Problem

- `decouplerRadialHDM/model.mu` (format version 0) is the one file `docs/02` cannot parse: 28 unexplained bytes after
  the child `base`'s transform (§8.9, §10). The loader stops there, so `base`'s mesh (the plate) is never read and the
  file's material table (which follows) is empty, so every renderer gets the magenta missing-material marker.
- **The bytes (plan 103, read from the file):** `base`'s 10-float transform (position (−0.1377, 0, 0), rotation
  (−0.7071, 0, 0, 0.7071), scale (1.2732, 1, 1)) and the usual repeated float end at byte 11778. Then:

  | Offset | Bytes | Reading |
  |---|---|---|
  | 11778 | `06 00 00 00` | tag 6 |
  | 11782 | 0.04, 0.84, 1.79583 | three floats |
  | 11794 | 0.0, 1.49e−8, 2.98e−8 | three floats, zero to float noise |
  | 11806 | `07 00 00 00`, `0d 00 00 00`, 328, 1, … | the mesh chunk (`[7][13][328][1]`), as §8.9 recorded |

- **Reading [P]:** tag 6 is a version-0 box collider: size (0.04 × 0.84 × 1.80 m, a thin plate the shape of `base`),
  then centre (≈ 0). 4 + 6 × 4 = 28 bytes, exactly the gap. The size-then-centre order is the order a box collider's
  fields serialise in, and the alternative (centre then size) would give a 1.5e−8 m box offset 1.8 m from its own
  object. The span immediately before `base` shows the same file's version-0 renderer `[8][1][0]` and the tag-1 / tag-0
  object close/open, so the walker is in step at both ends of the gap.

## Solution

- Extractor: tag 6 = 6 floats, recorded as the object's box collider (size, centre), reusing the existing box-collider
  type on `ObjectNode` if it fits (it was added for facility prefabs).
- Corpus test: count tag-6 chunks corpus-wide (report the denominator and which files), assert
  `decouplerRadialHDM/model.mu` now extracts with a non-empty material table and a visual mesh on `base`, and that no
  file needs header recovery.
- `docs/02`: close the §8.9 residual and the §10 item with the table above, labelled [P], and update the header's
  status lines (701/702 → 702/702). `docs/analysis-tools/muprobe`: if its walker has its own tag table, add tag 6 and
  record the `walk` result.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Model/MuMeshExtractor.cs` | Modify | Tag 6 |
| `data/Model/ModelExtract.cs` | Modify (if needed) | Box collider on `ObjectNode` |
| `tests/Periapsis.Data.Tests/BoxColliderTag6_103Tests.cs` | New | Corpus check |
| `docs/02-mu-model-container.md` | Modify | Residual closed |
| `docs/analysis-tools/muprobe/*` | Modify (if needed) | Walker tag table |

## Verification

- Corpus test as above; existing corpus tests unchanged.
- Live: `Kerbal X` on the pad, the six `radialDecoupler1-2` render with no magenta material and with a `base` renderer;
  capture beside a booster.

## Outcome

- `BoxColliderTag6_103Tests`: tag 6 occurs once in 702 files (version 0, `decouplerRadialHDM/model.mu`); 702 of 702
  extract, 0 header recoveries; the decoupler has a non-empty material table, a visual mesh on `base`, box size
  ≈ (0.04, 0.84, 1.796). Two existing corpus tests that encoded the residual were updated (version-0 renderers 35 → 36,
  in-table indices 34 → 36). `dotnet test`: Data 701/701, Sim 1800/1800.
- `muprobe walk`: 5593 of 5613 spans exactly, unchanged by tag 6 (the 20 stuck spans are mesh-chunk cases elsewhere).
- Live, `Kerbal X`: 6 `radialDecoupler1-2`; `anchor` and `base` both render with `radialdecoupler` (texture
  `model000`), no magenta. Capture `unity/Temp/captures/part-103-decoupler.png`.
