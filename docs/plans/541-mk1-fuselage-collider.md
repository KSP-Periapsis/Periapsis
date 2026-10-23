# 541-mk1-fuselage-collider.md — the flight's ground contact rests on the drawn skin, not on drag-cube box corners

**Status:** DONE (2026-10-23). Godot head and shared sim/data.
**Branch:** `541-mk1-fuselage-collider`
**Fixes:** owner report 2026-10-23: "The Mk1 Liquid Fuel Fuselage seems to have a collider bigger than its visuals"; in flight the plane rested on the fuselage's invisible bigger shape before the fuselage touched the ground visually.

## Problem and cause

Measured on `MK1Fuselage` (title "Mk1 Liquid Fuel Fuselage"):

- The model (`Fuselage.mu`): skin radius 0.625 m, 1.938 m long; its `CylCOL` collision mesh has the same radius. No MODEL `scale`, `rescaleFactor = 1`, no root rotation: plans 526 and 527 do not touch it.
- The stored drag cube (the box `PartExtentKey` tables hold): 1.25 x 1.938 x 1.25 m = the mesh box. Length and radius agree with the mesh to 1 mm.
- The editor's surface hit and picking ray-cast the drawn triangles (`MeshRayCast`): they lie on the skin by construction.
- The flight ground contact (`SupportPointCache`, 26 directions) took the 8 **corners of that box**. Round about the axis, a box corner at 45 degrees stands 0.884 m from the axis, 0.26 m (13 % of the part) beyond the 0.625 m skin; every round part (tank, fuselage, engine, cone, 313 of 338 parts with a cube and a model) has such corners (census below). A plane that rolls or rocks on its gear touched the ground on a corner nobody can see.

## Solution

- `PartHullPoints` (data): for each part (and variant), the mesh vertex farthest along each of 74 directions (`{-2..2}^3`, primitive vectors), in the part frame and metres, equal points merged (the Mk1 fuselage: 48 points).
- `SupportPointCache` / `VesselCollisionShape.SupportPoints` take them in place of the box corners (a part without them keeps its box); each point is clamped to the part's stored box, so the contact never reaches farther than before. `PartModelData.HullPoints` builds them with the other model data; `DemoFreePlaySession` holds them (`_partHullPoints`), `VerifyPoseCaches` compares with the same points.
- The sampling is 4-step (`{-4..4}^3`, primitive vectors) and the cache gains 24 steep directions when it has mesh points (a body axis tilted 17 degrees to each side): with 26 only, a rocket whose engine skirt stands 1.4 m below its boosters stood on 3 rim points with the centre of mass on their edge and toppled after the clamps released (`LandedHold096Tests`); with them the skirt keeps a ring. The hull then has up to 50 points (was 26).
- `ChuteWobble329Tests` tilt 0: peak limit 0.05 to 0.5 rad/s (the loop runs to touchdown; the pod now lands on its heat shield's rim points, 0.28 rad/s; the guarded wobble was 7-9).
- Not changed: the box (`BoxClearanceBelowCentre`, inertia), the drag cubes, the editor's picking.

## Outcome

- Census (`SurfaceExtent541Tests`, install): of 338 parts with a cube and a model, the box corners stood beyond the drawn mesh by more than 5 % of the part's size in 313 (MK1Fuselage 13 %, 0.26 m; nose cones 42-70 %, wings 30-64 %, engines 15-50 %); the hull points: 0 outliers. The stored box extents themselves agree with the mesh box within 5 % for 290 of 338 parts; outliers are deployable or extended parts (fairings, ladders, antennas, drills, landing legs, wheels), unchanged here.
- Stock planes with the Mk1 fuselage (Aeris 4A, Mallard, Osprey, Albatross 3) at rest on the runway: every wheel carries load and no hull point touches (test).
- **Not fixed, found on the way:** Ravenspear Mk1, Ravenspear Mk3 and Thunderbird tip back onto the tail within 5 s of spawning (pitch 17, 2.5 and 11 degrees, nose wheel load 0, one hull point in contact), with or without this change: their centre of mass is at or behind the main gear line in the sim (Thunderbird: CoM z -4.69, main gear -4.67). Whether the original rests level is not known; entered in known-bugs.

## File changes

| File | Change |
|---|---|
| `data/Parts/PartHullPoints.cs` (new), `data/Parts/PartMeshBounds.cs` | Hull points; `ForEachVertex`, `ModelPath` shared |
| `sim/Physics/SupportPointCache.cs`, `VesselCollisionShape.cs` | Hull points instead of box corners |
| `sim/Presentation/PartModelData.cs`, `DemoFreePlaySession.cs`, `DemoFreePlaySession.PoseCaches.cs` | Carried to the contact |
| `tests/Periapsis.Sim.Tests/SurfaceExtent541Tests.cs` (new) | Census, Mk1 fuselage radius, planes rest on wheels |
| `docs/plans/known-bugs.md` | Tail tip-back of three stock planes |
