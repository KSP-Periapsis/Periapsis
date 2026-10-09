# 102-skinned-materials.md — Skinned meshes use their own material

**Status:** DONE (2026-10-09). Tag 9 carries a material count and indices [P]; skinned meshes draw with their own material.
**Branch:** `102-skinned-materials`
**Fixes:** known-bugs "Skinned meshes get the whole material array".

## Goal

A skinned mesh (the launch clamp's hose, a jet engine's body, a tail fin's flag, grappling-arm sleeves) is drawn once,
with the material the model assigns to it.

## Problem

A tag-9 object has no tag-8 renderer, so `ObjectNode.MaterialIndices` is null and `PartLoader.SelectRendererMaterials`
returns every material in the file. Unity draws the single submesh once per material: the clamp's hose is drawn with
`launchclamp` and again with `truss` (cutout). docs/02 §8.12 says tag 9 starts with "`uint32 × 2` — 1, 1 throughout",
so no material index was thought to exist.

**Measured (plan 102, throwaway census reading those two words for every tag-9 chunk, 29 objects in 12 files):** the
first word is 1 in **29 of 29**; the second is **not** constant: 0 in 19, 1 in 9, 2 in 1. It is always below the file's
material count, and it names the material that fits the object in every case that can be judged by name:

| File | Object | 2nd word | Material at that index |
|---|---|---|---|
| TailFin | FLAG | 1 | `Flag` (not the wing material) |
| HeatShield | Shield | 1 | `InflatableHS` (not the fairing) |
| turboJet / turboRamJet | body | 0 | the only material |
| MiniDrill | obj_base | 2 | the probe's diffuse (0 and 1 are dust/rock particle materials) |
| GrapplingArm (both) / smallClaw | flagTransform | 0 | the flag material |
| GrapplingArm (both) / smallClaw | sleeves | 1 | the arm's diffuse |
| launchClamp1 | hose | 0 | `launchclamp` (not `truss`) |

Reading: tag 9 begins like tag 8's material list, a count then that many indices **[P]** (count is 1 everywhere, so
the layout for count > 1 is unobserved). docs/02's "1, 1 throughout" was a sample taken where both happened to be 1.

## Solution

- Extractor: read tag 9's first word as a material count and then that many `uint32` indices (instead of skipping 8
  bytes), and attach them to the skinned `MeshData` (`MaterialIndices`, which `MeshData` already has).
- Loader: for a skinned mesh in an object without tag 8, pick materials from the mesh's own indices; keep the
  whole-array fallback only when neither exists (log it).
- docs/02 §8.12: correct in place with the measurement and the reason the earlier reading failed (per
  `04-specification-standard.md`'s correction rule).
- Corpus test: every tag-9 chunk has count 1 and an index below the file's material count (29 of 29), and the file
  still parses exactly as before (702 files, unchanged byte accounting).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Model/MuMeshExtractor.cs` | Modify | Read tag-9 material count + indices |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` | Modify | Skinned mesh material selection |
| `docs/02-mu-model-container.md` | Modify | §8.12 corrected |
| `tests/Periapsis.Data.Tests/SkinnedMaterials102Tests.cs` | New | Corpus check |

## Verification

- Corpus test as above; the existing whole-corpus parse tests unchanged.
- Live: `Kerbal X` on the pad, the clamp hose's renderer has exactly one material, `launchclamp`.

## Outcome

- `SkinnedMaterials102Tests`: 702 files, 29 tag-9 meshes, 29 of 29 with count 1 and an in-range index (0 ×19, 1 ×9,
  2 ×1). Existing corpus parse tests unchanged. `dotnet test`: Data 700/700, Sim 1800/1800. docs/02 §8.12 corrected in
  place.
- Live, `Kerbal X` on the pad: each of the three clamp hoses renders with exactly one material, `launchclamp` (before:
  `launchclamp, truss`).
