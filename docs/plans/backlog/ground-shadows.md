# ground-shadows.md — Craft cast shadows on the ground and on each other

**Status:** STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-ground-shadows.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

Craft, close-range terrain and facility meshes cast and receive sun shadows, stable as the camera moves, with a graphics-quality setting to turn them off. Planet-scale meshes never cast.

## Background (from known-bugs)

#### UPCOMING FEATURE: shadows on the ground (and craft on craft) — [requested 2026-10-08, owner]

Nothing casts a shadow yet. The sun light has shadows switched off on purpose (`BodyRenderer`:
planet-scale meshes self-shadowed as crawling cascade acne on 7 km facets). Ground shadows need their own
plan: shadows only for craft and close-range terrain and facility meshes (shadow distance in metres around
the camera, or a separate shadow-casting light, or culling layers), never the planet-scale meshes; check
the near/far clip and the floating-origin scale so cascades are stable; settings toggle under plan 032c's
graphics quality.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
