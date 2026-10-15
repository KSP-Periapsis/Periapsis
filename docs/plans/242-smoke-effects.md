# 242-smoke-effects.md — Smoke trails, launch smoke and crash smoke

**Status:** DONE (2026-10-14). Engine smoke trails, the launch cloud and crash smoke verified live (see Verification). Project-authored throughout; nothing from the install.

## Goal

Engines leave smoke trails in air (solids heavily, liquid engines lightly, none in vacuum), a launch raises a cloud at
the pad, and crashes smoke.

## Solution

- **Frame (`docs/19`).** The scene is rebased every frame and smoke belongs to the air, which turns with the planet. The
  smoke lives on its own object (`SmokeSpace`) under the primary vessel's body display root (its spinning transform),
  rescaled every frame so one local unit is one metre (`WorldScale.Factor` over the root's world scale). Particles stay
  put over the ground through origin shifts, zoom and rotation. Float precision about one radius from the centre: a
  few centimetres.
- **No particle module.** The project builds without Unity's particle-system module, so `SmokePool` is a small CPU
  pool (drift, drag 0.9/s, growth 0.3 → 1 → 2.5 of start size, fade) drawn as camera-facing quads in one mesh, sorted
  back to front: one draw call. 4,000 puffs at most; when full the most-aged puff is replaced.
- **Shader** `Periapsis/SmokeParticle`: alpha-blended puff (texture generated at run time) times a light colour from
  the sun's intensity (grey at night).
- **Engine trails:** from each active plume (`EngineExhaustEffect.Active`), starting 0.3 of the plume length behind
  the exit. Puffs per second at full throttle, sea level: solid 40, liquid fuel/oxidizer 25, liquid fuel alone 12,
  air-breathing 2, others 0; × throttle × min(1, pressure / 0.3 atm). Sizes 12–16 nozzle radii.
- **Launch cloud:** while the plume can reach the ground (radar altitude < 1.5 × plume length), billows emitted at the
  ground point under the vessel, moving outwards along the ground; stronger the closer the nozzle is.
- **Crash smoke:** on a new `Session.LastImpact` with destroyed parts, a dark burst at the vessel plus a rising column
  for 25 s.
- All rates, sizes and colours are project choices.
- **Harness:** `IgniteAndHold(throttle)` (stage, then hold throttle in the live loop so smoke builds over real
  frames), `DescribeSmoke()`; captures reuse `CapturePlumes`.

## Verification (2026-10-14, Editor, harness)

| Check | Result |
|---|---|
| Smoke space is metres | `SmokeSpace` lossy scale 1.0 with `WorldScale.Factor` 1.0; vessel and puffs about one body radius (601 km) from the centre |
| Trail behind a climbing liquid-fuel rocket (stock lifter, 7 engines) | Continuous puffy column below the rocket from two sides; 1,467 puffs a few seconds after ignition |
| First pass sizes | Puffs 2 m across next to a 40 m rocket: invisible. Enlarged to 12–16 nozzle radii, growing 2.5× |
| Compiles without the particle module | Yes (first draft used `ParticleSystem` and failed: the module is not enabled) |
| Launch cloud at the pad | Seen (follow-up capture after the merge): a column from the pad and haze spreading across the pad surface, 821 puffs about a second after ignition (`IgniteAndHold`, then `CapturePlumes(tag, 1, 1, 0, 2.5)` from the clear side) |
| Crash smoke | Seen (follow-up): a light plane dropped from 300 m onto the runway (impact 174 m/s, 36 of 40 parts lost) leaves a dark cloud over the wreck, about 800 puffs. Follow-up (plan 249): puffs gained a buoyancy term (crash 4-6 m/s², launch cloud 1.5), and the crash smoke now rises as a dark column of several tens of metres |
| Tests | Data 815/815, Sim 2,389/2,389 (no sim change in this plan) |

Time warp: since plan 253 puffs age and drift at the warp rate (frozen while paused, capped at 1 s of smoke per frame). Logged with the unverified items in `known-bugs.md`.
