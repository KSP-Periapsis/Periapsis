# 114-part-geometry-vessel-collision.md — Vessels collide by their parts, not a bounding sphere

**Status:** DONE (2026-10-10). Vessels in the bubble collide by their parts' oriented drag-cube boxes (struts and fuel
lines excluded); docking still captures. Linear response only; angular response deferred.
**Branch:** `114-part-geometry-vessel-collision`
**Picks up:** backlog `part-geometry-vessel-collision.md` (stub deleted).

## Goal

Two vessels in the physics bubble collide where their parts actually are. A probe flies past a station's truss
without bouncing off an invisible sphere. Two long craft side by side do not pass through each other. Docking still
captures.

## Problem

`DemoFreePlaySession.ResolveUnpackedCollisions` (unpacked neighbours) and `ResolveHeldPieceCollisions` (pieces held on
the ground) test one sphere per vessel, `VesselActivationRanges.CollisionRadius`. That is the farthest part position
from the CoM plus its aft extent. A 30 m station is a 15 m ball: a probe 10 m off its side, in clear space, is pushed
away. The radius comes from part origins, so a wide part sideways of the axis is not covered.

The data for something better is already there. Plan 095 gives every part an oriented box: its `DragCube` box at the
part pose, the box the vessel rests on (`VesselCollisionShape.BoxClearanceBelowCentre`). Plan 105 uses the same boxes
for hull contact points.

## Solution

1. **Part boxes in a common frame (sim, `VesselCollisionShape`).** `PartBoxes(parts, partExtents, attitude, excluded)`
   lists each part's box as {centre, three unit axes, three half-extents}, CoM-relative. The frame chain is the one
   `BoxClearanceBelowCentre` uses: assembly, then body, then `attitude`. A part with no cube is left out. When no part
   has a cube, the caller falls back to the old sphere.
2. **Box-box test (new `sim/Physics/OrientedBoxCollision.cs`).** A separating-axis test over the 15 axes (3 + 3 face
   axes, 9 edge cross products; skip near-zero crosses). It returns overlap depth and a unit normal from A to B, along
   the axis of least penetration.
3. **Vessel pair (`VesselPartCollision.TryCompute`).**
   - Broad phase: the two bounding spheres, as today. If they don't overlap, there is no contact.
   - Narrow phase: every box pair (A×B, with per-pair sphere culling of the box half-diagonals).
   - Response: take the deepest overlapping pair. The position correction is depth along its normal, split by inverse
     mass as `TryComputeSphereCollision` does. The velocity impulse uses restitution 0.15 on the closing speed along
     the normal. It returns the same four changes, so both callers swap one call for another.
   - Linear only, as today; an angular response is out of scope (recorded).
4. **Docking still captures.** If the two vessels have a docking-port pair within `DockingMagnet.AcquireRangeMetres`
   (`TryBestPair`), boxes of the two port parts and of the parts each port is attached to are skipped. The magnet and
   capture take over there. First establish how docking survives the current sphere collision (it must have an
   answer: two docking craft's spheres overlap long before 1 m capture) and keep that behaviour.
5. **Separating pieces.** The plan 090 `IsExemptFromPrimaryCollision` keeps working on the bounding-sphere distance,
   unchanged.

## Verification

- Unit tests:
  - SAT: axis-aligned overlap and separation; rotated 45° cases; edge-edge; depth and normal sign.
  - Vessel pair: a long horizontal "station" of tanks and a probe beside it outside every box but inside the old
    sphere get no contact. The same probe moved into a tank gets pushed out along the tank's side normal.
  - Two parallel long craft 1 m apart with overlapping boxes are pushed apart.
  - Docking tests unchanged; a docking approach still captures.
  - Plan 090 separating-piece tests unchanged.
- Live, harness: `SpawnDockingPair`, dock as before; then a pass beside the target's side that would have hit the
  sphere.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Drag-cube boxes are not the visual hull (fairings, struts) | Medium | Same boxes the craft rests on; consistent |
| Many parts × many parts per step | Low–Medium | Sphere broad phase per vessel and per box pair |
| Deepest pair only, linear only | Low | Low-speed bubble contacts; angular response recorded as next step |

## Outcome

- M1/M2 (implementer):
  - `VesselCollisionShape.PartBoxes`, `OrientedBoxCollision` (SAT, 15 axes) and `VesselPartCollision` are wired into
    `ResolveUnpackedCollisions` and `ResolveHeldPieceCollisions`.
  - The sphere is the fallback when a vessel has no cubes. Port parts and their parents are skipped while a port pair
    is acquired.
  - 20 new tests.
- Found in review and fixed:
  - **Broad phase too small.** `CollisionRadius` is measured from part origins, so a wide part reaches past it. The
    broad phase is now `max(radius, box reach)` (`VesselPartCollision.Reach`, session `CollisionReach`). That includes
    the held-piece gate, which skipped pieces by the origin radius.
  - **Struts collided.** Live, the first contact was the primary's `crewCabin` against the target's `strutConnector`.
    The stock strut cfg has `DRAG_CUBE { none = True }`, so its box comes from the game-computed cube, and a strut's
    linked mesh spans arbitrary attach points. Compound parts (`CModuleLinkedMesh`:
    `PartStagingEligibility.IsCompoundPart`) are now left out of vessel-vessel boxes.
- How docking reached capture before (implementer, from reading): the sphere clamp holds the centres at `rA + rB`. With
  the port as the farthest part, that leaves the ports under 1 m apart, which is inside capture. This breaks whenever
  another part sets the radius.
- Harness: `CollisionPassReport(lateral, seconds, manualDock, startDistance)`, which logs each contact with its part
  pair; session `NudgePrimary` (developer fixture); `LastVesselPartContact`.
- Live (Space Station Core pair, 100 km orbit, closing 0.8 m/s from a 12 m centre distance):
  - Contact now comes where the parts meet: 3.08 m centre distance head-on, 3.32 m at 1 m lateral, 5.55 m at 4.5 m
    lateral (the side lander cabins). The old sphere stopped every approach at 6.35 m, whatever the direction.
  - The manual dock (20 m gate) still docks.
  - This fixture's ports do not face each other: it points each port along the centre line, and the ports sit off it.
    So head-on auto-capture is not testable on it; a sim test covers port-to-port capture on the box path.
- A 40 m approach drifts ~6 m sideways over 50 s from relative orbital motion at 100 km and misses. That is the reason
  for `startDistance`.
- Session tests (box path, inline cubes on every part): a port-to-port pair closing at 0.3 m/s from a ~5 m gap
  auto-captures without the manual dock (6 parts, port parented to port), and two tanks placed 1 m apart are pushed out.
  `dotnet test`: Data 706, Sim 1856.
- Deferred: angular response to an off-centre contact (the push is linear, as the sphere's was).
