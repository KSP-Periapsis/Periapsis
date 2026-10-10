# 156-eva-jetpack-on-ground.md — holding jetpack-up no longer sinks a standing person through the ground

**Status:** DONE (2026-10-10). One condition in the EVA step; test; harness readout.
**Branch:** `156-eva-jetpack-on-ground`

## Found by the harness sweep

Capsule on the pad, `Eva()`, then `MeasureEva(0, 0.25, up: 1)` ×3: clearance 0.35 → 0.18 → −0.34 → −1.23 m, i.e. the
person sank through the pad deck; released, they snapped back up 1.67 m. Held for 3 s they reached the −2 m clamp,
then a 27 m "jump" and `crashed`. In orbit the pack pushes the right way (+3.48 m/s per s along local up for up = +1,
−3.48 for −1; new `MeasureEva` readout "… of it along local up").

Cause (`DemoFreePlaySession.Eva.cs`): `onGround` required `input.Up <= 0`, so any up input switched a standing person
to the free-flight step, which has no ground. The pack is 400 N on ~115 kg = 3.5 m/s², against 9.8 m/s² at home.

## Change

Ground contact holds unless the pack's upward acceleration (`JetpackThrustNewtons × min(Up, 1) / mass`, only with
propellant) exceeds local gravity. On a low-gravity body (< 3.5 m/s²) up still lifts off as before.

## Outcome

- Test `Jetpack_Up_TooWeakToLift_KeepsThemStandingOnTheGround` (fails on the old code, passes now). Sim 2043.
- Live, pad: up held 3 × 1 s → on ground, clearance 0.350 m, no propellant used, not crashed; forward + up 2 s →
  walked 2.72 m on the deck.
