# 737 - The facility sweep tests a craft by its parts' own shape

**Fixes:** the "Not changed" remainder of plan 734: the stock `Aeris 4A` was stopped in front of the level-2 research walkway bridge by the facility sweep's bounding spheres (owner screenshot 2026-10-29, plane stopped right in front of the bridge).

## Problem

`FacilityContactProbe.Measure` sweeps one bounding sphere per part (half the drag cube's diagonal) from the last clear pose to the current one. A sphere is far fatter than a long, thin part: on the `Aeris 4A` the spheres reach 4.7 m over the ground against a hull 3.1 m high, and the bridge's underside is 3.76 m. The plane stopped where its spheres, not its hull, met the truss.

## Measured

Level-2 world (research building at level 2, `RnD_bridg2`), the install's `Aeris 4A` put down every 0.25 m along site x -464, z -160 to -210 (`FacilitySweepShape737Tests`):

| | bounding spheres | narrow phase |
|---|---|---|
| sweep hits on the bridge | 93 | 0 |
| plane's hull top (HullPoints), m over the centre of mass | 2.471 | 2.471 |
| hull top, site-local y (m) / underside of the bridge | 27.94 / 28.6 | |
| clearance of the real hull under the bridge | 0.66 m (hull 3.13 m high, centre of mass 25.47, bridge underside 3.76 m over the ground) | |

The highest parts are the fin (`delta.small`, `elevon3`: 2.48 m over the centre of mass by their boxes). The hull stays under the deck by 0.66 m; the spheres reached 0.5 m or more over it.

The harness (`-harness facilities`, step I): the plane taxied under the bridge at 0.25 m steps with every building at level 3 and the research building at level 2 (plan 736's debug path): 0 sweep hits on the bridge; picture `facilities-plane-under-bridge-1600x900.png`.

A wall across the road that does cut the plane (`A_wall_across_the_road_still_stops_the_stock_plane`): 112 narrow-phase hits against the wall, the first by the fin's elevon at z -235.25.

## Change

- `sim/Physics/VesselCollisionShape.cs`: `CollisionSphere` gets `Narrowable` (true for the per-part spheres of the part-extent level, false for a deployable's cover sphere and the whole-craft sphere). `PartSweepSamples.Build` covers the surface of a part's oriented box (its drag cube, as `PartBoxes` places it) with sample spheres lying inside the box (radius: the smallest half extent, 0.1 to 0.3 m; spacing grown so a part has about 100 at most), so a face has no overhang.
- `sim/Presentation/DemoFreePlaySession.cs`: `TryGetFacilitySweepSamples(partId)` (built on first use per part, cleared when the part list is replaced) and `FacilitySweepFloor()` (the landed-craft ground margin of `GetFacilityCollisionSpheres`, now shared).
- `sim/Collision/FacilityCollisionWorld.cs`: `LastCastOverlapped`, the shapes the last sphere cast's sphere already overlapped at its start (the cast ignores them).
- `sim/Collision/FacilityContactProbe.cs`: the bounding sphere is the broad phase. A part whose sphere hits (or already overlaps) a shape that is neither ground nor a roof the craft stands on is swept again by its box-surface samples, each from its own last-clear to its current position; only a hit of those is a contact (earliest, with its own point, normal and push-back). A sample whose sphere would reach below a landed craft's ground margin is left out, as the broad phase trims its sphere. A part with no box data keeps the sphere result. `NarrowPhase` (default on) turns it off for tests that compare the two.

**Why overlap counts as broad:** a bounding sphere meets a wall up to a metre before the part does, and from then on its cast ignores the wall (a shape overlapped at the start). Waiting for a cast hit made the plan's first version drive a rover through a wall (`GearBuildingContact544Tests`, five failures); the overlap list closes that.

## Cost

Nothing runs in free flight or at rest: the narrow phase starts only for a part whose bounding sphere is in contact with a facility, and then casts at most about 100 samples for that part (a few microseconds each against the BVH). `PERIAPSIS_FRAME_PROF=1`, the 600-part craft (`tools/gen-big-craft.py`), `-harness launch` and `pad-idle`, branch against a worktree of `origin/main`, alternated: `fp.sweep` 0.04 ms against 0.04 to 0.08 ms a frame (the added overlap check per moving part), `fp.measure` 0.14 to 0.21 ms in both, wall frame means within the run-to-run spread (17.4 to 17.7 against 17.3 to 17.7 ms idle). No growth with the part count in the free case.

## Tests

`FacilitySweepShape737Tests` (3: sample spheres inside the box; the install-backed taxi under the level-2 bridge, no bridge hit with the narrow phase and the sphere-only count printed for the record; a wall across the road that cuts the hull still stops the plane). Two existing tests expressed the sphere behaviour and changed with it: `FacilityContactProbe263Tests.SphereSweptIntoAWall_PushesBackByThePenetration` runs the broad phase alone (`NarrowPhase = false`, it measures the sphere's depth); `GearBuildingContact544Tests` footing 0.55 to 0.8 m high and plinth 0.8 to 0.3 m, since the rover's body clears a 0.55 m footing by its real box and its wheels stall on a 0.8 m step before touching the wall (the premise of those two cases was the sphere reaching further than the part).

## Not changed

- A deploy-state cover sphere (extended panels) is still a sphere: no box data.
- The wheels' surface rays, the hull points and the support cast are as before.
