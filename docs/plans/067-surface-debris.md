# 067-surface-debris.md — All debris comes to rest on the ground, and can be hit

**Status:** DONE. Sim suite **1322/1322** (`SurfaceDebrisTests`: underground rails orbit removed, never
observed below the surface; booster split at 300 m destroyed at 71.7 m/s; Mk16 + radial chute from 1 km lands
intact and held). Measured in the Editor with `PeriapsisHarness` over the Unity MCP (2026-10-02),
`orbit.craft`:

| Check | Result |
|---|---|
| Stage the radial boosters at 300 m | both destroyed by the ground at ~75 m/s (tolerance 6-7) |
| Stage them 4 m up | both `held=True`, `sit=LANDED`, CoM at their own clearance 2.59 m |
| Drop the pod onto a held booster (`PlaceAboveVessel`) | pushed off; rests 2.76 m away (1.62 m without collision) |
| Quicksave / quickload | both boosters still held, same height |
| Console | no errors |

**Implementation notes:**
- Code is in `sim/Presentation/DemoFreePlaySession.Debris.cs` (the session is now `partial`).
- Debris drag uses the primary's per-part path (`PhysicsIntegrator.StepWithAttitude`) at the piece's stored
  attitude, which is **not integrated**: debris does not tumble or weathervane.
- Every session rails step goes through `AdvanceRailsWithGround`; a step that carries a vessel through a
  below-surface periapsis destroys it even if it ends above ground.
- Losses are counted (`DebrisDestroyedCount`) and shown once on the HUD (`LastDebrisLoss`).
- **E (roof debris)** was done in plan 065 (the roof contact point's radius is passed, not the CoM's).
- Limit: debris checks terrain only, not facility roofs; a piece that leaves the bubble has no aero (see
  known-bugs).
- Harness: `PlaceAboveVessel`, `DistanceToVessel`; `DescribeImpact` prints the debris-loss count.

## Problem

Plan 064 added a surface hold for non-primary vessels (`WorldVessel.LandedBodyFixed`, kept by
`World.AdvanceRailsCore`, saved as `sit = LANDED`), but only impact pieces use it:

1. **Staging debris falls through the planet.** A stage dropped low (`World.DecouplerSplit`, plan 045) is
   Kepler-stepped on rails, or integrated as a point mass inside the 200 m bubble
   (`MaintainNearbyPhysics`). Neither knows about the surface, so a spent booster passes through the
   ground and keeps orbiting underground. Same for `Undock` / `Decouple` / `TailSplit` pieces.
2. **Held pieces are not solid.** They are skipped from the nearby-physics bubble, so the primary passes
   through them, and two held pieces can overlap.
3. **Chutes on non-primary vessels do not step** (known-bugs, 051): a booster with a chute does not
   slow down, so it would land too fast even once (1) exists.
4. A piece held on a roof sits at the primary's CoM radius at impact, not the roof plane (064 limit).

## Design

### A. Ground contact for unpacked non-primary vessels
In `MaintainNearbyPhysics`, after each `PhysicsIntegrator.Step` of an unpacked vessel, test its radius
against `SurfaceQuery.ContactRadius` at its lat/lon (plus plan 065's clearance once that lands, computed
from the piece's own spheres). On crossing: closing speed vs the piece's parts' `crashTolerance` through
`ImpactResolution.Resolve` (as the primary does, with ω from the stored attitude, zero if none).
Survivors → `World.SetLandedBodyFixed`; destroyed parts → `World.RemoveParts` on that index (recursively
holding its own pieces). A total loss removes the vessel.

### B. Ground contact on rails
Outside the bubble, a rails vessel whose periapsis is below the surface: when its rails state crosses the
contact radius during `AdvanceRailsCore`, it is destroyed (no one is watching, and it hit at orbital-ish
speed). Use the same `pe < R + 1000` pre-check as `PrimaryWouldIntersectSurface` so ordinary orbits pay
nothing. Record destroyed vessels so the HUD can say "Stage debris destroyed" once.

### C. Collision with held pieces
Give held pieces bounding spheres in `ResolveUnpackedCollisions` (static: infinite mass, zero velocity in
the body frame). Bounding sphere first, as the bubble already does; part spheres are
`VesselActivationRanges` Future Enhancement 1.

### D. Chutes on non-primary vessels
Step `ParachuteState` and drag for unpacked non-primary vessels with the primary's aero path
(`VesselAeroSampler` on its parts, density at its altitude). Without this, (A) destroys every chute-equipped
booster.

### E. Roof debris
Pass the roof plane radius from the facility contact (the obstacle contact point, projected on local up)
instead of the CoM radius.

## Acceptance
- Sim: a booster split at 300 m altitude over terrain ends `LANDED` (or destroyed at its tolerance) within
  the fall time, and is still on the surface after 1 h of rails warp.
- Sim: an underground rails orbit is removed within one step of crossing the surface.
- Sim: a booster with a Mk16 at 1 km lands below its parts' tolerance.
- Editor (harness): stage a two-stage craft at 300 m (`RequestStage`), step, `DescribeImpact` shows the
  booster `held=True` at r-contact ≈ 0; drive the primary into it and see the bubble collision.
- Save/load keeps all of it (`sit = LANDED`).

## Risks
- The bubble integrates at `PhysicsMaxStep`; a fast piece can tunnel a step — clamp as the primary does.
- Vessel indices shift when debris is removed; `TargetVesselIndex`, `_unpacked` keys and the renderer's
  per-index roots must be remapped (the existing `RemoveVessel` callers show the pattern).
