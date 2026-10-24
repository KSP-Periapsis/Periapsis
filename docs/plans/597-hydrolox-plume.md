# 597 - Hydrolox plume for four engines

**Status:** DONE. Godot head and one table in `sim/`. Branch `597-hydrolox-plume`. Builds on plans 570 and 580.

## Decision (owner, 2026-10-24, realism over the original)

"A few engines, Poodle, Skiff, Rhino and Vector, are modelled after real engines that are hydrolox; change their plume colours and remove the black streaks." An owner design choice that departs from the original game; the other engines keep the kerosene look.

## The parts (config titles; the table is ours, no config is edited)

`ExhaustRules.HydroloxPartNames`, matched by part name:

| Title | Part name |
|---|---|
| RE-L10 "Poodle" (both generations) | `liquidEngine2-2_v2`, `liquidEngine2-2` |
| RE-I2 "Skiff" (Making History) | `LiquidEngineRE-I2` |
| Kerbodyne KR-2L+ "Rhino" | `Size3AdvancedEngine` |
| S3 KS-25 "Vector" | `SSME` |

The Vector lists liquid fuel only (`LiquidFuelOnly` style, so it never had the 570 look); the hydrolox look applies in either liquid style.

## Solution

`EffectShaders.PlumeHydrolox`, built from the additive plume (same tube, noise and diamond bands) as a blended shader: a faint blue-violet haze (alpha at most 0.26, times `1 - 0.9 expand`, so almost invisible in vacuum), no soot, a small opaque white-blue core from the exit to about 0.55 of `near_len` (580's plateau is not used), and shock diamonds as narrow bright rings (`pow(bands, 9)`, `diamonds` uniform, so sea level only). Colours `ExhaustRules.HydroloxColours`. `PlumeNodes.Hydrolox` (from the part name) picks the shader and colours. Harness: `PERIAPSIS_PLUME_GALLERY=hydrolox` (four engines and two kerosene ones) with `PERIAPSIS_PLUME_AMBIENT_ATM` 1 or 0.

## Outcome

- Pictures (normal quality, `-harness plumes`): sea level `scratchpad/o597sea5/effects-hydro-{vector,rhino,poodle,skiff}.png`, vacuum `scratchpad/o597vac5/...`; kerosene beside them `effects-hydro-kerosene-{swivel,mainsail}.png` in the same folders.
- Cost: no texture lookup or noise call added to the plume shader (a few arithmetic terms replace the old tail); not re-measured, within noise by construction.
