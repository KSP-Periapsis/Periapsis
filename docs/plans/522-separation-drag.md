# Plan 522 — A separated stage keeps its drag

**Branch:** `522-separation-drag`. **Reported (owner, 2026-10-22):** at about 2 km a capsule separated from a stage of three
fuel tanks and a swivel slows almost at once while the stage keeps flying a long way.

## Problem

Measured first (`SeparationDrag522Tests`): Mk1 pod (840 kg) on a decoupler, three FL-T400 and a Swivel (stage 8,290 kg
with fuel), 2 km, 200 m/s air-relative straight up, stage fired.

| t after split | pod drag decel | stage drag decel | pod force | stage force |
|---|---|---|---|---|
| 1 s | 9.53 m/s2 | 1.76 m/s2 | 8.0 kN | 14.6 kN |
| 2 s | 8.05 | 1.56 | 6.8 kN | 12.9 kN |
| 3 s | 6.94 | 1.38 | 5.8 kN | 11.5 kN |

The drag per mass differs by 5.4 (mass ratio 9.9, so the stage's CdA is about 1.8 times the pod's: a longer cylinder with a flat
decoupler face forward; both vessels get full per-part aero, so the two hypotheses "debris gets no drag" and "pod cube too high"
are not the cause in the first seconds). Two real causes were found:

1. **Debris is packed back onto rails 350 m from the primary** (`VesselActivationRanges.OrbitPackMetres`, the *orbit* row), and
   rails have no atmosphere. The capsule brakes harder, so the stage pulls ahead; at 350 m (about 12.5 s here) its drag fell to
   zero (`-0.02 m/s2` at t = 13 s, 376 m) and it coasted. The stock table (docs/09 section 1.4.7) has a `flying` row: unpack 2000 m,
   pack 25000 m.
2. The pod tumbles (a free capsule pitches over after about 3.5 s: the Z axis goes from 1.00 to 0.02 against up at t = 6 s, drag
   force 5.9 kN, 7.2 kN, then 2.5 kN as it turns), while a debris piece keeps its stored attitude and never tumbles. This is a
   known simplification (`StepDebrisInBubble`: the attitude "is not integrated"), left as is: debris attitude dynamics are a
   separate feature. [H] the owner's picture of "stage flies on" is the sum of both.

## Fix

In `MaintainNearbyPhysics`, a vessel whose position is inside the atmosphere (altitude below the body's atmosphere top) uses the
flying row: unpacks within 2 km, packs beyond 25 km. Constants in `VesselActivationRanges`.

## Outcome

Same fixture after the fix: stage drag decel stays positive past 350 m (0.11 m/s2 at 13 s, 0.05 at 14 s, 456 m separation; it
is small only because the stage has slowed to 62 m/s). Test `Capsule_and_stage_decelerate_by_their_own_drag_over_mass` asserts
the stage's drag deceleration stays above 0.05 m/s2 for 12 s (it was -0.02 at 13 s before). Lone-pod run
(`Lone_pod_drag_is_smooth_over_ten_seconds`) prints the pod alone for comparison (same 9.45 m/s2 at 1 s as the pod after the split).
Not grounded in install data: the absolute drag figures ([H], no original-game reading); the 5.4 ratio follows from the install's
drag cubes.
