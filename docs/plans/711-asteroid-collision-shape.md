# 711-asteroid-collision-shape.md - A rock is touched as its drawn shape

**Status:** DONE (2026-10-28). **Branch:** `711-asteroid-collision-shape`. Owner pre-approved (2026-10-27). Follows plans 688 and 697; evidence in [`docs/41`](../41-space-objects.md) section 9. No task doc: implemented directly.

## Goal

An asteroid's collision follows its drawn (procedural) shape more closely than the sphere of its class radius, cheaply.

## Measured first

Radial gap over the vertices of 40 seeded rocks, as a fraction of the class radius (the mesh's farthest point is at 1, so the sphere's gap at a vertex is 1 minus its radius):

| Collider | Max gap | Mean gap | Class A (2.6 m) mean / max | Class D (15 m) | Class G (85 m) |
|---|---|---|---|---|---|
| Sphere (plan 697) | 0.519 | 0.218 | 0.57 / 1.35 m | 3.26 / 7.79 m | 18.5 / 44.1 m |
| Convex hull of the mesh | 0.202 | 0.020 | 0.05 / 0.52 m | 0.30 / 3.02 m | 1.69 / 17.1 m |

The hull (the mean is 2 percent of the radius) is tight enough: one hull per rock, no convex pieces. The hull's maximum is a vertex at the bottom of a concavity, a point a craft does not reach. Every mesh vertex is inside the hull (the test asserts it).

## Change

- `RockShape.Turn(seed)`: the rock's fixed turn in the sim frame. The Godot head used a Godot-frame Euler turn of its own; it now draws the mesh through this one (`AsteroidNodes.TurnOf`, mapped to Godot axes), so what is drawn is what is touched.
- `RockCollider` (`sim/SpaceObjects`): the convex hull of the turned mesh at unit scale (incremental hull, 6 ms to build, up to 468 faces and about 200 vertices; built once per seed and kept). `TryBox` tests one part box against it by separating axes: the hull's face normals and the box's three axes (the edge-edge axes are left out: neighbouring hull faces differ by a few degrees).
- `VesselPartCollision.TryHullAgainstBoxes`: the plan 697 contract (deepest part, normal rock to box, the rock treated as immovable), a bounding-sphere cull per box before the hull is asked. `ResolveRockContacts` uses it in place of `TrySphereAgainstBoxes`. The grab (the deepest part is a claw facing the rock) and the held rock are unchanged; the drill never touches the shape (it works on a held rock).

## Cost

`TryBox` is 21 to 35 microseconds per box that is inside the rock's bounding sphere (worst case: every face and vertex read, a box that does overlap); boxes outside it cost one distance test. A craft touching a rock has a handful of boxes in reach, so a step costs well under 0.2 ms; a rock out of reach of the craft costs nothing as before.

## Tests

`Asteroids711Tests` (4): the gap (every vertex inside the hull, mean under 3 percent, max under 25 percent, the sphere's mean at least 5 times the hull's), a box 0.5 m in is a contact and 1 m out is clear in 60 directions on a seeded rock (depth and normal), the cost bound, one hull per seed. `Asteroids697Tests` fixtures place the rock by the hull's radius along the approach line (a sphere's radius put a flat rock's surface 0.5 to 1 m away). Harness `-harness asteroid-grab -site orbit`: `asteroid-contact.png` (the claw against the hull at first touch), the grab still latches.

## Left

None for collision. A comet's coma and tail have no collision (plan 688's stub).
