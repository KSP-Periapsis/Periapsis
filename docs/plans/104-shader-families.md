# 104-shader-families.md — Flares glow, depth masks are invisible, particle materials blend

**Status:** DONE (2026-10-10). Translucent-additive materials are additive, particle alpha-blended ones transparent,
and depth masks are depth-only (`Periapsis/DepthMask`).
**Branch:** `104-gear-flare-material`
**Fixes:** known-bugs "Gear spotlight flare quads render as opaque planes".

## Goal

Landing-gear lamp flares draw as a glow (or nothing when black), a capsule's depth mask never shows as a grey surface,
and particle-style materials blend instead of drawing solid.

## Problem

`MuMeshExtractor.FamilyFromShaderName` classifies new-format materials by substrings of the shader name. A corpus
census of all 702 `.mu` files (plan 104 throwaway tool; materials per shader name → family) shows three misfits:

| Shader name (as stored) | Materials | Family today | Should be |
|---|---|---|---|
| `KSP/Alpha/Translucent Additive` | 13 (incl. the `Flare` material of all four stock wheeled gear models) | Transparent (alpha blend) | **Additive**: the name says so; an alpha-blended quad with an opaque alpha draws solid, which is the known-bugs symptom |
| `DepthMask` | 28 (21 IVA overlay masks, 6 IVA interiors, and the `Mk1-3` command pod's own `model.mu`) | Opaque (drawn with the Standard shader) | **Depth only**: a depth mask writes depth and no colour |
| `KSP/Particles/Alpha Blended` | 4 (drill dust and rock materials) | Opaque | **Transparent** (alpha blend) |

The "Additive" check only matches `Particles/Additive`, and `Translucent` is caught first by the Transparent rule.
`DepthMask` and `Particles/Alpha Blended` match nothing and default to Opaque.

## Solution

- `MaterialFamily.DepthMask` (new) and the three mappings above, checked before the generic substrings. Shader names
  are data literals the loader must match (AGENTS.md exception), quoted as such.
- `MaterialBuilder`: Additive is unchanged (it already honours `_TintColor`). DepthMask uses a new tiny shader
  `Periapsis/DepthMask` (`ColorMask 0`, `ZWrite On`, render queue just before opaque geometry, so what is behind the mask
  is depth-rejected), loaded the same way the other Periapsis shaders are (including any always-included /
  build-inclusion step they rely on).
- Corpus test: the census table above as assertions (counts per shader name and the family each now gets), and no
  material named with "Additive" lands in a non-additive family.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Model/ModelExtract.cs`, `data/Model/MuMeshExtractor.cs` | Modify | New family; mappings |
| `unity/Assets/Periapsis/Shaders/DepthMask.shader` (+ `.meta`) | New | Depth-only material |
| `unity/Assets/Periapsis/Scripts/MaterialBuilder.cs` | Modify | DepthMask family |
| `tests/Periapsis.Data.Tests/ShaderFamilies104Tests.cs` | New | Census assertions |

## Verification

- Corpus test.
- Live: a craft with `GearMedium` or `SmallGearBay` on the runway: the `Flare` renderer's material uses the additive
  shader; capture shows no brown/black quad. `Kerbal X`'s `mk1-3pod`: the DepthMask object's material is
  `Periapsis/DepthMask`; capture of the pod shows no grey patch.

## Outcome

- `ShaderFamilies104Tests` (702 files): `KSP/Alpha/Translucent Additive` 13 → Additive, `DepthMask` 28 → DepthMask,
  `KSP/Particles/Alpha Blended` 4 → Transparent; no `Additive` shader outside the Additive family. `dotnet test`: Data
  702/702, Sim 1800/1800.
- Live, stock `Aeris 4A` on the runway: the three `SmallGearBay` `Flare` renderers use the additive particle shader;
  capture `unity/Temp/captures/part-104-gear.png` shows the bay with no quad (lamp off, so the flare adds nothing).
- `Kerbal X`'s `mk1-3pod`: its depth-mask object has no renderer at all (plan 101's tag-8 rule), so the pod showed no
  mask before this plan's shader either; the DepthMask family covers masks that do carry a renderer (IVA overlay
  models, not loaded in flight today). Not seen on screen.
- The `Periapsis/DepthMask` shader is found with `Shader.Find` like every other Periapsis shader; player-build
  inclusion is the same open question for all of them.
