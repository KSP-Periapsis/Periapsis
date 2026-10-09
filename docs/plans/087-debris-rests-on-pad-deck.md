# 087-debris-rests-on-pad-deck.md — Dropped pieces rest on the pad deck

**Status:** DONE (2026-10-09). Debris touchdown and the surface hold read the pad deck inside its footprint. Deferred: the primary rests by `AftClearance`, pieces by their spheres, so a booster dropped on the pad still moves 4.57 m (known-bugs). Tests: Sim 1649/1649 (2 new), Data 692/692.
**Branch:** `087-debris-rests-on-pad-deck`
**Fixes:** known-bugs "Boosters dropped on the pad snap about 9 m down".

## Goal

A piece that leaves the primary over the launch pad (a booster pair staged on the pad, a released clamp tower, debris
falling back onto the pad) touches down on the pad deck, exactly as the primary does. It no longer falls through the
deck to the terrain under it.

## Problem

**Reproduced live, 2026-10-09, on `main` at plan 086.** Stock `Kerbal X` on the pad, clamps released at zero
throttle, then the stage that drops the first booster pair. Within 3 s every part of both boosters moved **9.43 m
radially down** (`PartJumpReport`), together with 4.7 and 8.6 m horizontal (the decoupler push). The core stayed on
the deck.

**Cause (code).** Debris touches down by the terrain alone:

- `StepDebrisInBubble` (`sim/Presentation/DemoFreePlaySession.Debris.cs`) stops a piece when its CoM reaches
  `SurfaceRadiusUnder(...) + clearance`, and `SurfaceRadiusUnder` is `SurfaceQuery.ContactRadius`, the terrain.
- `HoldPieceOnSurface` (`DemoFreePlaySession.cs` ~7390) holds a piece at
  `max(terrain contact, impactContactRadius) + clearance`. `LandDebris` passes `impactContactRadius = 0`.

The primary already knows the deck: `RestingSurfaceRadius` and `IsInPadFootprint` treat the pad as a raised surface
of radius `PadBodyFixedPosition.Magnitude` inside a `PadDeckFootprintRadiusMetres` (10 m) circle. Debris never asks.
So a piece over the pad falls about 9.4 m to the dirt under the deck. The deck is `StockPadHeightAbovePlateauMetres`
above the plateau plus local slope.

## Solution

**One surface rule for pieces.** Add a private helper in the Debris partial: the radius of the surface under an
inertial position at a UT on a body. It is the terrain contact radius, raised to the deck radius
(`PadBodyFixedPosition.Magnitude`, the plane the primary's aft end rests on, *not* `PadRestBodyFixedPosition`, which
includes the primary's own clearance) when the position is on the pad body and inside the deck footprint.

- Generalise the footprint test so it takes a position + UT + body id, not only a `PhysicsState`. Keep
  `IsInPadFootprint(PhysicsState)` as a thin wrapper, so the primary's behaviour is unchanged.
- `SurfaceRadiusUnder` returns the helper's value. That covers the touchdown test and the chute radar in
  `StepDebrisInBubble`.
- `HoldPieceOnSurface` starts from the helper instead of `SurfaceQuery.ContactRadius`, then still takes the max with
  `impactContactRadius` and adds the piece's clearance, as today.
- The pad deck is in the world whether or not the primary was spawned on it, so the debris rule does not require
  `SpawnedOnPad`. It requires only a resolved pad position (`PadRestBodyFixedPosition` non-zero), the same guard
  `IsInPadFootprint` already has. State this in the helper's doc.
- A piece pushed out beyond the 10 m footprint still drops to the terrain. The footprint is the sim's deck. Record it
  as a limitation in the Outcome; widening it is not this plan.

**Diagnostic.** Add `DemoFreePlaySession.DescribeVesselRest()` (string, in the style of `DescribeEngineFeed`). For
each vessel it reports the index, kind, landed-held or not, the CoM radius minus the deck radius, the CoM radius minus
the terrain contact radius under it, and the horizontal distance from the pad centre. Add
`PeriapsisHarness.DescribeVesselRest()` that returns it.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/DemoFreePlaySession.Debris.cs` | Modify | Surface helper; `SurfaceRadiusUnder` uses it |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Footprint test by position; `HoldPieceOnSurface` uses the helper; `DescribeVesselRest` |
| `tests/Periapsis.Sim.Tests/DebrisPadDeck087Tests.cs` | New | Below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `DescribeVesselRest` |

## Implementation Order (one commit each)

1. The surface helper, wired into touchdown and hold, plus unit tests; `dotnet test` green.
2. The diagnostic, the harness, sync plugins, the live check.

## Verification

Unit tests. Use a pad-spawned session with stock-density fuel and `physicsConfig`; read `AGENTS.md` "Writing a flight
test" and look for an existing test that stages or drops a piece on the pad, e.g. grep the tests for
`LandedBodyFixed`, `HoldPieceOnSurface` or `spawnOnPad: true` with staging.
- A piece separated on the pad, inside the footprint: once held, its `LandedBodyFixed` radius minus its clearance
  equals the deck radius within 0.05 m, not the terrain contact radius.
- A piece placed outside the footprint (> 10 m from the pad centre): held on the terrain, as before.
- The primary's pad behaviour is unchanged. The existing pad and clamp tests stay green, unchanged.

Live (Unity, MCP), stock `Kerbal X` on the pad, the same sequence as the reproduction:

| Check | Before | Expected after |
|---|---|---|
| Booster parts' radial move after the drop (`PartJumpReport`) | −9.43 m | within ±0.3 m |
| Booster CoM − deck radius (`DescribeVesselRest`) | about clearance − 9.4 m | ≈ the piece's clearance (> 0) |
| Core (vessel 0) | on the deck | unchanged |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A piece that lands just inside the footprint but below the deck plane is lifted onto it | Low | Same as the primary's rule: inside the footprint there is only the pad under the deck |
| The 10 m footprint is smaller than the drawn pad | Low | Unchanged limitation; noted |
| `SurfaceRadiusUnder` is also used for chute radar | Low | Radar over the pad should read from the deck; that is the correct reading |

## Outcome

- **Live (Unity, MCP), stock `Kerbal X` on the pad, clamps released at zero throttle, then the first booster pair
  dropped; `DescribeVesselRest` (CoM height above the deck and the terrain beside the piece's own collision-sphere
  clearance) and `PartJumpReport`:**

  | Piece | Before | After |
  |---|---|---|
  | Booster inside the footprint (6.63 m from the pad centre) | fell to the terrain, radial −9.43 m | rests on the deck: aboveDeck 4.18 = clearance 4.18; radial −4.57 m |
  | Booster pushed to 10.60 m (outside the 10 m footprint) | terrain, −9.43 m | terrain, as designed: aboveTerrain 4.18 = clearance 4.18 |
  | Core (vessel 0) | on the deck | unchanged |

- **Acceptance not fully met: the remaining −4.57 m has a different cause.** The primary on the pad is held at
  `AftClearance` (11.45 m, set once at spawn and including the clamps' extent below the engines). Its own
  collision-sphere clearance is 10.09 m clamped, 8.69 m after release and 9.12 m after the drop. So the rocket stands
  2.3 m above where its own geometry would rest, and a piece split from it lands on the deck by the sphere rule. Making the
  primary rest by its spheres moves the rocket on release and interacts with plan 080's display residual, so it was not
  folded in. Recorded in known-bugs ("A rocket on the pad rests by AftClearance, its pieces by their spheres").
- **Seen, not fixed:** the two boosters of one pair were pushed 4.7 m and 8.6 m sideways in 3 s, so they are not
  symmetric. Recorded in known-bugs.
- **Tests:** see the Status line.
