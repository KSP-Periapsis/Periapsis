# 322 - Plume width from the bell, length from thrust

**Status:** DONE (2026-10-17). Godot head only; Unity is frozen (ADR-017) and keeps `ExhaustRules.Evaluate`.

## Problem

Owner: the flame cones look good but are bigger than the engine bells, most on the swivel (`liquidEngine2`). Causes found: the bell exit was measured as
0.9 x the widest vertex in the bottom quarter of the model below the thrust transform, which picked up the engine shroud (0.63 m on a 0.47 m bell) and,
on a multi-nozzle engine, the neighbours' bells; and the shader then flared the tail up to 3.5 x in vacuum and bulged the sea-level cells by 40 %.

## Rules (shared, `sim/Presentation/ExhaustRules`)

- **Width** = the bell exit radius, constant: independent of throttle, thrust and pressure at the base. `TryMeasureBellExit` now returns the widest
  vertex below the thrust transform within reach (no 0.9 factor); the head leaves out hidden objects, the engine shroud, and vertices nearer another nozzle's
  axis. A rim under 40 % of the thrust-based radius is not a bell: fallback to `NozzleRadiusMetres(thrust per nozzle)`.
- **Length** = `LengthFromThrust(thrust now, p)` = `Lerp(18, 24, p) * 0.3 * sqrt(kN / 200)`, thrust now = nozzle max thrust x throttle. Strictly increasing in thrust.
- **Spread** (tail radius over bell radius) = `SpreadAt(p)`: 1.0 at and above 0.3 atm, 1.2 in vacuum (was 1.08 / 3.5). The one pressure effect left on width; the
  regime (Dense / Bloom at 0.3 atm), diamonds and intensity are unchanged. Shader cell bulge 0.4 -> 0.08.
- `EvaluateFromThrust` is the new entry point (Godot); `Evaluate` stays for Unity.

## Verification

Hand-value tests in `ExhaustRulesTests` (length 7.2 / 5.4 / 14.4 m, throttle scaling, spread 1.0 / 1.2, bell rule). Godot `plumes` gained a census of every stock
engine (see Outcome) and a close-up of the swivel at full throttle.

## Outcome

- **Census** (`plumes` -> `census`, every engine part of the catalogue built and driven at throttle 0.3 / 0.6 / 1.0 at 1 atm): 57 engine parts, **79 nozzles; bell exit measured on 53, thrust-based fallback on 26**
  (parts whose model shows no bell below the thrust transform, or only a stub). Cone base radius (read from the drawn tube's basis) equals the bell exit with **0 error** and changes
  **0** across throttles on all 79; length grows with throttle on all 79 and with thrust over all **236 thrust-ordered neighbours with 0 violations** (length / sqrt(thrust) = 0.0161 throughout).
  Swivel `liquidEngine2`: base radius **0.473 m** (was 0.536 m, the shroud ring), length 4.09 / 5.78 / 7.47 m at 0.3 / 0.6 / 1.0 and 1 atm.
- **Godot `plumes`** (Kerbal X to 30 km): `fails` empty; count mismatches 0 of 5,541 frames; regime switch 7273.59 m; pad clip violations 0; centre plume 4.934 m in its first frame (Unity 4.6 m). `glow` and `launch` exit 0.
- **Screenshot** (viewed): `%TEMP%` run `plumes/effects-plumes-swivel.png` at 943 m: swivel plumes start at the bell lip width, no wider.
- **Tests:** `dotnet test Periapsis.sln` Data 1049, Sim 2903, 0 failed.
- **Limit:** the bell is measured from the model, not from a bell mesh name; engines with unusual mounts (ion, RAPIER nozzles, a tank with a thruster) read 1.5 to 4 x their thrust-based radius and were left as measured.
