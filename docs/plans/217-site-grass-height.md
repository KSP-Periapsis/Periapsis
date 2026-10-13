# 217-site-grass-height.md — A rover driving off the runway reaches the grass

**Status:** DONE (2026-10-13). Site terrain drawing drop 1.0 m -> 0.15 m; craft on the space-centre grass rest on the visible ground.
**Branch:** `217-site-grass-height`
**Fixes:** known-bugs "Space centre: grass beside the runway sits below the visible ground".

## Goal

A craft that leaves the runway or an apron onto the space centre's grass rests on the grass the player sees, not on an
invisible plane above it.

## Problem

- **Symptom (owner):** driving off the runway, the rover doesn't go down onto the terrain, which looks lower.
- **Measured (harness `DescribeGroundGap`, Bug-E buggy placed 60 m beside the runway):** contact ground 67.496 m, drawn
  terrain 66.496 m, **gap 1.000 m**; site influence 1.0. In a side-on render the wheels hang clear of the grass.
- **Cause:** `DemoFreePlaySession.SiteTerrainRenderDropMetres = 1.0`. Inside the levelled site
  (`BodyElevationSampler.SiteFlatten`, 2.5 km inner radius) the terrain is *drawn* 1 m below the plane everything rests
  on (`TryGetRenderElevationMetres` vs `TryGetElevationMetres`). It's there so the coplanar terrain doesn't poke through
  the facility aprons. The comment sizing it cites ~6 cm of float32 quantisation, so 1 m is ~16× the noise, and on open
  grass the whole metre shows as a floating craft.

## Solution

Shrink the drop to **0.15 m** (2.5× the stated quantisation). Contact, collision and every height query are unchanged;
only drawing moves. Changing the drop also changes the terrain disk-cache key (the flatten parameters are hashed), so
caches rebuild by themselves.

Rejected: lowering the *contact* plane to the drawn terrain. About 20 sim call sites use `ContactRadius` inside the
site, and a craft without wheels resting on paving (no site raycast) would sink into the slab. That's a larger change
than this bug warrants.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | constant 1.0 → 0.15; doc comment corrected in place with the measurement |
| `tests/Periapsis.Sim.Tests/SpaceCentreSiteFlattenTests.cs` | Modify | pin the drop to the measured band |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `PlaceOffset`, `DescribeGroundGap` |
| `docs/TESTING.md`, `docs/plans/known-bugs.md`, `docs/00-project-plan.md` | Modify | harness rows, delete the fixed entry |

## Verification

| Check | Before (1.0 m) | After (0.15 m) |
|---|---|---|
| `DescribeGroundGap` on the grass | gap 1.000 m | gap 0.150 m |
| Side-on render of the buggy on the grass | wheels clear of the ground | wheels on the ground |
| Flight camera at the runway threshold | runway on a visible kerb | edge flush, no poke-through |
| Render 400 m up and 600 m out, near plane 5 m | — | runway and facility aprons clean, no terrain showing through |

## Outcome

As planned. Measured live with the harness (table above). Implementation of the doc correction, test and harness docs
delegated to Sonnet and reviewed. `dotnet test Periapsis.sln`: Data 805, Sim 2287 (1 new). Not checked: the
space-centre overview camera at its farthest zoom; the owner's flicker report on the research building is a separate
known-bugs entry and was not touched.
