# 570 - The kerosene plume: opaque white at the bell, sooty streaks

**Status:** DONE. Godot head only. Branch `570-kerosene-plume`. Related: plans 377, 385, 414, 436, 518, 566.

## Problem (owner design choice, 2026-10-23; an improvement on the original, not a match)

"I am not trying to match the original for flames; I want it closer to realistic, without making it too demanding. Start out with the flame not transparent at all at the bell end, white, with some black streaks that come and go, because most of our engines are kerosene based."

## Solution

`EffectShaders.PlumeLiquid` is the additive plume shader (`Plume`, same tube, brightness and shape) rebuilt with blending instead of addition, so it can be opaque and can darken:

- **Exit:** alpha 1 and white at the bell exit (`opaque = near_gain * exp(-along / (0.6 near_len)) * facing term`), turning translucent (alpha 0.85 at most) and warmer (white, yellow, orange) over the first quarter of the length.
- **Soot:** two low-frequency noise fields, seamless around the tube (periodic in x), one scrolling downstream, one drifting, so streaks form, move and fade; strongest in the outer layer, in the band 3 % to 97 % of the length, scaled by `expand` (0.3 times as much in vacuum, where the plume widens and thins).
- Cost: four value-noise lookups more than the additive shader; no pass, no particle.

`PlumeNodes.SelectLook` picks the shader per plume: only `PlumeStyle.LiquidFuelOxidizer`, not a ring (aerospike) plume. **Unchanged, additive as before:** solid boosters, nuclear (liquid fuel alone), ion, monopropellant, air-breathing, afterburner and shock flames, the ring plume. They use the same `Plume` shader and the 566 near-exit term. `PERIAPSIS_PLUME_LIQUID_OFF=1` draws kerosene plumes additively (baseline for the cost check).

Census (`PERIAPSIS_PLUME_GALLERY=bells`): rows carry `liquidLook` and `exitAlpha`; `PERIAPSIS_PLUME_SEQUENCE=1` saves three shots 0.5 s apart (`effects-bell-<label>-s0..s2.png`).

## File Changes Summary

| File | Change |
|------|--------|
| `godot/Scripts/EffectShaders.cs` | `PlumeLiquid` (blended, opaque exit, soot) |
| `godot/Scripts/PlumeNodes.cs` | `SelectLook`, liquid shader, diagnostic switch |
| `godot/Scripts/PlumeCensus.cs` | `liquidLook`, `exitAlpha`, three-shot sequence |

## Outcome

- `exitAlpha` is 1.0 in every liquid row of the bells gallery (the shader's opaque term is 1 at `along = 0`). The rendered brightness at the exit is 0.88 (Swivel v2, Terrier v2 sea level), as the 3x3 sample there lies partly over the dark bell interior.
- Screenshots (normal quality, full throttle, Terrier v2; the bells gallery view): sea level `scratchpad/out-sea/effects-bell-terrier-v2-s0.png`, vacuum `scratchpad/out-vac/effects-bell-terrier-v2-s0.png`; sequence at sea level `out-sea/effects-bell-terrier-v2-s0.png`, `-s1.png`, `-s2.png` (streaks move and change between them). In vacuum the soot is weaker and the plume wider and warmer-white.
- Frame cost, `-harness plumes` bells gallery, mean frame ms (liquid look / additive baseline): Low 4.75 / 6.03, Medium 5.58 / 5.03. Differences go both ways and are within run-to-run noise (p95 6.7 / 15.1 at Low, 8.1 / 7.7 at Medium).
