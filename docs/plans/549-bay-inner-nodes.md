# Plan 549: a part held inside a service bay attaches inside

**Source:** owner report 2026-10-23: "Unable to place items inside the service bay; they want to attach to the outside." Suspected regression of plans 521, 525, 528.

## Diagnosis

Measured with `editor-nodes` (`PERIAPSIS_NODES_BAY=1`, an open `ServiceBay_125_v2` as the root, parts held while the camera looks in from several sides) and in sim tests.

- **Stack nodes.** Plan 521's handicap (0.06 m / 8 px) is added to every pair whose nodes point the same way. A part held with its node already inside the bay, past the inner node, is nearest to that inner node, but a single-node part (its node faces the way the inner node does) pays the handicap while the outer node (opposed) does not, so the outer node won although the part was held 3 cm inside the inner one. Stock two-node parts (battery bank, probe core, tank) are not affected: both held nodes exist, the mating one is always opposed.
- **Surface, open bay.** The cursor ray's nearest triangle is the inner wall when the ray enters through a door opening: the hover mounted at radius 0.60 m with the normal toward the axis (`normalDotOut` -1.00), so inner walls work. Looking straight along the door axis, the ray passes through both openings and hits nothing (free hover, no mount): the walls are edge-on there.
- **Surface, closed bay (the editor default, "Closed at launch").** The nearest triangle is the shell's outer face (radius 0.63 m, normal outward), for every cursor position: a part is always mounted on the outside. Nothing in 521/525/528 changed this; the surface path (`SurfaceHitUnderCursor`, `EvaluateSurface`, `IsRadialFirst`) takes the nearest drawn triangle, so what is on screen is what is hit. Opening the bay (part window, "Open at launch") exposes the inner walls.

## Change

`EditorPlacement.FindStackCandidate`: the same-facing handicap does not apply when the held node already lies on the side the parent node points to (the held part is inside the bay, past the inner node). The outer node still wins for a part held between the outer and inner node (plan 521's case) and outside.

Not changed: the surface path (no fault found); a closed bay mounts on its outside, an open one on its inner wall through the opening.

## Tests

`tests/Periapsis.Sim.Tests/ServiceBay549Tests.cs`: single-node parts held inside and outside both bays snap to the inner / outer node as held; stock two-node parts held at an inner node snap to it. `editor-nodes` with `PERIAPSIS_NODES_BAY=1` (and `PERIAPSIS_BAY_CLOSED=1`) logs the hover, ghost radius and the ray's hit normal for each camera direction.

## Outcome

- 74 targeted tests pass (the new ones, 521, 525, 528, editor placement, attach).
- Harness: open bay, thermometer from az 60: mounts at ghostRadial 0.60 on the inner wall (normal inward); closed bay: always 0.63 on the outside, as diagnosed. Not changed in this plan.
