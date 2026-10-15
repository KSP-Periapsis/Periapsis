# 241-engine-plumes.md — Engines show their own plume

**Status:** DONE (2026-10-14). A project-authored plume per engine, styled by propellant, sized by thrust, driven by
throttle and ambient pressure. Deferred: the install's own effect models and particle prefabs (`29` §3, §5) are not
used; engine smoke trails are plan `smoke-effects`; multi-nozzle engines got one plume per nozzle in plan 254.

## Goal

A running engine shows a plume that reads as that kind of engine (liquid fuel and oxidizer, solid, nuclear-thermal,
ion, monopropellant, air-breathing), grows with throttle, is tight with shock diamonds in dense air and fans out wide
and faint in vacuum.

## Problem

`EngineExhaustEffect` drew one camera-facing additive quad per engine, coloured by a name/ISP heuristic: a placeholder,
not a plume (backlog stub `engine-flames`).

## Solution

**Route: project-authored, not the original effects.** The owner allowed either. The install's plumes are particle
`.mu` models and prefabs whose runtime behaviour (which game quantity drives each curve) `29` §8 leaves unsettled, and
four of their particle shaders are outside the shader bundle (`29` §5.3). A procedural plume is cheaper (one draw per
engine, no particles), runs on every platform, and needs nothing from the install.

- `Periapsis/EnginePlume` shader: a flared tube along local −Y, additive, bright core seen through the middle (view
  angle), a hot zone at the nozzle, shock-diamond bands scaled by pressure, two-octave scrolling value noise for flicker.
- `EngineExhaustEffect`: style from the first engine module's `PROPELLANT` names; the plume starts at the bell exit
  measured from the model, as wide as the bell (fallback: 0.3 m at 200 kN, growing with √thrust, clamped 0.05–1.5 m); length 18–24 nozzle radii (vacuum → sea level) × (0.4 + 0.6 throttle);
  tail spread 3.5× in vacuum to 1.25× at ≥ 1 atm; diamonds only for liquid-fuel styles. All project choices.
- Axis: the part frame's −Y (`18` §10.9), not the thrust transform's rotation (`18` §10.6). Sizes are metres in the part
  frame, converted through the parent's world scale.
- Pressure: `DemoFreePlaySession.PrimaryAmbientPressureAtm` (new, read-only); every plume uses the primary vessel's
  value.
- Harness: `CapturePlumes(tag, throttle, pressureAtm, azimuthDeg, distanceScale)` forces every plume on and renders the
  vessel from the side in the same call.

## Verification (2026-10-14, Editor, harness)

| Check | Result |
|---|---|
| Plumes point along the thrust axis, from each nozzle (stock four-engine lifter, 8 plumes) | Yes, downwards from all nozzles |
| Sea level vs vacuum (same craft 60 m up, `PlaceOffset`) | Long, tight, banded at 1 atm; short, wide, soft at 0 atm |
| Size in metres, not display units | First pass was scaled by display units (tiny glows); fixed by converting through the part frame |
| Shader compiles; in `m_AlwaysIncludedShaders` | Yes |
| Plume starts at the bell exit, as wide as the bell (owner review: the first version started at the thrust transform, deep inside the bell, and its flare cut through the bell's sides) | Yes. `TryMeasureBellExit` reads the engine model's vertices around the thrust axis: the lowest one sets the start, the widest in the bottom quarter the radius (reach 2× the thrust-based radius, ≥ 0.6 m, so a twin's other nozzle is ignored) |
| Tests | Data 815/815, Sim 2,389/2,389 |

Not checked: a live burn through the sim (the update path from `EngineRunning` is unchanged from the placeholder);
styles other than liquid fuel and oxidizer were not captured.

## Follow-up: plan 250 (2026-10-15, owner review)

- **Black streaks** along plume edges: `pow()` of values rounded just below zero gave NaN, which the blend wrote as
  black. Every `pow` input is now saturated and the output clamped; an isolated plume render has 0 near-black pixels.
- **Too bright / hard-edged:** base intensity lowered (liquid 0.22, solid 0.5), and the brightness fades to zero where the
  view grazes the tube, so the plume reads as glowing gas rather than a lit cone.
- **Vacuum plume too dim:** the wide vacuum bloom spreads the same light, so vacuum brightness is now ×2.2 at 0 atm,
  falling to ×1 at 1 atm (was ×0.55).

## Follow-up: plan 251 (2026-10-15, owner review) — three pressure regimes

- **Sea level (1 atm):** under-expanded. Shock diamonds, and the column swells into rounded cells between them (vertex
  bulge up to +40 %, peaking halfway between diamonds, fading along the plume). The tube now has 60 rings so the cells
  curve.
- **Around 0.3 atm (`StraightPressureAtm`):** a straight column, no diamonds (spread 1.08).
- **Below:** blooms outward to 3.5× in vacuum. Diamonds fade in only above 0.3 atm.
- Harness: `CapturePlumeRegimes(tag)`.

## Follow-up: plan 254 (2026-10-15) — one plume per nozzle

An engine whose thrust-transform name occurs several times in its model gets a plume at each, sized for its share of
the thrust; the part's first plume passes every update on to the others (`EngineExhaustEffect.Siblings`). The stock
lifter now draws 10 plumes (was 8): its multi-nozzle engine shows three, each starting at its own bell.

## Follow-up: plan 255 (2026-10-15) — plumes stop at the ground

Each update casts a ray from the bell exit along the exhaust; the first hit that is not under any `Vessel_N` root (terrain,
the pad, buildings) caps the plume length (at least 2 nozzle radii). On the pad the outer engines' plumes stop at the deck
about 1 m below, and the centre engines' run 11 m down the flame trench; the launch cloud does the spreading.

