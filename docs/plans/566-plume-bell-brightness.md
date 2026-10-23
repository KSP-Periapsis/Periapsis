# 566 - The plume is brightest at the bell exit

**Status:** DONE. Godot head only. Branch `566-plume-bell-brightness`. Related: plans 241, 322, 377, 385, 414, 436.

## Problem (owner, 2026-10-23)

"I do not feel like the rocket flame is bright enough at the bell end." Expected (original): the core is brightest at the nozzle exit and fades along the length.

## Findings

- The plume shader's brightness is `intensity * (fade * (0.35 + 0.65 core) * ... + hot * 1.5 * core)`. A liquid engine's `intensity` is 0.22, and `hot = exp(-10 * along)` falls over the first tenth of the length. On an 8 m plume that is a short, modest spot; against terrain the exit reads as pale beige, not white-hot.
- Measured (`PERIAPSIS_PLUME_GALLERY=bells`, rendered frame, largest channel, 3x3 mean along the axis from the exit to 80 % of the length): the profile at the exit is 0.7 to 0.9, dips 1 % along (the bell's own shadowed rim), peaks around 3 % and falls. There is no alpha ramp from zero and no soft-particle fade; the peak is just weak and not white.

## Solution

`EffectShaders.Plume` gets a `near` term: `near_gain * exp(-along / near_len)`, added at 2.2 times the core weight and mixing the colour toward a warm white. `near_len` is set per plume in `PlumeNodes.Apply` to 1.5 nozzle radii over the length (clamped 0.02 to 0.3), so the spot spans about two bell widths on any engine. It is smooth (no edge). Aerospike ring plumes keep their own look (`near_gain` 0).

Census tooling: the bells gallery rows now carry `brightnessAlongAxis` (11 samples at 0, 1, 3, 6, 10, 15, 20, 30, 45, 60, 80 % of the length) and `PERIAPSIS_PLUME_AMBIENT_ATM` sets the pressure (0 for vacuum).

## File Changes Summary

| File | Change |
|------|--------|
| `godot/Scripts/EffectShaders.cs` | Near-exit white-hot term |
| `godot/Scripts/PlumeNodes.cs` | `near_gain`, `near_len` uniforms |
| `godot/Scripts/PlumeCensus.cs` | Brightness profile, ambient override |

## Outcome

Rendered brightness along the axis (largest channel of the frame, 11 samples from the exit to 80 % of the length), bells gallery, normal quality, full throttle, `fails` unchanged from `origin/main` (two pre-existing census fails):

| Engine | Before, sea level | After, sea level | After, vacuum |
|---|---|---|---|
| Swivel v2 | .82 .80 1.0 .88 .80 .72 .89 .57 .49 .13 .10 | .82 .80 1.0 .88 .79 .71 .84 .55 .47 .13 .10 | .94 .91 1 1 1 .95 .85 .71 .50 .39 .10 |
| Terrier v2 | .78 .72 .96 .90 .80 .75 .77 .57 .47 .49 .31 | .78 .71 .96 .90 .81 .76 .79 .57 .47 .50 .31 | .95 .92 .92 1 1 .96 .85 .67 .51 .38 .35 |
| Skipper | .90 1 1 .89 .81 .72 .83 .16 .10 .25 .26 | .89 1 1 .90 .82 .73 .82 .16 .10 .25 .26 | 1.0 .99 1 1 1 .98 .87 .69 .15 .14 .33 |

The measure is limited: the display clips at 1.0 across the first 3 to 10 % of the length, and the first samples lie over the dark bell interior and the sky, so the frame cannot show a peak at the exit above the clip. The near-exit term changes the frame by under 0.01 at the gallery's framing (the exit is already near the clip); it adds energy for the unclipped cases (a throttled engine, a dim background) and makes the white-hot spot span two bell widths on every engine. No alpha ramp or depth fade hides the exit (none found in the shader). Screenshots: `before` and `after` crops of the Terrier v2 look the same at this framing. This plan is therefore a modest change; a larger look change (clip-free HDR core or bloom on the plume) needs the owner's reference.
