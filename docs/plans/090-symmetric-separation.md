# 090-symmetric-separation.md — Boosters of a pair separate symmetrically

**Status:** DONE (2026-10-09). A booster pair separates and lands as mirror images: collisions resolve against one
snapshot of the primary, freshly separated pieces skip the vessel they left, and pieces broken on landing keep their
own epoch. Deferred: the rocket's pad rest height (known-bugs "rests by AftClearance").
**Branch:** `090-symmetric-separation`
**Fixes:** known-bugs "The two boosters of a pair are pushed apart unevenly".

## Goal

When a pair of radial boosters is dropped, the two fall away as mirror images of each other: the same push, the
same distance from the core, the same landing spot mirrored across it. Nothing is shoved metres sideways in the first
step after a split.

## Problem

**Measured (plan 087 review, 2026-10-09):** the first booster pair of stock `Kerbal X`, dropped on the pad, ended
6.63 m and 10.60 m from the pad centre, both from 2.03 m (horizontal moves 4.7 m and 8.6 m in 3 s). The far one left
the 10 m deck and fell to the terrain.

**Re-measured live on `main` at plan 089 (2026-10-09):** `StageSequenceReport(2, 1)` — clamps, then the first booster
pair, then a **single 0.02 s step** — leaves the pair at 10.54 m and 6.55 m from the pad centre. Ejection alone moves a
piece millimetres in one step, so this is a teleport on the first step after the split.

**Cause (code).** The split itself is symmetric: `World.DecouplerSplit` (`sim/World/World.cs` ~919-1110) starts every
piece from the parent's state and gives each its own ejection impulse along its drawn offset, applying the primary's
recoil once at the end.

The asymmetry is added on the next step by the vessel-vs-vessel bounding-sphere collision:

- `DemoFreePlaySession.ResolveUnpackedCollisions` (~4376) loops over the unpacked pieces and calls
  `VesselActivationRanges.ResolveSphereCollision(ref primary, ref other, …)` for each. The primary's state is passed
  **by ref through the loop**, so the second booster is resolved against a core already moved by the first.
- `VesselActivationRanges.CollisionRadius` is a bounding sphere: the farthest part from the CoM plus its aft extent.
  For the whole `Kerbal X` core that is many metres; for a booster several metres. A booster just separated sits
  about 2-5 m from the core's CoM, so the two spheres overlap by more than 10 m on the first step.
- `ResolveSphereCollision` then **teleports** both out of overlap (position correction split by inverse mass) and adds
  a bounce impulse. Every just-split piece is shoved out of a sphere it legitimately sits inside, and the order of the
  loop decides how the shove is shared.
- `ResolveHeldPieceCollisions` (`DemoFreePlaySession.Debris.cs` ~251) does the same for a piece resting on the
  surface next to the core: a static sphere the primary bounces off.

A bounding sphere cannot tell "attached a moment ago, now drifting apart" from "collided".

## Solution

1. **Separating pieces do not collide with the vessel they left.** When a split creates pieces from the primary
   (staging, decouple action, clamp release is excluded since fixtures are ground fixtures), record each piece as
   *separating from the primary*, keyed by a stable identity (its first part instance id; vessel indices shift).
   `ResolveUnpackedCollisions` and `ResolveHeldPieceCollisions` skip a separating piece. The exemption ends the first
   step on which the two bounding spheres no longer overlap; from then on the piece collides normally (it can still
   be hit if it comes back). Clear the record when the piece is removed, packed to rails, or the primary changes
   (switching control, docking).
2. **Order independence.** Resolve every remaining pair against the primary's state **at the start** of the pass, sum
   the primary's position and velocity corrections, and apply the sum once at the end. Two mirror-image pieces then
   get mirror-image results, whatever the loop order.

Not in scope: replacing bounding spheres with part geometry (known-bugs "Vessel–vessel collision is a bounding
sphere"); the pad rest height mismatch (known-bugs "A rocket on the pad rests by AftClearance").

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Separating set; record on split; order-independent `ResolveUnpackedCollisions`; clear on primary change |
| `sim/Presentation/DemoFreePlaySession.Debris.cs` | Modify | Skip separating pieces in `ResolveHeldPieceCollisions`; forget removed pieces |
| `sim/Physics/VesselActivationRanges.cs` | Modify (if useful) | A non-mutating variant that returns the corrections |
| `tests/Periapsis.Sim.Tests/SymmetricSeparation090Tests.cs` | New | Below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `SeparationReport` |

## Implementation Order (one commit each)

1. Order-independent resolution + unit test (two mirror pieces overlapping a primary give mirror results).
2. Separating-piece exemption, recorded on every split path; session tests.
3. Harness `SeparationReport(seconds)` and live check on `Kerbal X`.

## Verification

- Unit: a primary at the origin and two equal pieces at ±x, both overlapping: after the pass, the pieces' positions
  and velocities are mirror images (within 1e-9) and the primary's lateral position is unchanged.
- Session (pad, `spawnOnPad: true`, a core with two radial boosters on radial decouplers with `ejectionForce`): stage,
  step 3 s. The two pieces' horizontal distances from the core differ by < 1 % and their lateral velocities are
  mirror images. Their speed right after the split equals the ejection Δv from the impulse (J / m), not more:
  no teleport (position change in the first step ≤ v·dt + small).
- Session: a piece that drifts away and is later pushed back into the core still collides (the exemption ended).
- Regression: existing docking/collision tests (`DockingMagnet`, held-piece collision tests from 067) pass.

Live (`Kerbal X` on the pad, one craft per session):

| Check | Before | Expected |
|---|---|---|
| First booster pair, distance from pad centre after 3 s | 6.63 m / 10.60 m | equal within 0.2 m |
| First-step jump of each booster (`PartJumpReport` right after the press) | metres | ≈ ejection speed × dt |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A piece never leaves the core's sphere (resting beside it on the pad) and stays exempt | Low | Correct: real geometry is not intersecting; the bounding sphere is the approximation |
| Pieces could now visibly overlap the core for a moment | Low | They separate at the ejection speed; the meshes were adjacent anyway |
| Index shifts lose the record | Medium | Key on part instance id, not vessel index |

## Outcome

**Tests:** Sim 1691/1691 (5 new: `SymmetricSeparation090Tests` ×2, `SeparatingPieces090Tests` ×2,
`DiagonalBoosterBreakup090Tests`), Data 692/692. Each new session test was checked to fail on the old code.

**Live (`Kerbal X` on the pad, clamps released, then `SeparationReport(3)` on the first booster pair):**

| Check | Before | After |
|---|---|---|
| Pair after one 0.02 s step | 10.54 m / 6.55 m from the pad centre | 1.98 / 1.98 m, 0.67 m/s apart (the ejection) |
| Pair while falling (0.26-0.74 s) | — | identical dCoM, pad distance, height and speed |
| Pieces after landing and breaking up | decouplers 4.86 / 2.32 m, one tank inboard of its decoupler | decouplers 1.51 / 1.50, tanks 2.29 / 2.29, fuel lines 2.37 / 2.37 |

**Found during the live check (milestone 4).** The separation was symmetric, but each booster broke on landing
(~7.6 m/s) and its pieces were not. `World.RemoveParts` (and `DecouplerSplit`) stamped new pieces with the world clock
while their state was the vessel's own, slightly newer one (a debris vessel in the bubble runs ahead of world UT).
`HoldPieceOnSurface` then rotated them into the surface frame at the older angle, sliding every piece by surface speed ×
the gap (~168 m/s × 0.02 s ≈ 3.4 m) in one fixed direction: outward for one booster, inward for the other. The pieces
now keep the vessel's epoch.

**Test fixture notes** (for the next debris test): a pad craft's world record is a stale orbit state until the first
step (stage after a few warm-up steps); parts need a `DRAG_CUBE` or the impact resolver sees no extents; the weak part
must be the lowest, because the cascade stops at the first survivor.
