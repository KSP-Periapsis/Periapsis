# part-geometry-vessel-collision.md — Vessels collide by their parts, not a bounding sphere

**Status:** STUB (2026-10-09). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-part-geometry-vessel-collision.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Moved from:** `known-bugs.md` (the entries below, verbatim) — this is a missing feature, not a defect.

## Goal

Two unpacked vessels collide by their parts' geometry, so a long station and a small probe neither pass through each other nor bounce off an invisible sphere.

## Background (from known-bugs)

#### Vessel–vessel collision is a bounding sphere, not part geometry — [reported]

`docs/plans/023c-docking-and-translation-rcs.md:138` and `sim/Physics/VesselActivationRanges.cs:8`
(*"collision used while more than one vessel is unpacked. **Not part colliders.**"*). Orbit
unpack/pack (200 m / 350 m) resolves sphere collisions, so two long docks can pass through each
other, or a small probe can bounce off a sphere far larger than the target's visible hull. Part mesh
colliders are Future Enhancement 1.

## Before planning

- Re-measure: the numbers above were true when recorded; check them against current `main` first.
- Read the specs and earlier plans the background cites before choosing an approach.
