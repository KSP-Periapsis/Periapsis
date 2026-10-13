# 222-facility-texture-tiling.md — Facility materials keep their texture tiling

**Status:** DONE (2026-10-13). Facility materials apply their texture tiling (scale/offset).
**Branch:** `222-facility-texture-tiling`
**Fixes:** known-bugs "Space centre: asphalt texture resolution and scale differ between surfaces".

## Goal

Facility materials draw their textures at the scale and offset the original material names, so paving and walls are
tiled like the original instead of stretched once across the mesh.

## Problem

`SceneTexEnv` parses `Scale` and `Offset`, but `SceneMaterial.ToMaterialData` emitted texture properties with no
floats, so the tiling was dropped. `.mu` materials already carry `[scaleX, scaleY, offsetX, offsetY]` in
`MaterialProperty.Floats` for texture kind.

## Solution

1. `SceneMaterial.ToMaterialData`: texture properties carry `floats = [Scale.X, Scale.Y, Offset.X, Offset.Y]`;
   `textureIndex` unchanged.
2. `FacilityMaterialBuilder`: after a texture binds, apply `SetTextureScale` / `SetTextureOffset` (only when 4 floats)
   on the original-shader path, the particle-additive substitute (`_MainTex`) and the Standard path
   (`_MainTex`, `_BumpMap`). The splat path is left alone: `Periapsis/GroundSplat` tiles through its own scalars
   (`_Tiling`, `_NearGrassTiling`, `_FarGrassTiling`).
3. Tests: unit test on `ToMaterialData`; corpus test reporting the non-unit scale distribution.

## Verification

| Case | Expected |
|---|---|
| `dotnet test Periapsis.sln` | two `Passed!` lines; corpus test asserts every facility texture property has 4 floats |
| Unity compile check | 0 errors |
| Render of runway/apron/buildings | paving texture scale matches between surfaces |

## Outcome

Implemented by Sonnet, reviewed. 348 of 1,859 facility texture properties carry non-unit tiling (195 of 1,227 materials;
most common 0.2 × 0.2 on 180), previously all ignored. Applied on the original-shader, particle-additive and Standard
paths; the splat path tiles through the project shader's own scalars and is unchanged (the open-ground asphalt entry in
known-bugs stays open for that). `dotnet test Periapsis.sln`: Data 808 (2 new), Sim 2315. Live: a close render of the
assembly building shows tiled wall panels and fine paving at its base.
