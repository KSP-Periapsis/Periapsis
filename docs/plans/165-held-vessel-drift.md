# 165-held-vessel-drift.md — a craft held on a slowly turning body stays put while another vessel is controlled

**Status:** DONE, uncommitted (2026-10-11)
**Branch:** `165-crew-spawned-vessel`

## Found (harness, first EVA on body 6)

New harness `CrewPrimary()` (session `CrewPrimaryFromRoster()`) seats the default crew in a vessel added by
`SpawnVesselInOrbit`. `Two-Stage Lander` crewed, landed on body 6 by `PoweredLandingReport`, then `Eva()`: 13 s of
walking/jetpacking later `DescribeVessels` put the lander **7,378 m** from the person — about body 6's orbital speed
round its parent (≈ 540 m/s) × 13 s. The person's own motion was sane (walked 11.6 m in 4 s).

Cause (from plan 161): `World.TryLandedRails` returns null when the surface state is a degenerate ellipse (e within
1e-10 of 1 — a slowly turning body), and `AdvanceRailsCore` then falls through to Kepler propagation of the vessel's
stale record, so a "held" craft moves.

## Change

`TryLandedRails` never returns null for a held vessel on a body with gravity: when the true surface state cannot be
elementised (or has no angular momentum), the record is built with the surface velocity plus a small eastward floor
(0.05 m/s) so the elements are valid. The record is bookkeeping only: the hold re-pins it at the body-fixed point
every rails step, and switching control back restores from the point (plan 161).

## Tests

World-level: a vessel held on a near-static body (and a non-turning one) advanced on rails for 600 s, alone and while
another vessel is primary, stays within 0.1 m of its body-fixed point; fails on the old code.

## Outcome

Implemented in `World.TryLandedRails` (Plan 165): surface velocity, plus an eastward floor of 0.05 m/s (doubled up to
1 m/s if still degenerate) when the true state has no angular momentum or is a degenerate ellipse; null only for a body
without gravity. Every holder (`SetLandedBodyFixed` from EVA, clamps, debris, `SwitchControlTo`, load) and the per-step
pin in `AdvanceRailsCore` go through it, so there is no other path to change. Tests:
`WorldHeldNearStatic165Tests` (8: non-turning, rotPeriod 1e12, 138984 s, home-like; alone and while another vessel is
primary, 600 s, drift < 0.1 m): the 4 non-turning/near-static cases fail without the change, all pass with it.
Suite: 736 data + 2090 sim pass; plugins synced. The live 7.4 km drift was not re-run in Unity.

## Live check

Crewed `Two-Stage Lander` landed on body 6, `Eva()`, 7 s of walking/standing, then 60 s more: lander **20.9 m** from
the person both times (before: 7,378 m after 13 s); person on the ground at 0.350 m clearance; `PlantFlag` ok.
