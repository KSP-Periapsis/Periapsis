# deployed-drag-cubes.md — Drag follows deployment state

**Status:** PARTLY DONE by plan 111 (2026-10-10): `Retracted`/`Deployed` and `RETRACTED`/`EXTENDED_A`/`EXTENDED_B`
(gear, legs, antennas, radiators, panels). Plan 125 (2026-10-10) added control-surface deflection (`neutral`/`fullDeflectionPos`/`fullDeflectionNeg`) and airbrakes. Plan 193 (2026-10-12) added `A`/`B` animate-generic parts (bays, docking ports, science, inflatable shield). Plan 209 (2026-10-13) added part variants (numeric labels; variant textures and attach-node moves still open). Still open: robotics, science deploy (`DEPLOY_A`/…). Was: STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-deployed-drag-cubes.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

Every part whose drag cubes describe deployment states (89 of 491 part entries) flies the cube of its current state, blended across transitions, as chutes already do since plan 050.

## Background (from known-bugs)

#### Drag-cube label ignores deployment state — [design gap, 048]

Parts whose cubes are deployment states (`RETRACTED;EXTENDED_A;…`, `A;B`, `0;1`, …) always use one
fixed label: the retracted/packed one if there is one, otherwise the first stored label. That applies
to 89 of 491 resolved part entries. Deployed solar panels, antennas, gear and similar keep their
stowed drag. `Fairing;Clean` is handled: `Fairing` when a part hangs off the fairing node, else
`Clean`. Fix when parts have animation/deploy state in the sim.

**Narrowed by plan 050:** the five `ModuleParachute` parts now fly the cube of their deployment state
(`PACKED` / `SEMIDEPLOYED` / `DEPLOYED`, blended across transitions) through
`VesselDragOcclusion.CubeOverrides`. Everything else in the 89 is still open.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
