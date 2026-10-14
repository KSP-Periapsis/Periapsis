# 226-water-ripple-scale.md — Sea ripples sized in metres and fixed to the planet

**Status:** DONE (2026-10-14). Ripples are sampled in body-fixed metres (~25 m and ~9 m sets) and fade out below the pixel; the moire is gone.
**Branch:** `226-water-ripple-scale`
**Fixes:** owner report 2026-10-14 "the water looks very dizzying, as if it is overtiled".

## Goal

Seen from the runway, from a climbing plane or from orbit, the sea reads as calm water with ripples of a believable
size that stay put on the surface as the camera moves; no shimmer.

## Problem

`unity/Assets/Periapsis/Shaders/Water.shader` perturbs the normal with sines of `worldPos × _RippleFrequency`
(12, set in `BodyRenderer.CreateWaterMaterial`). The shader's own comment warns the frequency is per world unit and
"depends on the body's world scale". Measured live 2026-10-14 at the site: `WorldScale.Factor` = 1, so world units
are metres and the ripple wavelength is 2π/12 ≈ **0.52 m**, far below a pixel at any viewing distance beyond a few
metres: the pattern aliases into moiré. And `worldPos` is camera-relative (the anchor moves with the camera), so the
pattern slides across the sea whenever the camera moves. In orbit (factor ~1e-6) the same 12 is ~0.5 Mm, so the
behaviour changes with zoom.

The water meshes are the quadtree chunks' `TerrainChunkWater` children (`TerrainQuadtreeRenderer`), vertices in the
body mesh space where the body radius is 0.5 (`displayRadius: 0.5`), so `objectPos × 2R` is body-fixed metres.

## Solution

1. **Body-fixed metres.** The vertex stage passes `objectPos × _MetresPerUnit` (a new property, = 2 × body radius,
   set per body in `BodyRenderer` when it creates the water material; `CreateWaterMaterial` takes the radius). The
   ripple samples that position, so waves are fixed to the planet and independent of `WorldScale.Factor`. Float
   precision at ~600 km is ~0.06 m, fine for wavelengths of metres.
2. **Frequency in radians per metre.** `_RippleFrequency` reinterpreted per metre; default wavelength ~25 m
   (frequency ≈ 0.25), a second octave allowed if it reads flat. Speed unchanged in spirit.
3. **Anti-alias fade.** Scale the ripple amplitude down to zero as its screen-space frequency approaches the pixel
   (`fwidth` of the ripple phase: full at < 0.25 rad per pixel, zero at ≥ 1), so distant and orbital water is smooth
   rather than shimmering.
4. Shader comments updated (the "cycles per world unit" warnings go; cite plan 226).

## File Changes Summary

| File | Change |
|---|---|
| `unity/Assets/Periapsis/Shaders/Water.shader` | Body-fixed metre position, per-metre frequency, fwidth fade |
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | `CreateWaterMaterial(radius)` sets `_MetresPerUnit` and new frequency |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | none expected: `CaptureGround` already renders the sea from the site |

## Implementation Order

One milestone: shader + material, then live captures from the runway edge, 500 m and 5 km up.

## Verification

| Case | Expected |
|---|---|
| `CaptureGround` toward the sea from 2 m, 60 m, and pitched down from 500 m | calm ripples, no moiré |
| Two captures 1 s apart with the camera moved 20 m sideways | ripple pattern stays put on the water |
| Map/orbit view | sea smooth, no shimmer |
| Unity console | 0 errors |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Ripple look is invented (no reference texture, plan 009 provenance) | Low | Tuned by eye; documented as such |
| fwidth on the sphere's horizon may fade ripples near the coast camera | Low | Check the 2 m capture |

## Outcome

Implemented by Sonnet (body-fixed metres, 0.25 rad/m, `fwidth` fade); a second smaller ripple set on skewed axes was
added in review because the first alone read as regular parallel stripes. Live, `CaptureGround` 6–7 km out over the
sea from 300 m and 20 m (sun 40°): the old shader shows dense moiré across the whole sea (the reported "overtiled"
look); the new one shows ripples close in, smooth water further out. Unity console: 0 errors. The pattern is fixed to
the body by construction (object-space position); not checked from orbit.
