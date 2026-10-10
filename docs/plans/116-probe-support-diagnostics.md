# 116-probe-support-diagnostics.md — Probe diagnostics for the facility rest

**Status:** DONE (2026-10-10). Diagnostics only; corrects one known-bugs entry.
**Branch:** `116-stale-facility-rest`

## Goal

Make the facility probe say why it did not report, and what the support cast found, so a craft "resting on a facility"
can be explained from the harness instead of guessed from collider censuses.

## Problem

Plan 115's review saw a rover held 4.86 m above the Administration building's ground collider, "resting on a
facility", with no wheel loaded. A sphere-cast census around the craft found nothing. That census cast along the site
transform's up, which is not local up there, so the entry was recorded as a stale resting surface.

## Solution

`VesselCollisionProbe` gains two read-only diagnostics:
- `LastSkipReason`: which early return stopped `MeasureAndReport` (no session, world scale, facility not ready, no
  spheres, no primary physics, no collider frame), or null when it ran through. A skip reports nothing, and the
  session keeps its previous resting surface.
- `LastSupport`: the support cast's last answer: `collider r=radius`, `none`, or which filter nulled it.

## Outcome

Live, at the same spot: `skip=` (null), `support=col_polySurface852 r=600070.929`. That is the Administration
building's parapet wall, and a capture shows the rover balanced on top of it. The rest is real, not stale. The
known-bugs entry is corrected in place to the actual gap (the rigid rest has no tipping).
