# 442-kerbal-ragdoll.md - a person who hits something at speed goes limp and tumbles; the runway-edge hover

**Status:** DONE (2026-10-20). Godot head and shared `sim/`/`data/`; Unity frozen (ADR-017). Branch `442-kerbal-ragdoll`. Owner pre-approved the plan.

## Request

1. "Kerbals when hitting something at speed should ragdoll as they do in the original": above an impact speed they go limp, tumble under physics without control, then stand up after coming to rest.
2. (Coordinator, same plan) A person who runs off the runway edge kept running in the air at the old height instead of dropping to the terrain.

## Install data (read at runtime from the person part's `KerbalEVA` module)

`stumbleThreshold 3.5`, `recoverThreshold 0.6`, `recoverTime 3` (also `hopThreshold 2`, `splatThreshold 150`, `crashTolerance 50`, unused here). `EvaSuitSpec` (data) reads them (`StumbleThreshold`, `RecoverThreshold`, `RecoverTime`, defaults the same numbers). The units are a reading **[P]**: the impact speed in m/s above which they go limp, the speed in m/s under which they count as at rest, and the seconds at rest before they stand.

## Behaviour

- `sim/Physics/EvaRagdoll.cs`: pure state machine. `Triggers(closing, settings)`, `Begin(velocity, up, facing)` (limp, spinning about the axis that rolls them along their motion), `Advance(...)` (gravity, bounce, ground friction and spin damping against a ground hit, the spin turning the attitude; lying still (touching, slower than the rest speed) for the recover time sets `Recovered`). Bounce 0.25, friction 2.5 /s, spin damping 3 /s, spin 1.4 rad/s per m/s (at least 2 rad/s) are our own tuning **[H]** (`EvaRagdoll.Tuning`).
- Session (`DemoFreePlaySession.Eva.cs`): while limp, `StepEva` reads no input (gravity and the ground only), the limp step replaces the walk, swim and free steps, boarding and grabbing a ladder are refused ("knocked out for the moment"), `EvaLimp` is public. Triggers: a facility contact (vessel or building) above the stumble speed itself (`ConsumePendingFacilityContacts`), and a landing above `EvaLandingStumbleFactor` (2, **[H]**, tune in one place) times it, so a jump's own landing (4.9 m/s home) and a one-metre step down are not a fall, a drop of about 2.5 m is. The death rule is unchanged and checked first: above `CrashSpeedMetresPerSecond` (12 m/s) they are killed as before and never tumble.
- Figure: `CrewMotion.Limp` selects the weightless clip (`suspended`, no clip carries a ragdoll) and the body turns with the sim attitude, which the figure already follows. The stand-up is the upright snap of the ground step plus the idle clip.

## The runway-edge hover

Cause (found by reading, not reproduced on the real runway): with no wheel report a vessel's ground probe assumes the levelled paving plane everywhere inside a levelled site (plan 220), about 1 m above the drawn grass. A person has no wheels and never gets a report, so inside the whole site their "ground" was the paving plane: past the runway edge they ran on at paving height over the grass. A plain sampler-free ledge (the previous probe in the tests) never reproduced it, which is why the sim looked correct there.

Fix: `DemoFreePlaySession.EvaContactProbe`. With a facility collision world attached (the head's runway, pad, buildings; also island and anomaly worlds) the person stands on what `WorldGroundProbe` (new, `sim/Collision`) finds there, preferred within the usual tolerance, and otherwise on the drawn terrain (`ContactProbe(body, allowPavingAssumption: false)`). With no world (headless) the old assumption stays. Not verified in the running game (no harness run here): the test builds a slab world.

## Tests

`EvaRagdoll442Tests` (state machine thresholds, recovery clock, no clock in the air or while sliding, install keys read, a hard landing in a session goes limp, ignores keys, stands up; a small drop does not; a fatal landing still kills) and `EvaLedge442Tests` (stepping off a deck edge drops to the lower ground and stands there, walking and running, 1 m and 6 m; a collision-world slab is ground only where it is). Full `dotnet test`: Data 1375, Sim 4277 passed. Install-backed tests returned early (no install env var in this run).

## Not done

- (Plan 454 did this.) A vessel driven into a person (moved by the other vessel's step, not a contact the person's own step sees) did not throw them.
- Visual check of the tumble in the Godot head, and the runway edge in the running game.
