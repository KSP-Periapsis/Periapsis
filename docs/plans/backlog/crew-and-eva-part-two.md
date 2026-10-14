# crew-and-eva-part-two.md — Crew and EVA, part two

**Status:** STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-crew-and-eva-part-two.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

Lift the limits plan 071 shipped with: switch control to vessels outside the physics bubble, an EVA chute, ladders and grabbing on to a vessel, and crew portraits/experience.

## Background (from known-bugs)

#### Crew and EVA: deferred limits — [design gaps, plan 071]

- ~~Control can only move to vessels inside the physics bubble (2.5 km)~~ Done: plan 122 (any range, any body). No tracking-view switching yet.
- No interiors, portraits, experience or traits; roles only colour the suit.
- The person outside and flags are primitive stand-ins (never the install's models); a proper model is an art task.
- ~~No EVA chute~~ Done: plan 196 (no steering); canopy drawn by plan 247. Ladders and grabbing: plan 214 (ladders only; no grabbing of arbitrary hull, no editor ladder setting).
- The part catalogue's `kerbalEVA` entry declares no seats, so `DescribeCrew` shows "1/0 seats" for a person outside (cosmetic).
- ~~Flight has no part right-click menu; EVA buttons live in the crew panel.~~ Done: plan 072's part window has "Go EVA: <name>" per crew member.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
