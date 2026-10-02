# 064-known-bugs-sweep-2.md — Second known-bugs sweep

**Status:** DONE, uncommitted on `064-known-bugs-sweep-2`. Data suite **643/643**, sim suite **1317/1317**.
Gameplay items measured in the Editor with `PeriapsisHarness` over the Unity MCP (2026-10-02).

## Goal

Fix the `known-bugs.md` entries that need only code: no observation, no reverse-engineering. Gameplay ones
first (memory: gameplay bugs first).

## Fixed

| Entry | Fix | Evidence |
|---|---|---|
| Pieces broken off by an impact are deleted | `WorldVessel.LandedBodyFixed`: a non-primary vessel can be held at a body-fixed point. `World.AdvanceRailsCore` rebuilds its rails record from that point each step (carried round by the body's rotation) instead of Kepler-propagating it; `MaintainNearbyPhysics` no longer unpacks it. `ApplyImpactResult` puts each surviving piece down at the higher of the terrain under it and the surface the primary hit (roof: the obstacle path passes the CoM radius when the contact normal is within ~45° of up), and keeps it. Saved as `sit = LANDED`; `World.FromFlightSave` restores the hold. | `WorldLandedHoldTests` (2): drift < 0.01 m over 5,000 s, and the hold survives save/load. Editor: the 24-part `launch.craft` dropped at 9.10 m/s keeps 3 nose cones as `LANDED` vessels at 0.00 m from contact after 20 s of stepping, and after F5/F9. |
| A destroyed craft is still drawn | `PartVesselRenderer.HidePrimaryWreck` (its own flag, so the launch reveal cannot undo it), set from `Session.IsCrashed` every frame by `DemoFreePlayHost`; on the transition a `FlightMessage` names the impact speed and points to Esc (revert / space centre). | Editor: 100 m/s drop → `crashed`, `primary wreck hidden: True, root active: False`; screenshot shows no craft. |
| `SpawnedOnPad` setter clears the resting radius on every set | Braces. | Full suite. |
| Quadtree cracks along the 12 cube edges | `TerrainQuadtreeKey.AllNeighbours` finds neighbours across a face edge by folding the cell centre over the edge onto the adjacent face; `EnforceBalance` uses it. | `AllNeighbours_AreSymmetricAndAdjacent_AcrossFaceEdges` (192 = 12 × 8 × 2 cross-face pairs at level 3), `Balance_HoldsAcrossCubeEdges` — fails without the fix: `(0,2,3,2) -> (5,2,0,2): levels 2 vs 0`. |
| Texture seam at longitude ±180° | `TerrainChunk.UnwrapU` shifts each grid U by whole turns to within half a turn of the chunk centre's U (sampling repeats in U; the disk cache stores elevations only, so no cache bump). | `ChunkAcrossAntimeridian_HasContinuousU` — fails without the fix: chunk `(2,3,3,6)` spans U −0.498..0.500. |

Harness: `DescribeImpact()` now reports `held=` per vessel and whether the primary wreck is hidden.

## Deliberately not done

- **Launch-site decals near the south pole.** The axis fix is one line, but turning the decal on would
  then apply `SampleDecal`, which reads the decal map as a *whole-planet* equirectangular texture with an
  undecoded `MetresKnob`. The decal's own projection and height fields are undecoded (the same gap as the
  "space centre floats" entry), so fixing the position alone puts guessed relief around the pad. Fix both
  together after the workshop decodes the decal: **plan 066**.
- **Touchdown by the lowest sphere.** Changes the origin-at-contact contract that five tests pin
  (`PinToRadius` note); **plan 065**, together with the burial.
- Everything blocked on observations or already owned by another plan is unchanged.

## Known limits of the debris hold

All three are **plan 067**.

- Debris from **staging** near the ground is still on rails (only impact pieces are held).
- Held pieces have no collision with the primary (they are skipped from the nearby-physics bubble).
- Debris held on a roof uses the primary's CoM radius at impact, not the roof plane exactly.
