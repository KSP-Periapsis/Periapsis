# 646 Transonic collars and re-entry plasma

**Requested:** owner, 2026-10-24 (replaces the look of plan 610). Godot head only, cosmetic only. Approved in the request; no task doc (one session did the whole plan).

## Goal

1. **Transonic:** "sonic effects really looks bad, they should only be short and on the sharpest corners". The long full-craft cone of plan 610 goes; short white
   condensation collars sit right behind the sharpest outline steps along the flow (a diameter step, a fairing shoulder), in a narrow transonic band only.
2. **Re-entry plasma** ("we are missing re-entry flames, well plasma really"): a glowing sheet hugging the windward surfaces with a thin bright edge at the hull,
   flowing back along the body, streaks curling off protrusions, the hull itself mostly dark; scaled by the install's `aeroFX` thresholds; violet in thin upper air,
   more orange deeper down. From far away (map distance) a bright blue-white point with a long amber trail. An ablating heat shield sheds glowing sparks at its
   real ablation rate. The plasma blackout game option is a separate later plan (`backlog/plasma-blackout.md`); this plan exposes the intensity value it needs.

## What was built

- **Rules (`sim/Presentation/AeroFxRules.cs`):** `AeroFxLevels` gains `Warmth` (0 violet .. 1 orange, from the air density on a log scale between
  `VioletDensity` 0.00015 and `OrangeDensity` 0.003 kg/m3, `[H]`). Condensation is only the transonic burst (`CollarMach` 1.0, `CollarWidth` 0.1, `[H]`: visible
  from about Mach 0.85 to 1.15) faded by the config's two condensation densities; the supersonic white share is gone. Plasma is a saturating law,
  `(1 - exp(-45 s)) * orange` (`PlasmaGain` 45, `[H]`), with `s` the data-driven strength (`aeroFXVelocityExponent`, the two-term density sum) and `orange` the smoothstep
  between the config's thermal Mach pair 2.5 and 3.75, so the thresholds are the install's. The thin-air fade of `aeroFXDensityFadeStart` is a square root now
  (the violet glow of the upper air still shows; it was linear before plan 646 made it visible at all). A 2.5 km/s capsule at 40 km reads 0.65.
- **Outline (`godot/Scripts/CraftFlowProfile.cs`):** the largest radius round the flow axis at 32 steps from the front to the tail, the (at most three) sharpest growing
  steps going aft, and the reach of 8 sectors round the axis, worked from the drawn meshes' boxes in the vessel's frame (a round part's box corners are 41 % out, a
  fin's face centre misses its tip: radius = max(face centre, 0.75 corner)). Redone when the part count changes, every 240 frames, or when the flow turns by 2 degrees
  relative to the craft (at most every 5 frames), and only while an air effect shows.
- **Collars (`MachFxNodes.cs`):** at most three soft ellipsoids of mist (one mesh, one material), the front at the step, a third wider than the larger side, 1.1 radii long,
  noise-torn and flickering, dense where they face the viewer and soft at the edge. Per frame: one transform each, parameters written only on change.
- **Plasma (`PlasmaFxNodes.cs`):** one group under the vessel's parent, one transform write a frame, parameters on change. Three lathed shells of the outline made in the
  vertex shader (the radius by step is a 32 x 1 half-float texture): the *inner* layer hugging the hull (blue-white, brightest at the silhouette and the bow, the "thin bright
  edge"), the *outer* layer standing off ahead of the windward face as a curved shock shell and hugging the body behind (violet to orange by warmth, amber towards the tail),
  and a soft *haze* layer; a converging **wake** tube; eight **rim streamers** (ribbons that start at each sector's farthest reach and curl outward, stronger where a sector
  sticks out beyond the rest: a fin or flap); streaks scroll aft in every layer. Far view: a camera more than 20 craft radii away adds a billboard point (blue-white, halo and
  cross) and a trail (white to amber) both sized by the distance so they stay some pixels wide. `PlasmaFxNodes.Intensity` is the smoothed plasma strength (the blackout option's value).
- **Sparks (`PlasmaSparks`):** a pool of 96 billboard points in the craft's frame, streaming aft at 10 to 40 m/s for 0.35 to 1.25 s (an honest air-frame trail would be kilometres long at
  orbital speed, so the first version of them, in the body's frame, could not be seen from the craft), emitted at the part with the highest ablator loss. The rate is the ablator units dropped per second of game time read from `ThermalReadouts` every quarter second (times 30 sparks a unit, at most 90 a second,
  none above 5x warp). Nothing alive means nothing drawn and no work. `PERIAPSIS_PLASMA_SPARKS=<units/s>` forces a rate for pictures.
- **Harness:** `PERIAPSIS_AEROFX_SCENE="altitude:speed:descentDegrees:noseIntoFlow"` (`AeroFxScene`, with `-harness pad-idle`, `-site pad` or `-site orbit`) holds the craft in the air at
  that height and speed with the session's own drag and heat running, `PERIAPSIS_AEROFX_HIDE_HUD=1` hides the HUD, `PERIAPSIS_FX_SHOTS` (plan 473) takes the pictures,
  `PERIAPSIS_PLASMA_FX=0` / `PERIAPSIS_MACH_FX=0` turn the effects off, `PERIAPSIS_MACH_FX_FORCE="cond:plasma:orange[:warmth]"` forces levels.

## Against the heat tint (plans 265, 295, 578)

Unchanged in principle: the part tint is a part's own temperature over its limit, drawn on its meshes; the plasma is the air's and is drawn outside the craft, so a part that glows
under it adds to it. The plasma has no per-part work at all.

## Measured

Tests: `AeroFx610Tests` (8): nothing below Mach 0.7 or without air, the collar band is narrow and there is no supersonic white (above 0.9 at Mach 1.0, above 0.2 at 0.88, under 0.02
at 1.3 and 0.75, none at Mach 3), a capsule at 2.5 km/s in the upper air shows a clear sheet, the colour is monotonic in density from violet to orange, no plasma below the config's
thermal Mach, the existing density and Mach-band checks.

Cost, `-harness launch` (Kerbal X, 30 s, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=1`), the worst case with collars and plasma forced on the whole run
(`PERIAPSIS_MACH_FX_FORCE=0.6:0.9:1:0.6`) against both effects off: frame mean 7.62 against 6.44 ms (the whole difference is the GPU's overdraw of the additive shells over the
screen-filling rocket; one run each), p95 14.5 against 13.0 ms, `fx.mach` scope 237 ms over the run against 11.6 ms (about 0.13 ms a frame). Real flight pays this only in the Mach 0.85 to 1.15
and re-entry bands.

## Outcome

Built as above. Pictures: the capsule (`mk1pod` with `HeatShield1`) coming in heat shield first at 2.5 km/s, 42 km, 8 degrees down, real session; the Mach 1 rocket (`GDLV3`) at 9 km, 300 m/s,
nose first: the collar sits behind the nose cone's shoulder as in the photographs. `[H]` items: the collar band, the plasma gain and the density to colour mapping, the shapes (the original's
look is a particle sheath, so these are project-chosen), the 30 sparks per ablator unit. Known limits: the outline is boxes, so a very concave craft gets a shell round its convex outline; the
spark emitter is the part with the highest ablator loss (the front of the craft when none is known). The capsule at 2.5 km/s does not ablate in the first 25 s of a held state (the shield warms from 290 K to
630 K with the ablator untouched), so its picture forces the spark rate (`PERIAPSIS_PLASMA_SPARKS=1`); a real burn was checked at 3.4 km/s and 38 km, 3 degrees down, 38 s in: the shield at 2270 K,
the ablator at 193.6 of 200, the rate read 0.73 units a second and 8 sparks were alive (then at 8 per unit, now 30).
