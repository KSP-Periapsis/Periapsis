# 200-chute-canopy-face.md — An open canopy meets the flow with its broad cube face

**Status:** DONE (2026-10-12), no code change: the canopy-face rule was refuted by the other chutes. Measurements recorded; pressure and re-entry entries closed.
**Branch:** `200-chute-canopy-face`
**Fixes:** known-bugs "Stored pressure curve not confirmed against the reference" (item 5: the curve is followed; readout lag only) and "Re-entry: an unshielded stack turns broadside and burns" (from the reference start it does neither). Updates "Chute landing speed too high" and "Main chute full-open jolt". Adds "Re-entry attitude drifts off retrograde under stability assist".
**Evidence:** `OBS-2026-10-12-single-chute-descent-reconstruction` (item 3a, `[P]`) with `OBS-2026-10-12` item 3b.

## Problem (measured)

Reference flight, Mk16 + Mk1 pod: steady **5.58 m/s** at touchdown (ρ 1.085 kg/m³; 5.26 m/s scaled to 1.22). Ours,
same parts (`Kerbal 1` split to pod + `parachuteSingle`, 940 kg): **6.70 m/s**, i.e. a 1.62× drag shortfall.

- Our chute's in-flight cube drag at steady descent: 9,142 N at 6.93 m/s, drag/q ≈ 317 m². The reference's lone
  `parachuteSingle` `DEPLOYED` cube with the flow along part ±Y gives **336 m²** (item 3b). So the canopy cube itself
  agrees within 6 %.
- But the reference craft must carry its weight: 940 kg × 9.81 / q(5.58 m/s, 1.085) ≈ **546 m²**, about 1.6× the lone
  value, on the same parts.
- The cube's side faces give exactly that: `±X` 72.79 m² × Cd 7.57 = **551**, against `±Y` 52.78 × 8.568 / 6.533 (plan 117
  noted the sideways > axial anomaly). In flight the reference canopy presents the cube's X face to the flow, while
  the lone evaluation pushed the flow along Y.

## Solution `[P]`

A chute's canopy cubes (`SEMIDEPLOYED`, `DEPLOYED`) are flown turned 90° about the cube's Z axis: X and Y swap (faces,
centre, extent), so flow along the part's axis meets the X faces. The `PACKED` cube is unchanged. Opening blends go
from the packed cube to the turned semi cube, and from the turned semi to the turned deployed cube. That is one
function in `DragCubeBlend.ForParachuteState`, so the stock chutes and the EVA canopy (plan 196) all follow. Face
occlusion must be computed for the turned cube, not the stored one; check where reductions are indexed.

## Verification

- Unit: the turned `parachuteSingle` `DEPLOYED` cube's Y faces equal the stored X faces (literal values 72.79 / 7.57).
  `DescentRateTests` re-pinned with the new value, and the expected terminal speed computed in the test from those
  literals within 3 %.
- Live: the same `Kerbal 1` split-and-drop (harness, ~14 km): touchdown speed against 5.26 m/s (sea-level-scaled
  reference). Opening profile recorded for the next plan.
- Regression: `Kerbal X` / `parachuteLarge` descent (`DeorbitAndLandReport`) still lands; record its speed.

## Not in this plan

The opening shape. The reference's drag area grows roughly as the cube of the opening fraction (1 Hz estimate:
3 → 7 → 11 → 18 → 53 → 119 → 253 → 450 m² over 8 s), not linearly. A fit needs the 10 Hz trace; requested in known-bugs.

## Outcome

- **Turn rule tried and withdrawn.** Implemented, it brought `parachuteSingle` to 5.60 m/s (reference 5.58). But the
  other stock chutes' deployed cubes put their larger drag on Y (`parachuteLarge` X 52.6 / 13.2 against Y 115 / 22.3;
  radial and drogue alike). The turn cut `parachuteLarge` to ~27 % and failed
  `SurfaceDebrisTests.Booster_with_a_chute_from_1_km_lands_below_its_tolerance`. The shipped game's `parachuteLarge` lands
  at 4.8 m/s, needing *more* drag, not less. Code discarded. The likely lever is a shared in-flight term (known-bugs).
- **Re-entry (item 7).** Our test craft from the reference's start (70 km, 3,008 m/s surface, −10.65°): bottom 49.2 km at
  ~70 s, out at ~150 s, hottest 29.5 %, nothing lost, no broadside. Plan 135's 3,200 m/s was *surface* speed, about
  190 m/s faster and deeper than the reference's orbital 3,200. Attitude drift logged as a new entry.
- **Pressure (item 5).** Reference readings follow the stored curve within ±0.55 % (lag-sized), so the entry closes.
- The four observation records were committed separately (`docs/observations/`), attributed to the researcher.
