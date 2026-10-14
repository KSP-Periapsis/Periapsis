# 235-no-shadow-for-transparent.md — See-through facility surfaces cast no shadow

**Status:** DONE (2026-10-14). Facility materials drawn see-through (alpha, additive, translucent, particles, transparent
queue) never get or contribute to a plan-229 shadow proxy.
**Fixes:** owner report 2026-10-14, "weird artefacts around the lights on the runway" (a regression from plan 229).

## Problem

Plan 229 gave every original-shader facility renderer a shadow proxy. Two paths made the runway lights cast solid
shadows from their glow geometry, drawn as dark bands across the runway and grey boxes around each light:
- the four `model_runway_new_fx_flare_wide_01` glow quads (`KSP/Alpha/Translucent Additive`, 16 × 16 m) were classed
  as needing a proxy;
- the `Section*_lights` / `End*_lights` meshes mix an opaque housing with `Legacy Shaders/Particles/Additive` glow
  submeshes. The housing triggered a proxy of the whole mesh, and the proxy cast the glow submeshes too, since only
  decals were skipped.

## Solution

`FacilityMaterialBuilder.IsSeeThrough(shader, material)` is true for a shader name with `Alpha/`, `Additive`,
`Translucent` or `Particles`, or a render queue above `GeometryLast`. Such materials are classed like decals (they never
cast), and `BuildShadowProxyMaterial` skips them inside a mixed renderer's proxy.

## Outcome

Live (runway, sun 35°): `DescribeSiteShadowCasters("Runway")` goes from 20 proxies to 16. `CaptureGround` at 25 m and 4 m
shows the lights as glows on clean asphalt, with no bands and no boxes. Unity console: 0 errors. Buildings still cast
(plan 229's captures unaffected: only see-through materials changed class). `dotnet test` not affected (Unity scripts only).
