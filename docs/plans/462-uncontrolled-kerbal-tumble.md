# 462-uncontrolled-kerbal-tumble.md - a person nobody controls tumbles and stands up too

**Status:** DONE (2026-10-21). Shared `sim/`; Unity frozen (ADR-017). Branch `462-uncontrolled-kerbal-tumble`. Owner pre-approved; closes the gap listed in plan 454 ("a thrown, uncontrolled person does not tumble or stand up").

## Problem

Plan 442's ragdoll (limp, tumble, rest, stand after `recoverTime`) ran only for the controlled person. A person a vessel threw (plan 454) and was not controlled fell as an ordinary piece, was drawn limp until it landed, and was then held at once, with no tumble and no stand-up.

## Behaviour

- `_limpPersons` (`DemoFreePlaySession.EvaHit.cs`) maps each uncontrolled limp person's vessel index to their `EvaRagdoll.State` (rest clock, spin); it replaces plan 454's `_struckPersons` set (`IsPersonThrown` and `CrewMotionOf(i).Limp` read it). The index remap (control switch, vessel removal) moves it with the other per-index tables.
- A limp person in the bubble is stepped by `StepLimpPerson` instead of the debris step: `EvaRagdoll.Advance` in the body-fixed frame (gravity, bounce and friction on the ground under them from the same probe the controlled step uses, the spin turning the attitude, written to the world's attitude), in `PhysicsMaxStep` sub-steps. After lying at rest for the recover time they stand: the body-fixed point where they lay becomes `LandedBodyFixed` and the upright attitude `_heldAttitudeBodyFixed`, exactly as a person left standing when control switches away; no further step cost.
- They become limp by a vessel strike (plan 454, now starting `EvaRagdoll.Begin` from the thrown velocity) or by landing hard: a person coming down with a closing speed above `EvaLandingStumbleFactor` times the stumble speed and under the fatal speed goes limp instead of being held (`TryBeginLimpOnLanding`, the same rule as the controlled person's landing). Fatal falls are unchanged.
- Control switches carry the state: switching to a limp person makes them limp under control (clock kept); switching away from a limp person leaves them limp in the bubble instead of holding them standing.
- Cost: nothing for idle persons. A standing person is held and is skipped by the bubble step as before; the new work is one `Count > 0` check per bubble pass and, for the few limp persons, one ground probe and one `Advance` per sub-step. Only a person landing (a rare event) pays for the landing check.

## Tests

`EvaUncontrolledTumble462Tests`: a thrown person is limp for at least the recover time (4.0 s measured at 7 m/s) and is then held and not drawn limp; once up they do not drift and their head is up; an uncontrolled person dropped to land at about 9.6 m/s goes limp and stands up, one landing softly is never limp; only the limp person is in the table. `EvaVesselHit454Tests`' thrown-person case now waits long enough for the stand-up. Not covered: a harness photograph of the tumble (no way to drive a vessel at a person without owner input), many persons in range timed (the idle path adds no per-person work, argued above).
