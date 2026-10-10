# 151-rcs-root-position.md — RCS nozzle arms drop the model root's own position, as the drawn model does

**Status:** DONE (2026-10-10). One-line rule change in `RcsData`, corpus test, live re-check.
**Branch:** `151-rcs-root-position`
**Fixes:** the "nozzle positions include the model root's own local position" item of known-bugs "RCS nozzle geometry
approximations" (plan 148 follow-up).

## Why

`PartLoader` zeroes the `.mu` root's own position when it draws a part (`docs/18` §10.9: scene junk) and keeps its
rotation and scale. `RcsData.WalkToTarget` kept all three, so a nozzle's arm was offset from where it is drawn by the
root's position: `vernierEngine` root at (−0.11, 0, 1.274) × 2 → nozzle 2.58 m from the part origin; `linearRcs` root
at z −0.279 → 0.36 m instead of 0.08 m.

## Change

`WalkToTarget(..., isRoot)`: the root node contributes rotation and scale, not position. Directions were already
unaffected (rotation only).

## Outcome

- Corpus (`Corpus_single_nozzle_parts_drop_the_model_root_position`): `linearRcs` nozzle 0.079 m, push cos −1.00 with
  its offset; `RCSLinearSmall` 0.078 m, cos −1.00; `vernierEngine` 0.225 m (was 2.58), cos −0.45 — the −Y rule now
  fits both linear ports; the vernier stays unresolved.
- Tests: Data 735 (+1), Sim 2035, green.
- Live, `Super-Heavy Lander`, 100 km, `RcsRotationDrift("right", 5)`: 1.43 m/s right (forward −0.07), rotation
  0.128 rad/s about body Y — unchanged from the plan 145 reading (~0.12), so that residual is the translation law, not
  the arms (known-bugs keeps it).
