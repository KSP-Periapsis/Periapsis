# hull-ground-contact.md — Hull ground contact (belly landings)

**Status:** PARTLY DONE by plan 105 (2026-10-10): craft with any wheel or leg part have hull contact. Still open: craft
with neither, and lifting plan 072c's loaded-gear refusal. Was: STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-hull-ground-contact.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

A landed craft with no gear or legs down rests on its hull: a plane can retract its gear on the runway or belly-land, and a rocket lying on its side stays put. Today the legacy surface hold assumes a nose-up rocket.

## Background (from known-bugs)

#### No belly landing: gear can only retract while unloaded — [verified 2026-10-05, plan 072c]

With every contact element retracted, a landed craft falls back to the legacy surface hold, which assumes
a nose-up rocket: an upright plane retracting its gear on the runway ended 7.8 m up, standing on its tail,
and stayed there after re-extending ("out of probe range"). 072c therefore refuses to retract gear or legs
that carry load ("carrying load"; G reports "gear is carrying load"). A real fix is hull contact for a
landed craft without gear.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
