# 1580: a lattice clamp girder's stacked sections overlap so the grid matches

**Status:** done. **Branch:** `1580-clamp-girder-overlap`. **Follows:** 1568.

## Problem

Owner 2026-11-08, on the ReStock launch stability enhancer after plan 1568: "looks better, but it is not really connected, the parts need to be closer to actually
be attached as they need to overlap somewhat for the grid to match up."

## Diagnosis

Measured with `-harness pad-idle` against the mods install (a temporary camera and a stretched drop of 8 m, world hidden, to see the join):

- ReStock's `obj_girder` is a real lattice of three 1 m bays, not a texture tube: end post caps at 0 m and 3 m below the truss origin (reach 0.350), brackets at 1 m and 2 m
  (reach 0.361), X braces in the first two bays and only a bare stub (a thin pole) in the last bay (it is meant to sit in the footing). The stock girder is a plain textured box.
- Plan 410 stacks copies of the section one section length apart (here 3.0 m). The brackets then fall at 1, 2, 4, 5 m: a two-bay span with no bracket at every join, the empty
  last bay of one section sits directly above the braced first bay of the next, and the post caps meet in a visible notch. The lattice did not line up.

## Change

- `LaunchClampRule.SectionPitch(vertices, meshLength)`: reads the lattice node spacing from the mesh. Nodes are the clusters of vertices that reach 99 % of the mesh's widest reach;
  the next section starts on the last node (z = 2.0 for ReStock), so the stub is overlapped by the next section's first bay and every bracket of the stack is 1 m from the next.
  A mesh whose only nodes are its ends (the stock girder), or whose last node leaves under a third of the mesh, keeps the mesh length as the pitch (the plan 410 rule).
- `LaunchClampRule.TowerStackCount` and `TowerStackScale`: the stack is `(count - 1) * pitch + length` tall; the count is the one nearest the drop and the scale makes it reach the
  ground exactly. With pitch = length they equal the plan 410 functions (tested).
- `LaunchClampNodes`: measures the pitch once at capture (`MeasureSectionPitch`, all vertices of the truss meshes in the truss frame), stacks copies at that pitch. The pad-idle clamp
  rows now also report `sectionCount`, `sectionPitchMetres` and `meshLengthMetres`.

## Tests

`PartPoseRulesTests`: `Plan1580_*` (the ReStock vertex shape gives 2.0 m, a tube gives its length, stack count and scale for 2.6 to 31 m reach the ground and stay 0.7 to 1.3,
pitch = length equals plan 410). Head: `-harness pad-idle` on the mods install (pitch 2, foot 0 m) and the reference install (pitch = mesh length 2.5346, count 1, foot 0 m).

## Outcome

Before and after pictures (drop forced to 8 m, close and wide) show a continuous lattice with a bracket every metre across the joins; the ReStock clamp on its real pad is one section
(2.59 m drop), unchanged (scale 0.8627, foot 0 m). See the hand-back.
