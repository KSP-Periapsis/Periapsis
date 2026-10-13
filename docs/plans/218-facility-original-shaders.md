# 218-facility-original-shaders.md — Space-centre materials use the shaders they name

**Status:** DONE (2026-10-13). Facility materials resolve their shader reference; 323 of 368 run on the install's shaders and the runway flares render as glows.
**Branch:** `218-facility-original-shaders`
**Fixes:** known-bugs "Space centre: vertical squares on the runway".

## Goal

The space centre's light flares, lamp glass and building surfaces render with the shader each material names in the
install. The runway's glowing light flares stop drawing as opaque grey squares.

## Problem

- **Symptom (owner):** vertical squares on the runway.
- **Measured (live, `KSC_Site` renderer listing):** the runway's `model_runway_new_fx_flare_wide_01` meshes (glow
  billboards, texture `ksc_fx_flare_wide_01`) and every `Section*_lights` / `End*_lights` mesh render on opaque
  `Standard`. A glow billboard drawn opaque is a solid square.
- **Cause:** `data/Scene/SceneMaterial.Parse` skips the material's `PPtr<Shader> m_Shader` ("we don't decode shaders"),
  so `unity/.../SpaceCenter/FacilityMaterialBuilder` cannot know a material is additive, transparent or unlit. Every
  non-splat material becomes `Standard`.

## Solution

Plan 216's bundle already packs every player-file shader. Each one is identified in the install by
(source file, path id), which is exactly what a facility material's shader PPtr resolves to.

1. **Bundle index carries the source.** `ShaderBundleBuilder.Index` and the cache's `.index.tsv` get two more columns:
   source file name (e.g. `sharedassets0.assets`) and source path id. Bump `ShaderBundleCache.FormatVersion` to 2 so
   existing caches rebuild. The reader accepts only the 4-column form (an old 2-column file counts as a miss).
2. **The material reader keeps the shader PPtr.** `SceneMaterial` gains `Shader (int FileId, long PathId)`, read where
   it is skipped today.
3. **The facility extractor resolves it.** In `FacilityModelExtractor.ParseMaterialsFromRenderer`, express the shader
   PPtr as (physical file basename, path id), relative to the file the material lives in (`matOwner`): file id 0 is
   `matOwner` itself; otherwise that file's `Externals[fileId − 1].PathName` basename. Store it on
   `SceneMaterialEntry.ShaderSource` (null when unresolvable). No file is opened for this.
4. **The library looks shaders up by source.** `PartShaderLibrary.TryGetBySource(fileName, pathId, out Shader)`:
   case-insensitive file name, realised on demand like `TryGet`, `isSupported` required. Rename nothing.
5. **`FacilityMaterialBuilder` uses it.** For a non-splat material whose `ShaderSource` resolves to a supported original
   shader: `new Material(shader)`, then bind **every** texture property through the existing PPtr → `FacilityTextureLoader`
   chain, and set every colour and scalar. Otherwise the existing `Standard` path runs unchanged. The splat family
   (`_BlendMaskTexture`) keeps the project's own `Periapsis/GroundSplat`. Count the paths in a census like
   `MaterialBuilder.Census` and add it to the harness `ShaderLibraryReport`.

Out of scope: facility texture tiling (scale/offset isn't carried into `MaterialData` yet; the asphalt known-bug stays
open), interiors (`EditorInteriorLoader` uses the same builder and will benefit, but isn't checked here).

## File Changes Summary

| File | Change |
|---|---|
| `data/Shaders/ShaderBundleBuilder.cs`, `ShaderBundleCache.cs` | index source columns, format version 2 |
| `data/Scene/SceneMaterial.cs` | keep `Shader` PPtr |
| `data/Scene/FacilityModelExtractor.cs` | `SceneMaterialEntry.ShaderSource` |
| `unity/.../PartShaderLibrary.cs` | `TryGetBySource` |
| `unity/.../SpaceCenter/FacilityMaterialBuilder.cs` | original-shader path + census |
| `unity/.../PeriapsisHarness.cs` | census in `ShaderLibraryReport` |
| tests (Data) | index columns, cache format; `SceneMaterial` shader PPtr; corpus: facility runway flare material resolves to a source in the index |

## Verification

- `dotnet test Periapsis.sln`: two `Passed!` lines.
- Live: `KSC_Site` renderer listing shows the flare and lights meshes on non-`Standard` shaders. Render the runway: no
  opaque squares. Census of facility materials: original vs `Standard`, by reason.
- Regression: the space centre still looks right overall (buildings, ground splat); compare renders before and after.

## Outcome

Implemented by Sonnet as planned, reviewed, then two additions found live:
- **Engine built-ins.** 10 facility materials name the original engine's own built-in shaders (`unity_builtin_extra#7`,
  `#52`, `#200`), which the install does not ship. The six `#200` materials (runway edge light glows) carry `_TintColor` +
  `_InvFade`; they now take the target engine's `Legacy Shaders/Particles/Additive`, which is built-in id 200 here too
  (`AlwaysIncludedShadersTests`). The `#52` grate has `_Cutoff` and now renders in Standard's cutout mode. `#7` stays
  Standard.
- A one-line log names the properties of each built-in-shader material, once per id.

| Check | Result |
|---|---|
| `dotnet test Periapsis.sln` | Data 806 (1 new corpus test + extended bundle tests), Sim 2287 |
| Facility census (one space-centre build) | 323 original, 6 particle-additive substitute, 35 splat (project shader), 3 `#7` + 1 `#52` on Standard |
| Runway flare `model_runway_new_fx_flare_wide_01` | `KSP/Alpha/Translucent Additive`; renders as a glow, not an opaque plane (before/after renders) |
| Runway edge lights `Section*_lights` | point glows instead of pale squares |

Not checked: interiors (`EditorInteriorLoader`, same builder), and the space centre's look in full daylight from the
overview camera (night-time renders only; the harness had no day control, so plan 219 adds one).
