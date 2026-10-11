# 170-lift-scale.md — wing lift at the reconstruction-measured scale

**Status:** DONE (2026-10-11). Lift = Cl × liftMach × q × coeff × `liftMultiplier` × 1000, `[P]`; wing drag direction still open.
**Branch:** `170-lift-scale`
**Fixes (target):** known-bugs "Lifting-surface lift scale"; narrows "Planes lift off only at ~200 m/s" and plan 166.
**Evidence:** `docs/observations/OBS-2026-10-11-wing-lift-reconstruction.md` — **`[P]` ceiling** (reconstruction-sourced).

## Why

Periapsis wing lift is 9.6–10.1× below the reference at 100/160/256 m/s, the same factor at every speed (so the Mach
and AoA curves already match; one scale is wrong). Lift-off: reference 92.7 m/s, ours 367 m/s.

## Change

1. Reproduce the single-part reference in a sim test: lone `deltaWing`, 160 m/s, AoA 7°, 500 m air (density
   1.0588 kg/m³, Mach 0.4538, q 13,553 Pa), surface force only → reference lift 87,479 N, drag 11,852 N. Record ours.
2. From that ratio (and the `wingConnector` value, identical in the reference), decide which **one** term of our lift
   formula (`docs/09` "Lift scale `[H]`"; `LiftingSurfaceData.SquareMetresPerLiftRating` = 3.51, no `liftMultiplier`,
   `liftDragMultiplier` on induced drag) is off, and correct only that term. Label `[P]`, cite the OBS. Do not tune
   to the whole-craft numbers; check them afterwards.
3. Check induced/surface drag against the reference wing drag (11,852 N lone; whole-craft wing-drag column).
4. `docs/09` and known-bugs updated in place with the correction and why the earlier reasoning failed.

## Acceptance

- Sim: lone `deltaWing` lift within 10 % of 87,479 N; drag within 25 % of 11,852 N.
- Live: `Aeris 4A` whole-craft wing lift at 100/160/256 m/s, AoA 7° within 15 % of 222/405/546 kN
  (`PlaceAtAngleOfAttack` + `DragBreakdown`); runway lift-off under ~130 m/s with a 10° rotation.

## Outcome (2026-10-11)

Arithmetic, lone `deltaWing` (coefficient 2.0; Cl curve at sin 7° = 0.2401, liftMach(0.4538) = 0.3762, q = 13,552.6 Pa):
- Before: area 2 x 3.51 = 7.02, no multiplier: 0.0903 x 13,552.6 x 7.02 = 8,592 N (ref 87,479, 10.2x low); drag 3.9 N.
- Needed Cl x A = 87,479 / 13,552.6 = 6.455 m2 -> with Cl 0.0903, A = 71.5 = 2 x 35.7, and 35.7 is 0.036 x 1000
  (not 3.51 x anything). So lift = Cl q coeff x liftMultiplier x 1000: 88,123 N (+0.7 %).
- Drag: same 1000 on `liftDragMultiplier`: 0.002733 x 13,552.6 x 2,000 x 0.015 = 1,111 N. Reference 11,852 = 1,111 +
  10,741 (= 88,140 x sin 7°, the lift acting along the wing normal). The tilt is a separate, unmodelled term, so
  lone-wing drag stays 1.1 kN (acceptance 25 % not met; reported, not tuned).
Change: `liftMultiplier` back on lift (`LiftingSurfaceSampler.Sample`), `AreaPerLiftRating` 3.51 -> 1000 (renamed from
`SquareMetresPerLiftRating`), `SampleBodyLift` no longer multiplies by `liftMultiplier` again.
Tests: new `LoneWingLift170Tests`; `BodyLift120Tests` helper drops its own `liftMultiplier`; `ControlSurfaces112M2Tests.Elevon`
default area 2.0 -> 2.0/0.036 (keeps the effective 2 m2); the two `SquareMetresPerLiftRating` assertions renamed.
Not done: live whole-craft `Aeris 4A` check and runway lift-off (needs Unity harness).

## Live check (PeriapsisHarness)

- `Aeris 4A`, gear up, `PlaceAtAngleOfAttack(500, v, 7)`: wing lift **233.5 / 422.6 / 549.8 kN** at 100 / 160 / 256 m/s
  vs reference 222.2 / 404.7 / 546.5 (+5.1 / +4.4 / +0.6 %).
- Runway, `TakeoffReport(30, 1, 70, -0.3)`: rotation at 72 m/s, gear unloaded at ~80 m/s, climbing 2.2 m/s at
  82.9 m/s (reference lift-off 92.7 m/s; before: 367 m/s).
- **Open:** total drag 106 kN at 256 m/s / 7° vs reference 329 kN; the lone wing's missing 10.7 kN is the reference
  applying the surface force along the wing normal (lift × sin AoA). Filed in known-bugs as the next item.
