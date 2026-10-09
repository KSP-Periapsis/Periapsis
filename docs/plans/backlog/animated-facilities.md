# animated-facilities.md — Space-centre buildings animate

**Status:** STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-animated-facilities.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

The 12 facility prefabs with skinned meshes are posed and animated instead of drawn in their bind pose.

## Background (from known-bugs)

#### Space-centre buildings rendered in bind pose — [reported], expected for 036d

12 facility prefabs carry `SkinnedMeshRenderer` components with `m_BindPose` element order undetermined
(`docs/14` §7.19.9, `docs/20` §12 item 7). They render in their rest pose rather than animated.
This is expected until skeletal animation is implemented.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
