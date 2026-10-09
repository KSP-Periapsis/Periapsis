# rotor-blade-lift.md — Rotor and propeller blades make lift

**Status:** STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-rotor-blade-lift.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

The 6 stock blades with `liftingSurfaceCurve = Custom` and inline curves make lift, so rotor and propeller craft work.

## Background (from known-bugs)

#### Rotor/propeller blades make no lift — [design gap, 049]

6 stock blades name `liftingSurfaceCurve = Custom` with inline curves. The reader keeps the name and
the sampler skips surfaces whose curve set `Physics.cfg` does not define, so these make no lift.

**Follow-up (not in 049):** no mid-air spawn for a glider lift-vs-weight test. File for when an
air-spawn point exists.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
