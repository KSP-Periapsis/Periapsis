# 590 - Jet plume seam

**Status:** DONE. Godot head only. Branch `590-jet-plume-seam`. Related: plans 570, 580.

## Problem

Owner, 2026-10-24: the jet's airstream has a visible seam, a line along the plume.

## Cause

`SharedTube` has duplicated vertices at the seam (UV.x 0 and 1, same position). The additive `Plume` shader sampled its two noise octaves with `v_uv.x * 6.0` and `p * 2.3`: value noise is not periodic, so the noise at UV.x = 0 and at UV.x = 1 differ and a line shows where they meet. Plan 570 fixed this only for the soot of the liquid look (`soot_noise`); every other plume style (jet, afterburner, solid, nuclear, ion, monoprop, shock) and the jet shimmer (`JetShimmer`, 5 cells) still had it.

## Fix

`tube_noise(p, per)` in `EffectShaders.cs`: value noise whose cell index wraps every `per` cells in x. `Plume` uses 6 cells around the tube for octave one and 12 (x scale 2.0, a whole multiple) for octave two; `JetShimmer` 5 and 10. The y scale of the second octave keeps its 2.3 / 2.1. Geometry, normals and the facing term were already continuous (`abs(dot)` of the shared smooth normal).

## File Changes Summary

| File | Change |
|------|--------|
| `godot/Scripts/EffectShaders.cs` | `tube_noise` in `Plume` and `JetShimmer`; both octaves periodic |

## Outcome

- Noise at UV.x = 0 and 1 now evaluates identically (the cell index is taken mod the period, the fractional part is the same), so the seam is gone by construction for every style that uses `Plume` (and `PlumeLiquid`, built from it) and for the shimmer.
- Before/after pictures, `-harness plumes` with `PERIAPSIS_JET_LOOK=1`: `scratchpad/out590jetbefore/` and `scratchpad/out590jetafter/` (`jet-look-*`). In the harness's close and wide views the additive plume was not drawn (only the engine), so those pictures do not show the seam either way; the check is by construction, not by a pixel difference.
