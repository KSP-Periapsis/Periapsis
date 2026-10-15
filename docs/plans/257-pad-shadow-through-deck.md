# Plan 257 — Pad shadow shows through the deck

**Status:** DONE (2026-10-15) — shadow proxies no longer alpha-clip opaque original scenery shaders.
**Branch:** `257-pad-shadow-through-deck`
**Fixes:** "Pad: craft shadow and the pad grid show through the launch platform" (reported by the owner 2026-10-15)

## Problem

With a craft on the pad, its shadow and a copy of the grate's grid drew on the ground several metres below the
deck and showed through it.

## Diagnosis (live, harness captures `ground-pad257*`)

- Sun 32° up, so not a grazing-light artefact (a shadow-fade-at-horizon attempt was tried and reverted).
- Turning off `obj_pad.receiveShadows` removed the ghost; swapping its material to Standard gave correct shadows.
- The deck's shadow proxy (plan 229, `Periapsis/ShadowCasterOnly`) carried `_MainTex` and `_Cutoff = 0.48` because
  the original opaque shader has a stored, unused `_Cutoff`. The proxy clipped on the diffuse alpha, punching holes
  in the camera depth texture; screen-space shadows then sampled the ground below the deck.

## Fix

`FacilityMaterialBuilder.BuildShadowProxyMaterial`: an original shader counts as alpha-tested only when its name
contains "Cutoff"/"Cutout" (Standard still by `_ALPHATEST_ON`). Only `obj_pad` (and a water fallback) had a
clipping proxy before.

## Outcome

Capture `ground-pad257fixed`: the craft's long shadow lies on the deck, no ghost grid. Unity compiles clean.
Not re-checked: other facilities' shadows (none had a clipping proxy apart from the pool).
