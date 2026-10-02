# 065-lowest-part-touchdown.md — Touchdown and resting height from the lowest part

**Status:** PLANNED (split out of plan 064). Not started.

## Problem

Two halves of one inconsistency in `DemoFreePlaySession`:

1. **Touchdown is late.** `ApplySurfaceHold` declares touchdown when the vessel's **CoM** crosses the
   contact radius (`if (radius > contact) return false;`). The per-part cascade (plan 062) then decides
   *which* parts hit from the collision spheres, but at the speed the CoM has when it arrives. A craft in
   free fall gains speed over the distance between its lowest sphere touching and its CoM arriving: about
   2 m for the starter stack, ≈ +1.8 m/s at 10 m/s (known-bugs, plan 062). Tall craft are worse: the
   24-part `launch.craft` has its lowest sphere 3.76 m below the CoM (harness, 2026-10-02), so it lands
   ≈ 4 m deep before anything is judged.
2. **Resting height buries the craft.** `PinToRadius` puts the CoM *on* the contact radius
   (origin-at-contact), so a landed craft sits sunk by its own lower extent. `PinToPad` and the wheeled path
   (`ApplyWheelDriving`) add `AftClearance`; `PinToRadius` deliberately does not, because five tests assert
   origin-at-contact (`PadDeckHoldTests.ComingBackDownOntoThePadLandsOnTheDeck` and four park/crash cases
   in `DemoFreePlaySessionFlightTests`) — see the NOTE in `PinToRadius`.

Fixing (1) alone would make (2) worse: touchdown detected 3.76 m early, then the CoM snapped 3.76 m down.
They have to change together.

## Design

### A. One "ground clearance below CoM" quantity
Add `LowestPointBelowComMetres(Vec3 localUp)` on the session: over `GetVesselCollisionSpheres()`, rotated
to inertial with `EffectiveAttitude` (the same transform `ResolveImpactCascade` uses), take
`max(−(dot(centre, up) − radius))`. Zero spheres (no part data) → `AftClearance` (today's fallback), and
if that is zero, 0 (exactly today's behaviour). This is what `PeriapsisHarness.DescribeImpact` already
prints per sphere; reuse that arithmetic, do not duplicate a third version.

### B. Touchdown test
`ApplySurfaceHold`: airborne → touchdown when `radius − clearance ≤ contact`. The cascade's closing speed is
then the speed at the moment the lowest sphere arrives. Sub-step concern: at 100 m/s and a 0.02 s step the
craft moves 2 m per step; take the touchdown speed as is (the overshoot is at most one step, same as today).

### C. Resting height
`PinToRadius(phys, body, contact + clearance, …)` for every landed/crashed pin that is not the pad deck.
The pad path already adds `AftClearance`; switch it to the same clearance so there is one rule. Clearance is
evaluated at touchdown and **cached** while landed (attitude changes on the ground must not make the craft
bob); re-evaluated after an impact cascade removes parts (the lowest part may be gone).

### D. Tests to change, explicitly
The five origin-at-contact tests are rewritten to assert `CoM radius = contact + clearance` with a craft
whose clearance is known. This is a contract change, so the plan records it in each test's comment.

### E. Debris
Plan 064's `HoldPieceOnSurface` uses origin-at-contact too. Give it the same clearance, computed from the
piece's own parts and attitude (`World.Vessels[i].AssemblyParts` / `.Attitude`), so held debris stops
being half-buried.

## Acceptance
- Sim: free-fall drop of the starter stack from 20 m; touchdown speed equals `sqrt(2 g (20 − clearance))`
  within 0.1 m/s (today it reads the CoM value).
- Sim: landed starter stack's lowest sphere is within 0.05 m of the contact radius.
- Editor (`PeriapsisHarness.DropTest` + `DescribeImpact`): pod-alone at 12.5 m/s still survives and at
  14.4 m/s still breaks (plan 062 rows unchanged); `primary CoM … above contact` equals the reported lowest
  sphere depth.
- Pad launch still holds on the deck with no visible jump at spawn.

## Risks
- Wheeled craft: `ApplyWheelDriving` has its own suspension height; leave it alone and make sure the
  clearance rule does not run for `_isGroundedAndWheeled`.
- Rover/roof cases (`_restingSurfaceRadiusMetres`, plan 042b) record a touchdown radius; check they record
  the surface, not the CoM.
