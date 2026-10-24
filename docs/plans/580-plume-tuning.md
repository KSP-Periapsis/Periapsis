# 580 - Kerosene plume tuning: faster streaks, opaque at the bell

**Status:** DONE. Godot head only. Branch `580-plume-tuning`. Follows plan 570.

## Problem (owner, 2026-10-24)

"The streaks move too slowly downstream. The top of the flame towards the bell is still transparent: I can see the centre of the bell through it."

## Diagnosis

Plan 570's opaque term was `exp(-along / (0.6 near_len))` times a facing term: about 0.1 one bell width down, so a slanted view up the bell looked through the plume where it had already thinned. The sooty zone also started at 3 % of the length, inside the white part, and the dark streaks showed the bell through their lower alpha. The 570 `exitAlpha` check read the shader term, not pixels.

## Solution (`EffectShaders.PlumeLiquid`)

- Opaque plateau (alpha 1, white) from the exit to `1.6 near_len` (about two bell widths), a smooth fade to `3.6 near_len`; the facing term now only thins the very silhouette (`smoothstep(0, 0.06, facing)`).
- Soot zone starts at `1.8 near_len` (after the white part), full by `3.8 near_len`.
- Streak scroll: 2.2 to 16 (7x) and the second field 0.9 to 7.
- Census: `PERIAPSIS_PLUME_VIEW=below` puts the camera under and beside the bell looking up; each row carries `mouthBrightFraction`, the share of pixels in a disc of 0.7 bell radius at the exit that are bright (largest channel above 0.6).

## Outcome

- Pixel check, view from below (`-harness plumes`, `PERIAPSIS_PLUME_GALLERY=bells`), `mouthBrightFraction`, 570 look to now: swivel 0.40 to 0.92, swivel-v2 0.32 to 1.0, reliant 0.48 to 1.0, reliant-v2 1.0 to 0.96, terrier 0.63 to 0.93, terrier-v2 0.07 to 0.90, spark 0.17 to 0.90, poodle, skipper, mainsail 1.0 (skipper was 0.25). NERV is the additive plume and not part of this.
- Pictures (normal quality): below `scratchpad/o580below2/effects-bell-terrier-v2.png`; side sequence `scratchpad/o580side2/effects-bell-terrier-v2-s0.png`, `-s1.png`, `-s2.png`.
- Cost: no texture lookup or noise call added (the same shader, constants and one smoothstep changed); not re-measured.
