# 229-facility-shadows.md — Buildings drawn with the original shaders cast shadows

**Status:** DONE (2026-10-14). Original-shader facility renderers get a shadow-caster proxy that also fills the camera depth texture; decals cast no shadow. Ground markings no longer show through buildings, and buildings cast shadows.
**Branch:** `229-facility-shadows`
**Fixes:** owner report 2026-10-14 "shadows through buildings; only parts of a building cast shadows" (logged and closed on this branch).

## Goal

Space-centre buildings cast full shadows on the ground and on each other; nothing casts a shadow through a building.

## Problem

Measured live 2026-10-14 (flight scene at the site, sun 35°, new harness `CaptureFacility("Research", …)` from four
sides):
- No large building casts a shadow on the ground.
- The only shadows are thin dark lines: the overhead cables' shadows (and other small `Standard`-path objects), running
  across walls and roofs. These are the "shadows through buildings".

Since plans 216 and 218, facility materials are built on the original scenery shaders (`KSP/Scenery/Diffuse`,
`Specular`, `Emissive/Specular`, `Bumped Specular`, `Bumped`, …; `FacilityMaterialBuilder.TryBuildOriginal`).
- They have two passes each and no shadow-caster pass.
- They **receive** the sun shadow but never **cast** one.
- Of the R&D building's 102 renderers, 92 use them; all have `shadowCastingMode` On, which does nothing without a
  caster pass.
- The 8 `KSP/Scenery/Decal/Blended` renderers do have a `ShadowCaster` pass, so flat decal overlays cast shadows they
  should not.

**Live finding (later 2026-10-14):** the dark lines on walls and roofs are the ground splat's markings showing through
buildings (they vanish when the 17 `Periapsis/GroundSplat` renderers are hidden; hiding the 8 decals changes nothing).
In built-in forward rendering the camera depth texture used by screen-space directional shadows is drawn from
`ShadowCaster` passes. The building shaders have none, so buildings are missing from it and the shadow collector uses
the ground's depth behind them. The proxy therefore must both cast into the shadow map and be drawn into the camera
depth texture; a `ShadowsOnly` renderer may be left out of the depth pass, so it is not used.

## Solution

1. **Shadow proxy.** Add a project shader `Periapsis/ShadowCasterOnly`: a `ShadowCaster` pass plus an invisible `ForwardBase` pass (`ColorMask 0`, `ZWrite Off`, RenderType Opaque, Queue Geometry, so it joins the depth texture), with optional alpha clip
   on `_MainTex` against `_Cutoff` for cutout materials. Header comment: this project's own, no reconstruction.
2. **Wire it in at facility build** (`FacilityModelBuilder`, where the renderer and its materials are assigned).
   - Applies when any of a renderer's materials comes from the original-shader path, except decals.
   - The original renderer gets `ShadowCastingMode.Off` (receives only).
   - A child `GameObject` gets the same mesh, a `MeshRenderer` with `ShadowCastingMode.On` and `receiveShadows` off (not `ShadowsOnly`, see the live finding), and one
     `ShadowCasterOnly` material per submesh, carrying `_MainTex`, its scale/offset and `_Cutoff` where the source has
     them.
   - Static-batching or layer settings are copied from the parent, so it renders and culls with it.
   - `FacilityMaterialBuilder` exposes, per built material, whether it needs a proxy, so the decision is not
     re-derived from shader names in two places.
3. **Decals** (`KSP/Scenery/Decal/*`, and any material the builder classes as a decal): `ShadowCastingMode.Off`.
4. **Parts check.** Plan 216 put parts on the original shaders too. Check whether vessel parts cast shadows with a part
   capture (e.g. `CaptureGround` beside the `Aeris 4A` at sun 35°). If they don't, apply the same proxy in the part
   material path (`MaterialBuilder`); if they do, say why.
5. **Harness.**
   - `CaptureFacility(name, tag, azimuth, elevation, distance)` and `SetSiteShadowCasting(shaderFragment, cast)` are
     already added on this branch.
   - Add `DescribeSiteShadowCasters(facilityFragment)`: per shader, renderer counts by cast mode, plus proxy count.
   - Update `TESTING.md` lines.

## Verification

| Case | Expected |
|---|---|
| `CaptureFacility("Research", …, 0/90/180/270, 25, 160)` at sun 35° | each building casts a ground shadow matching its outline; no cable lines across walls inside a building's shadow |
| `DescribeSiteShadowCasters("Research")` | original-shader renderers cast Off + proxy On; decals Off |
| Frame time at the site overview | no more than ~10 % worse (profiler) |
| Part shadows (Solution 4) | answered 2026-10-14: `CaptureGround("parts-shadow", 12, 40, 0, -15, -15)` beside the `Aeris 4A` at sun 35.8° shows the plane's full shadow on the runway, so parts cast and need no proxy |
| Unity console | 0 errors |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Doubles draw calls into the shadow map | Medium | Shadow-only renderers are cheap; measure; static batching |
| Shadow acne on large flat roofs | Low | Default bias; tune `_ShadowBias` only if the capture shows it |

## Outcome

Owner correction 2026-10-14: the lines across walls were ground markings, not cable shadows. Hiding the 8 decals left
them; hiding the 17 `GroundSplat` renderers removed them. That led to the depth-texture cause recorded above.
Implemented by Sonnet. Live at sun 35° with `CaptureFacility("Research", …, 0 / 270, 25, 160)`: no markings on walls or
roofs, and each building casts a ground shadow. `DescribeSiteShadowCasters("Research")`: 68 renderers; every
original-shader renderer and all 8 decals are cast Off; 30 proxies cast On. Unity console: 0 errors. Not measured:
frame-time cost at the site overview.
