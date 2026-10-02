# 055-old-format-materials.md — Decode old-format material records, so older parts draw with the right textures

**Status:** DONE (squash-merged to `main` as `d5264aa`; status line corrected in plan 063 — it was never updated from the approval stage). Depends on 054 (merged to `main` as `ebc6c99`). Branch
`055-old-format-materials`, cut from `main` after 054.

## Goal

Every part built from an old-format model draws with the texture its material actually names, and
with the transparency, normal map and glow the material asks for. The visible first win: the Mk25,
Mk16-XL, Mk2-R and Mk12-R canopies stop showing the casing texture (`known-bugs.md`, "Chute canopy
texture wrong on four chutes").

---

## Problem

### Observed symptom
Four of the five stock chutes draw their canopy with the wrong texture. The alpha cutout added in 054
works; the image is the casing's. The same fault can hit any old-format part with more than one
material.

### Root cause
- `.mu` files at versions 0–3 store each material as a **shader index plus a fixed-size payload**
  instead of the named-shader property list that versions 4–5 use (`docs/02` §7.1–7.2).
- `MuMeshExtractor.TryReadMaterial` (`data/Model/MuMeshExtractor.cs`) skips that payload for every
  index except 9 (decoded in 054) and returns a material with **no properties**, so
  `MaterialData.MainTexIndex` is null.
- `MaterialBuilder.BuildMaterials` (`unity/.../MaterialBuilder.cs:53`) treats a null `MainTexIndex` as
  "use the first texture". A model whose canopy material names texture 1 therefore gets texture 0.
- `docs/02` §7.2 maps only index 15 by name ([P, strong]) and index 9 (054, [P]). The other 12
  indices are "mapped by size only".

### Why it matters
**259 old-format files, 370 materials** in the install (every walker-byte-exact file at version < 4).
That is 40 % of the corpus by file. Multi-material models among them draw the wrong texture, and none
of them get normal maps, emissive glow or transparency.

---

## Evidence gathered for this plan (investigation, 2026-09-27)

A scratch probe located all **370 of 370** old-format payloads and tabulated each 4-byte word across
every instance of its index. Three building blocks explain every index:

- **Texture slot, 5 words:** texture-table index (a small integer below the file's texture count,
  or `0xFFFFFFFF` = none), then 2 floats of scale and 2 of offset. At every slot position measured,
  scale is exactly (1, 1) and offset (0, 0), except index 12, where scale is 0.5 in some instances.
- **Colour, 4 words:** floats in [0, 1], the fourth usually exactly 1.
- **Scalar, 1 word:** a float.

Proposed layouts (slot = texture slot, C = colour, s = scalar):

| Index | Payload words | Layout | Materials | Sample names | Closest named-shader signature (§9) |
|---|---|---|---|---|---|
| 1 | 5 | slot | 123 | `linearDisplay`, `canopy`, `casing` | `KSP/Diffuse` (texture only) |
| 2 | 10 | slot C s | 95 | `Airbrake`, `WingsShuttle` | `KSP/Specular` (`_SpecColor`, `_Shininess`) |
| 3 | 10 | slot slot | 28 | `tank`, `fairing1`, `radiator` | `KSP/Bumped` (`_MainTex`, `_BumpMap`) |
| 4 | 15 | slot slot C s | 36 | `ksp_m_hexProbe_mat` | `KSP/Bumped Specular` |
| 5 | 14 | slot slot C | 11 | `buttonOn`, `indicatorGreen` | `KSP/Emissive/Diffuse` (`_Emissive`, `_EmissiveColor`) |
| 6 | 19 | slot C s slot C | 19 | `engine`, `AeroSpike`, `FCOn` | `KSP/Emissive/Specular` |
| 7 | 24 | slot slot C s slot C | 8 | `NTR`, `srb`, `sasmodule` | `KSP/Emissive/Bumped Specular` |
| 8 | 6 | slot s | 5 | `truss`, `wires_and_such` | `KSP/Alpha/Cutoff` (`_Cutoff`) |
| 9 | 11 | slot slot s | 1 | `assets` (Mk1 chute) | decoded in 054: cutout, bumped |
| 10 | 5 | slot | 6 | `Windows Transparent`, `flagDecal` | a transparent texture-only shader |
| 11 | 11 | slot C s s | 6 | `window`, `MPL_Glass` | a translucent specular shader |
| 12 | 9 | slot C | 18 | `ProgradeVector`, `Maneuverarrow` | an unlit tinted shader |
| 13 | 9 | slot C | 4 | `light`, `glow (Instance)` | an unlit / emissive colour shader |
| 15 | 10 | slot C s | 10 | `rocketplume`, `fireball` | `KSP/Particles/Additive` (already [P, strong]) |

One observation makes the slot reading hard to fake: in index 3, the second slot's index is one
higher than the first in every instance sampled (1→2, 4→5, 0→1). That is what a (diffuse, normal
map) pair from a shared texture table looks like. `0xFFFFFFFF` slots occur 10 times in total
(indices 1, 3, 8, 11, 12, 13); their meaning as "no texture" is the reading, not yet checked.

The **roles** of each slot and value (main vs normal vs emissive, specular colour vs tint) come from
matching signatures to §9's named shaders, cross-checked with the material names. They are **[P]** at
best, and not confirmed until the falsification tests below have run.

---

## Solution

### 1. Data: decode every old-format payload into properties
- Replace the "skip payload" branch with one table-driven decoder. Each index has a fixed list of
  (building block, property name) entries. The words are read in order, and the total must equal
  the known payload size. That exact-consumption check is the corpus oracle already relied on.
- Property names are the Unity literals the named-shader form of the same format uses (`_MainTex`,
  `_BumpMap`, `_Emissive`, `_Color`, `_SpecColor`, `_Shininess`, `_EmissiveColor`, `_Cutoff`,
  `_TintColor`, …). We must match these strings, not choose them. Which literal attaches to which
  slot is the [P] reading.
- A `0xFFFFFFFF` texture index becomes "no texture", not an out-of-range index.
- Index 9 folds into the same table (054 wrote it by hand).
- Keep the shader index on `MaterialData`. Add a derived **material family** (opaque, cutout,
  transparent, additive, unlit) that the renderer can switch on without knowing about indices. It is
  set from the index for old files and from the shader name for new ones.

### 2. Falsification tests (the acceptance bar)
- **Exact consumption:** all 370 of 370 payloads consume exactly their size with the proposed layout.
- **Texture slots are real:** every decoded slot index is either `0xFFFFFFFF` or below the file's
  texture count, and every slot's scale and offset are finite. Report the counts.
- **Roles hold up:**
  - A slot read as `_BumpMap` should point at a texture that looks like a normal map: mean colour
    near (0.5, 0.5, 1) in RGB or the DXT5nm convention. The main-texture slot should mostly not.
  - Report "N of M bump slots look like normal maps". A role that fails a large share is refuted and
    recorded as such, not kept.
- **The reported bug:** the four chutes' canopy materials resolve to a different texture than their
  casing materials.

### 3. Unity: build materials from the decoded properties
- `MaterialBuilder` binds `_MainTex` by index for both formats and drops the "first texture"
  fallback when a main slot exists. The fallback stays only for materials with no main slot.
- It applies the material family:
  - **cutout** reuses 054's alpha-test path;
  - **transparent** gets Standard fade mode;
  - **additive/unlit** gets an unlit shader.
- The normal map and emissive texture/colour are bound when present. This is a separate block,
  after the texture-choice fix, behind its own visual check: normal-map encoding (the DXT5nm swizzle)
  is the classic way this goes wrong.
- Specular colour and shininess are decoded but not mapped onto Standard's smoothness in this plan.
  Nothing tells us how, and guessing it would be tuning.

### 4. Dump, then ask, for the visual check
- Render, or list, the materials of a sample of the affected parts: the four chutes, one index-3
  tank, one index-7 engine, and one index-10 window. Ask the user to confirm them in the editor
  before closing (memory: dump assets for visual ID).

### Not in scope
- The KSP-specific shader looks (rim lighting, `_TemperatureColor` heat glow, underwater fog).
- Mapping specular onto the Standard shader's parameters.
- New-format (v4–5) material behaviour beyond reusing the same family/binding path, which is a
  free improvement once the builder switches on family and properties.

---

## File Changes Summary

| Area | Files |
|---|---|
| Data | `data/Model/MuMeshExtractor.cs` (table-driven old-format decode), `data/Model/ModelExtract.cs` (`MaterialData` family, "no texture" handling) |
| Unity | `unity/.../MaterialBuilder.cs` (bind by index, family modes, normal/emissive) |
| Tests | `tests/Periapsis.Data.Tests/` corpus decode + slot validity + bump-looks-like-normal-map; chute canopy texture test |
| Docs | `docs/02` §7.2 (every index's layout with confidence labels, the measured counts, refuted readings if any), `docs/00-project-plan.md` (§ shader index → name item), `known-bugs.md` (chute canopy texture) |

## Implementation Order

1. Table-driven decoder with exact-consumption corpus test (370 of 370).
2. Slot-validity and role tests; revise any layout that fails, and record the failure in place.
3. `MaterialBuilder`: bind `_MainTex` by index, family modes. Sync plugins. **User checks the four
   chutes.**
4. Normal map and emissive binding. **User checks the sample parts** from step 4 of the Solution.
5. Docs.

## Verification

- 370 of 370 old-format payloads decode with zero unconsumed bytes. Data and sim suites green.
- Texture-slot validity with a denominator, and the bump-slot normal-map check with a denominator.
- Mk25, Mk16-XL, Mk2-R and Mk12-R canopies draw with their own texture (user, in the editor or flight).
- No visual regression on new-format parts (spot check: a stock rocket in the editor).

## Risk / Trade-offs

- **Role readings are [P].** The layouts are strongly constrained by the numbers; which property
  each slot is comes from signature matching. The normal-map test is there to catch a wrong role.
- **Normal maps can look worse than none** if the encoding is misread. That is why they are their own
  block with their own check, and can ship later without holding up the texture fix.
- **Transparency changes draw order.** Windows and decals moving to fade mode can sort badly. It is
  accepted for this plan and noted if seen.
