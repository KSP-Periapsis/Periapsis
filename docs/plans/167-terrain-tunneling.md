# 167-terrain-tunneling.md — a fast craft that dives into the ground crashes instead of flying on underground

**Status:** DONE (2026-10-11). Buried craft fall through to the rigid impact path.
**Branch:** `167-terrain-tunneling` (from `166-plane-climb-autopilot`, which only adds a harness method)

## Found (harness, plan 166)

`Aeris 4A`, runway, `FlightPathClimbReport(120, 10)`: lift-off at 367 m/s, radar 6 m, nose pitching down. Next rows:
altitude −87 m (radar −87), −552, −1,179, … −9,097 m at 118 s, `landed=no crashed=no`, thrust 0, AoA ~125°. The
craft went through the runway and terrain and kept flying below them. At 370 m/s a 0.02 s step moves 7.4 m, more
than the 6 m it was above the ground: the ground-contact path is only entered while some element can reach the
ground (`TryApplyGroundContact`, "probe range"), and once the craft is below the surface nothing ever tests it again.

## Change

A swept terrain/impact check for airborne craft, every physics step, independent of the probe-range gate: if the
craft's lowest point (or CoM minus its lowest-point depth) is below the surface contact radius at the end of the step
(terrain, the pad deck, a reported facility/runway surface — whatever `TryContactRadius`/the contact probe uses),
resolve it as an impact at the crossing with the step's closing speed through the existing impact cascade
(`ResolveImpactCascade` / `ApplyImpactResult`: parts over tolerance destroyed, crash flagged, survivors placed on
the surface). A craft already below the surface when a step starts (e.g. after a bad teleport) is put back on it, not
left underground. Do not change behaviour for craft that the contact path already handles.

## Tests

Sim: a craft moving at 400 m/s toward flat terrain from 5 m above with dt 0.02 → crashed (or parts destroyed per
tolerance) within one step, CoM never more than a body length below the surface; same at 30 m/s gives a landing or
impact as today (no regression). Fails on the old code.

## Acceptance (live)

Re-run the plan 166 flight: the dive ends in an impact at the surface, `crashed=yes`, altitude ≥ terrain − a few m.

## Outcome (2026-10-11)

**Mechanism.** The probe-range early-out only skips craft that are *above* reach, so it was not the cause. The cause is
that `GroundContactDynamics` casts its hull/wheel probe rays from where each point is at the start of the step. A
point that starts a step below the terrain has no ground above it to hit, so no contact, no impact check and
`TryApplyGroundContact` reports "handled" every step: the craft flies on underground, never `IsLanded`/`IsCrashed`.
Reproduced: a lander (contact path) placed 50 m under the terrain stayed there landed at -49 m. Craft on the legacy
path (no contact elements) were already caught, and a lander diving at 100/400 m/s from 5 m was caught by the solver's
2 ms substeps, so the single-step crossing in the live Aeris case (probably a terrain rise or nose-down step that put a
hull point under the ground at a step boundary) could not be reproduced headless.

**Fix.** `ApplySurfaceHold`: after `TryApplyGroundContact` handles the step, if the CoM is more than
`BuriedBelowTerrainMetres` (2 m) below the terrain (`IsBuriedBelowTerrain`, elevation surface only, so roofs and the pad
deck are not affected) the step falls through to the existing rigid path: impact cascade / crash at the surface, or a
pin back onto it. Same destruction, messages and `_lastImpact` as every other impact.

**Tests.** `TerrainTunneling167Tests` (8 cases): lander and plain craft diving 100/400 m/s from 5 m (pass before and
after), slow descent still lands, craft placed under the terrain is put back (lander at -50 m fails before: stayed at
-49 m landed; passes after). Full suite green: Data 736, Sim 2098. No existing test changed (only `CreateLander` in
`GroundContactSessionTests` made `internal`). Plugins synced.

**Live acceptance still to run** (plan 166 flight); if the dive still tunnels the buried threshold may need to be
lower than 2 m or the crossing step needs the pre-step velocity.

## Live check

Same `Aeris 4A` dive: lift-off 367 m/s, nose down, gear up at 21 m, impact at the surface at t ≈ 32 s, 55.6 m/s,
parts destroyed, `crashed=yes` (before: flew on to −9,097 m).
