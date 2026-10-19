# 400 - Old-format part materials on the install's shaders

**Status:** DONE (2026-10-20). Shared `data/` and the Godot head (Unity frozen, ADR-017). Branch `400-old-shaders`.
**Fixes:** nothing in `known-bugs.md`. Resolves the backlog stub `old-format-original-shaders` (deleted).
**Spec:** `docs/02` §7.2 and the new §7.2.2.

## Goal

A part material that comes from an old-format `.mu` (version 0 to 3) carries a shader *index*, not a name. Settle which of the install's own shaders each index stands for, from the shipped bytes, and make the loader
and the Godot head read old and new records through one rule, so a surface is drawn the same whichever form its model is in.

## Method (all from the install, nothing from outside it)

- `placedscan shaderprops <regex>`: the property sheet of every player-file shader, in declared order (read through the type tree that plan 354 and `ShaderBundleBuilder.ReadParsedShaders` already use).
- `placedscan oldmat [index|shader]`: every old index's value statistics and sample names; with an argument, each material of that index or shader, one line.
- `placedscan oldpairs`: the 31 main textures that both an old-format and a named-format material use (the same surface in both forms).

## What the install says

1. All **371 old-format materials (902 properties, 260 of 702 models)** name only properties that the resolved shader declares, with a compatible type. This test **refuted two of the first draft's names**
   (`KSP/Particles/Additive` has no `_Opacity`: index 15's scalar is `_InvFade`; `KSP/Unlit` has no `_EmissiveColor`: index 13's colour is `_Color`).
2. Where a surface exists in both forms the values are equal and the named record's shader is the index's: index 2 `navSphere2`, 6 `Nacelles`, 7 `CamSat`, 12 `ProgradeVector` and siblings; index 10 `flagDecal`.
3. **Index 11 was decoded one word off** (`slot C s s`; it is `slot s C s`). Read correctly the specular colour is grey in 6 of 6 materials (3 of 6 before) and the named `window` shares `0.851 0.851 0.851 1 0.595` with the old one.

Mapping (`data/Model/OldFormatShaders`): 1 `KSP/Diffuse`, 2 `KSP/Specular`, 3 `KSP/Bumped`, 4 `KSP/Bumped Specular`, 5 `KSP/Emissive/Diffuse`, 6 `KSP/Emissive/Specular`, 7 `KSP/Emissive/Bumped Specular`, 8 `KSP/Alpha/Cutoff`,
9 `KSP/Alpha/Cutoff Bumped`, 10 `KSP/Alpha/Translucent`, 11 `KSP/Alpha/Translucent Specular`, 12 `KSP/Alpha/Unlit Transparent`, 13 `KSP/Unlit` [H], 15 `KSP/Particles/Additive`.

## Solution

- `OldFormatShaders` (new) and `MaterialData.ResolvedShaderName`; `MuMeshExtractor` derives an old material's family from the resolved name (one rule, `FamilyFromShaderName`), and the layouts of indices 11, 12, 13, 15 carry the corrected property names and order.
- `PartMaterialRules.Describe` reads `_SpecColor` and `_Shininess` of a lit surface; `PartSurface.Roughness` (the legacy exponent `128 s` as the equivalent GGX alpha `sqrt(2 / (n + 2))`) and `SpecularStrength`.
- Godot `ModelBuilder.ApplySurface` draws a lit surface's highlight by them (before, every part had the flat roughness 0.8). The rule is by shader, so named records of the same shaders gain the same highlight.
  `PERIAPSIS_PART_SPECULAR=off` draws the flat roughness of before.

## Check

| What | Count |
|---|---|
| Old-format materials whose properties the resolved shader declares | 371 of 371 (902 of 902 properties) |
| Models with an old-format material | 260 of 702 |
| Part configs whose model has one | 202 of 528 |
| Old-format materials that now carry a specular colour and shininess | 164 of 371 |
| Old-format materials whose drawing family changed (index 12, Unlit to Transparent) | 18 of 371 |
| Index 11 specular colours grey | 6 of 6 (was 3 of 6) |

Pictures (`heat` scenario, Aeris 4A on the runway, normal quality): `PERIAPSIS_PART_SPECULAR=off` against default; the nacelles and engine bells take the shiny highlight of `KSP/Emissive/Specular` (Kerbal X is mostly named-format
parts and its pictures are unchanged to the eye). Tests: `OldFormatShaders400Tests` (26 cases) plus the existing `OldFormat*` and `PartMaterialRules*` classes.

## Not done

- Normal maps (`_BumpMap`, which needs the alpha/green repack of `02` §7.2) and `_Color` multiplication are still not applied by the Godot head for either form; the same rule would carry them.
- Index 13 (`KSP/Unlit`) is a hypothesis (the colour's name `_Color` is corroborated: the ion engine's glow plane clip drives it, so `PartGlow295Tests` now counts 3 non-black `_EmissiveColor` materials, not 4). Four materials, interior props and that plane.
- The two `Legacy Shaders/*` names of the stub were Unity-engine matters and the Unity head is frozen.
