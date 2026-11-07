# 1551: the suicide-burn cue keeps a margin and counts down with the clock; a destroyed craft leaves no marker behind

**Fixes:** two owner reports of 2026-11-07.

## 1. The cue put the craft on the ground at 31 m/s

Owner: following the landing aid's suicide-burn cue on the moon, the craft hit the ground at 31 m/s ("a tiny bit off, maybe give it a margin?").

The cue's model, checked item by item (`LandingPrediction.SuicideBurn`, `DemoFreePlaySession.Landing.cs`):

- Thrust: the lit engines' full-throttle thrust at the ambient pressure of the craft's radius (`ThrustAtRadiusNewtons`), the stage sequence's masses and flows from the delta-v rows (plan 980). Right.
- Gravity: the body's pull at the radius the integrated burn has reached, not the surface value. Right.
- Terrain: the burn is to end over the contact radius of the predicted touchdown point, which for a steep descent is the ground under the craft's path. Right for a vertical fall; a shallow arc over rising ground is covered by the new margin.
- Mass loss: covered by the stage rows (a single stage with no rows flies at the present mass, which only errs safe).
- Step lateness: **wrong.** `LandingAids` is recomputed at most every 0.4 s of real time (and the HUD copied the result as it was), so the countdown was frozen between recomputations: up to 0.4 s of real time, more under physics warp, a stale cue. At 80 to 100 m/s that is 30 to 40 m of lateness, which on the moon (net brake 19 m/s squared) is a touchdown at 35 to 40 m/s.
- Spool-up: not modelled (a jet or any engine with `engineAccelerationSpeed` rises as a first-order lag).
- Reaction: none. The cue said "now" and the model took thrust to begin that instant.

Measured before (new test `SuicideBurnFlownTests`, the `Two-Stage Lander` falling straight down from 6 km at 80 m/s onto the moon, the pilot burning at full throttle the instant the cue reads zero, the HUD read at the real-time pace of a game with the old, unaged cue): crashed at **29.6 m/s** (the owner's 31). The `Super-Heavy Lander` happened to be recomputed just before and stopped at 2.7 m.

### Fix

- **The countdown runs with the clock.** The HUD snapshot's `SuicideBurn` is `AgedBurn(burn, computedUt, UniversalTime)`: `SecondsUntilStart` less the time since the aids were computed (the path up to the burn is ballistic, so this is exact until the next recomputation).
- **Margins, as settings** (`data/Settings/LandingAidSettings`, the settings file's `Landing` section, read once when a flight starts, written only when changed; no UI):
  - `Landing.StopMarginMetres` (default 10, was a constant 5): the height over the ground at which the burn is to have stopped the craft.
  - `Landing.ReactionSeconds` (default 0.5): thrust is taken to begin this long after the cue, so the cue is that much earlier.
  - The engines' spool-up is not a setting: `ActiveSpoolUpRate` takes the thrust-weighted spool time of the lit engines (`engineAccelerationSpeed`; none: instant) and the burn's acceleration rises along `1 - exp(-rate t)`.
  - `LandingPrediction.LandingMargins` carries the three into the pure search; without one it flies the old bare model (the margin of plan 386, no reaction, no spool), so the plan 386/980/1423 tests stand.
- Plumbing: `FlightSessionRequest.LandingStopMarginMetres`/`LandingReactionSeconds` -> `FlightSessionBootstrap` -> `DemoFreePlaySession.SetLandingMargins`; `Boot.cs` reads them from `SettingsService.Landing`.

## 2. A yellow square stays on the moon after a crash and Continue

Diagnosis (by `-harness report`, extended to count scene nodes after Continue): the destroyed craft has no parts, so its snapshot has none, and `VesselNodes.Update` fell back to its probe stand-in, an orange 1.6 x 6 x 1.6 m column (`probe`), which stayed on the ground until a quickload rebuilt the vessel. Not a landing-aid, target or map marker (those are 2D overlays or map-only and are cleared with the vessel's state; the other per-vessel markers were read and none outlives the vessel).

Fix: a craft that had parts and has none now takes the new `DestroyedLayout` (nothing drawn); the probe stand-in stays for a vessel that never had parts.

## Outcome

- Flown by numbers (`SuicideBurnFlownTests`, both landers, 6 km, 80 m/s, full throttle from the cue, then a descent at 2 m/s): the pilot who reacts in 0.5 s stops at **7.7 m** (Two-Stage) and **11.7 m** (Super-Heavy) with 0.7 to 0.8 m/s left and touches down at 1.3 and 0.9 m/s; the pilot with no delay stops at 63 and 66 m and touches down at 1.3 and 0.9 m/s. Before: 29.6 m/s, crashed.
- `-harness report -site orbit -orbit-body 6`: after Continue `probeStandIns` 0 (1 before), `primaryDrawnRootChildren` 0.
- Tests: `SuicideBurnFlownTests` (install tier: the two pilots, `AgedBurn`), `LandingPrediction386Tests.Each_margin_starts_the_burn_earlier`, `PhysicsSettingsTests.The_landing_margins_round_trip_and_sanitise`.
- Not done: a UI row for the two margins (file only); the real engine thrust vector off the retrograde line and the attitude's turn time are not modelled (the reaction time covers them in part).
