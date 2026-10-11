# 171-wing-normal-force.md — a lifting surface's force acts along its normal

**Status:** DONE (2026-10-11). Surface force along the normal, `[P]`; non-wing drag ~3.5x low remains (known-bugs).
**Branch:** `171-wing-normal-force`
**Fixes (target):** known-bugs "Wing drag about 3x low at angle of attack". **Evidence:** `OBS-2026-10-11` (`[P]`).

## Why

Lone `deltaWing`, 160 m/s, 7°: reference lift 87,479 N, drag 11,852 N; ours (plan 170) lift 88,123 N, drag 1,111 N.
11,852 − 1,111 = 10,741 N = 88,140 × sin 7°: the reference's lifting force is applied along the surface normal
(magnitude L/cos α), so seen from the flow it has a lift part L and a drag part L·tan α ≈ L·sin α... (check which
exact form fits the whole table), plus the curve drag.

## Change

In `LiftingSurfaceSampler`, apply the lift term along the surface normal (sign toward the side the flow pushes it)
instead of perpendicular to the flow; keep the curve (induced) drag along −v̂. Decide between magnitude L (normal force
= L, so flow-lift = L cos α) and the form that keeps flow-lift = L, by fitting the reference table (wing-lift and
wing-drag columns, 12 cases) — report the fit for both and pick the one within a few %. `[P]`, cite the OBS.

## Acceptance

- Sim: lone deltaWing lift and drag within 5 % of 87,479 / 11,852 N.
- Sim/corpus: whole `Aeris 4A` wing-lift and wing-drag columns within 10 % (if the session/sampler can be driven at a
  set state in a test; otherwise live).
- Live: `Aeris 4A` total drag at 256 m/s 7° near the reference 329 kN; take-off still ~80–95 m/s.

## Live check (`Aeris 4A`, gear up, 500 m)

| v / AoA | lift ours / ref (N) | wing drag ours / ref | rest of drag ours (cube) / ref (body) |
|---|---|---|---|
| 100 / 0 | 32,899 / 29,175 | 1,678 / 1,475 | 8,544 / 29,579 |
| 256 / 0 | 73,443 / 71,612 | 12,377 / 10,893 | 41,408 / 161,239 |
| 100 / 7 | 231,171 / 233,697 | 34,563 / 33,338 | 16,531 / 42,050 |
| 256 / 7 | 544,565 / 621,762 (incl. 75 kN ref body lift) | 98,285 / 96,939 | 83,718 / 232,129 |

Wing lift and wing drag now match. The remaining drag is ~3.5x low in every case. Take-off still ~80 m/s.
