# 757: The vapour cone follows the craft at an angle of attack

**Status:** done (owner-reported 2026-10-29, approved).
**Fixes:** known-bugs entry "Vapour cone sits beside the craft at any angle of attack" (deleted).

## Problem
The transonic collar is right with the nose straight into the flow, but with the nose off the flow it hangs to one side of the craft at its step, missing the body.

## Cause
`MachFxNodes.Place` put each collar at `FrontLocal + axis * U`, `axis` the flow direction: a line through the front point parallel to the flow, which leaves a tilted body.

## Change
- `CraftFlowProfile`: each `Step` (collar) carries `Centre`, the centroid of the craft's own cross-section at that step, across the axis. Each mesh box's centre line (the farthest-apart pair of opposite face centres) is followed to the step's height and the boxes are weighted by their area (`rBox^2`); without any box there, the old overall centre.
- `MachFxNodes.Place`: the collar's origin is the axis position of the step plus `Centre`, pushed `DownwindOffsetFraction` (0.25 `[H]`, of the collar's radius) along the flow: the air bends the cone a little, never off the body. The collar still opens along the flow.
- Harness: `PERIAPSIS_AEROFX_SCENE` takes an optional fifth field, the angle of attack in degrees; `[machfx-place]` lines in the log give each collar's origin, axis and front point in the vessel's frame.

## Check
Harness `pad-idle -site orbit` with `PERIAPSIS_AEROFX_SCENE="5000:340:0:1:<aoa>"` and forced condensation (`PERIAPSIS_MACH_FX_FORCE=1:0:0`), Kerbal X and Aeris 4A at 0, 10 and 20 degrees (the Kerbal X draws no collar at 20: the tilted outline has no step sharp enough; unchanged by this plan). Distance of the collar centre from the body axis (Kerbal X: its stack axis, root Y), old formula against the new: 0 deg 0.00 / 0.00 m, 10 deg 0.67 / 0.05 m. Aeris 4A (its centre line is not straight): at 10 deg the old point was 0.43 m off the slice centre, at 20 deg 0.50 m; the new one sits on it plus the downwind push. Pictures `fx-rk10side.png`, `fx-pl20.png` and the others of the runs.
