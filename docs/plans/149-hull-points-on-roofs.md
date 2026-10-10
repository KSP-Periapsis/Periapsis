# 149-hull-points-on-roofs.md — hull points find buildings themselves, so a craft on a wall top can tip

**Status:** DONE (2026-10-10). Hull points cast for building tops themselves; a craft balanced on a wall top tips off.
**Branch:** `149-hull-points-on-roofs`
**Fixes:** known-bugs "A craft perched on a wall top is held there rigidly instead of tipping off".

## Why

Repro: stock `Crater Crawler`, `PlaceOverFacility("Administration", 3)`. It lands with its belly on the
Administration parapet (`col_polySurface852`, ≈ 0.5 m wide, 4.86 m above the building's ground collider), 0 of 10
wheels loaded, and stays there. Cause (plans 115/116): no wheel is on a roof, so `TryApplyGroundContact` returns
"on a roof" and the plan 044 rigid rest pins the CoM height on the support hit. The rigid rest has no notion of
balance. The hull-point contact path (plan 068/115) does tip a craft, but it only sees a roof when a *wheel* stands on
one (`ReportRoofPlane`), and then as one plane wide enough to cover the craft — which would hold it up anyway.

## Change

1. **Probe (`unity/…/VesselCollisionProbe.cs`).** Next to `QueryContactSurfaces`, cast for each hull point
   (`session.HullPointsVesselFrame`, new read-only accessor) straight down (body-fixed −up) from `contactRayLiftMetres`
   above the point, length lift + `hullRayReachMetres` (new tunable, default 3 m), with the same `TryNearestGroundHit`
   (upward-facing facility hits, ground-tagged or not). Report `session.ReportHullSurfaceHits(ContactSurfaceHit?[])`
   (null entry = measured, nothing). Colliders hit this way that are not ground-tagged join `_roofColliders`, so the
   sweep and the support cast skip them exactly as for plan 115 wheels.
2. **Session.** `ReportHullSurfaceHits` stores hits with the same age rule as site hits. A `HullSurfaceProbes`
   helper mirrors `SiteSurfaceProbes`: per hull point a `PreferredGroundProbe(BoundedPlaneGroundProbe(hit, small
   patch), base)`; points with a null entry get the base probe (terrain/deck). When any current hull hit lies on a
   non-ground collider, the "on a roof" early-out does not apply (as `IsStandingOnRoofPlane` already does), so the
   contact path runs. The plan 115 wheel roof plane keeps working unchanged; if both exist, a per-point hit wins for
   that point.
3. **`GroundContactDynamics.Step`** takes an optional `IGroundProbe?[]? hullProbes` parallel to the hull points;
   `CastHullPlanes` uses `hullProbes[i] ?? hullProbe ?? probe` for point i's cast. The centre gating cast is unchanged.
   Old callers (no array) behave exactly as before.

## Tests (sim, no Unity)

- `GroundContactDynamics`: a box hull resting on a narrow bounded plane (0.5 m patch under one edge of the CoM
  side, terrain 5 m below) with the CoM offset 0.4 m past the plane's edge **rotates and falls** within 3 s; the same
  hull with the CoM over the patch centre **stays** (balanced, angular rate < 0.01 rad/s after 3 s).
- A wide per-point plane under every point reproduces today's single-hull-probe result to 1e-9 (no regression).

## Acceptance (live, PeriapsisHarness over MCP)

- `Crater Crawler`, `PlaceOverFacility("Administration", 3)`, settle 10 s: the craft does not stay balanced on the
  parapet — it ends on the roof or the ground with ≥ 1 wheel loaded or hull resting, no NaN, no "impact" breakage.
  Record `DescribeContacts`, `DescribeSiteSurfaces` before/after.
- Regressions: `Crater Crawler` on the runway (`DriveRunway` 10 s) unchanged; plan 115's rover on a roof
  (`PlaceOverFacility` on a flat roof, e.g. the VAB) still rests on the roof; a pod on the pad deck unchanged.

## Outcome

- Sim tests (`HullRoofLedge149Tests`): box on a 0.5 m ledge with the CoM 0.25 m past its edge tips and falls (peak
  11.4 rad/s, ends on its side on the terrain 5 m below); centred on a 1.5 m strip it stays (0.0000°, 0 rad/s after
  3 s); a wide per-point plane equals the old single-probe path to < 1e-9.
- **Live (PeriapsisHarness over MCP):**
  - `Crater Crawler`, `PlaceOverFacility("Administration", 3)`: **no longer balanced on the parapet** — it tipped off
    and lies on its side on `col_administration_building_modern_ground` (tilt 101°, 3 hull points in contact, impact
    0.9 m/s, nothing broke). Before: belly on the wall top, 0/10 wheels, held indefinitely.
  - Runway, `DriveRunway(10)`: 96.4 m, peak 16.6 m/s, tilt 0.0°, 0 impacts.
  - VAB roof (`PlaceOverFacility("VehicleAssemblyBuilding", 3)`): 10/10 wheels loaded on `col_model_vab_exterior_main_v30`,
    tilt 0°; 13 hull hits on that roof.
  - Pad (pod + shield + chute): first run showed the hull rays treating `col_box_PadFXReceiver` as a roof and moving
    the pod off the deck path (vessel − contact −0.025 m). **Fixed in review:** inside the pad footprint hull hits are
    ignored (the deck owns the pad, plan 072c); after: vessel − contact 0.000 m, landed, 4 hull points on the deck.
- Not checked: sideways wheels of the tipped rover pass ~1 m into the building ground collider (no hull points on
  wheels; wheels contact only along their suspension axis). Pre-existing model, not changed here.
