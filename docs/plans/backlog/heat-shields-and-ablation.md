# heat-shields-and-ablation.md — Heat shields ablate; chutes have their own heat limit

**Status:** STUB, ablation half taken by plan 118 (2026-10-10); the canopy heat limits remain. Was: STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-heat-shields-and-ablation.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

A capsule with a heat shield survives re-entry by burning ablator, and an unshielded stack loses its exposed parts first. A chute opened too fast or too hot is destroyed by its own canopy limits.

## Background (from known-bugs)

#### Re-entry: an unshielded stack tumbles broadside and burns whole — [measured 2026-10-04, plan 070]

Pod + FL-T400 + LV-T30, engine first: at 3200 m/s, -10 deg and at 2600 m/s, -5 deg the stack holds
engine-first for 15-40 s, then turns broadside (89 deg off retrograde, stability assist on), and the pod,
whose limit is lowest (1200 K), overheats first, then the engine, then the tank: a total loss in both
cases (070 Outcome). Plan 070 expected the engine/tank to go and the pod to survive. The overheat path
itself works (one batch per step, survivors keep flying between losses); the gap is aerodynamic — no
part of this stack is a heat shield, and nothing holds it engine-first. Revisit with ablation (070
Future 1) and once the atmosphere profile above is settled.

#### Chute heating and destruction not modelled — [deferred, 050]

`chuteMaxTemp`, `machHeatMultBase` and the other heat keys are not read. A chute opened at any speed
survives.

**Plan 070 update:** the chute *part* now heats like any other part, against its own `maxTemp`
(`parachuteSingle`: 2500 K), and can overheat and be destroyed. The canopy-specific keys are still unread,
so a deployed canopy has no separate limit; this entry stays open for that (070 Future 5).

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
