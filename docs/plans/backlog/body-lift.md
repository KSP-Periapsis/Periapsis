# body-lift.md — Body lift from drag cubes

**Status:** STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-body-lift.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

Fuselages, tanks and nose cones make lift from the `BodyLift` curves and `bodyLiftMultiplier`, so spaceplanes fly like spaceplanes and a rocket at high angle of attack behaves realistically.

## Background (from known-bugs)

#### Body lift from drag cubes not implemented — [design gap, 049]

`Physics.cfg` ships a `BodyLift` curve set and `bodyLiftMultiplier = 18` ("lift from
non-lifting/control-surface parts"), and the user reports that bodies do lift in the reference game.
`DragCubeSampler` produces pure drag. Tanks, fuselages and nose cones therefore make no lift.
Needed for spaceplanes and for realistic high-AoA rocket behaviour. Own plan.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
