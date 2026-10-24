# Plan 586 — The craft left behind on EVA keeps rolling

**Branch:** `586-craft-physics-on-eva`. **Reported (owner, 2026-10-24):** "Pressing EVA stops physics on the craft: I went EVA while driving slowly along the ground."

## Problem

`SwitchControlTo` held every landed outgoing vessel (`LandedBodyFixed` set, velocity dropped) so a rover with its person stepping out stopped dead
where it stood. The bubble's other path for a non-primary (`StepDebrisInBubble`) is a point mass that lands and is held at its first ground touch, so it
would stop at once too. There is no wheel or ground contact for a non-primary craft (and plan 584 owns the wheel-contact code, which this plan does not touch).

## Fix

A landed craft moving over the ground faster than `RollingStopSpeedMetresPerSecond` (0.05) when control leaves it, with the new primary within the pack range, stays
in the bubble and is listed in `_rolling`. `StepRollingCraft` moves it along the surface on its momentum (centre kept at the surface plus the piece's clearance, attitude
following the body's turn and the ground's curvature), and slows it by rolling resistance (0.4 m/s2 [H]) or, with the brake latch set when control left (plan 542's
saved switch), by the brakes (3.0 m/s2 [H]). Below the stop speed (or past the pack range) it is held on the surface (`HoldRollingCraft`). Control returning to it
(boarding) takes it out of `_rolling`. Indices are remapped with the other per-index state. Slopes and wheel physics are not modelled: it is a ground-following slide with friction. (Plan 607: a wheeled craft gets its full wheel physics within 200 m of the person; this slide remains beyond that and for craft without wheels.)

## Outcome

`EvaRollingCraft586Tests`: a pod at 3 m/s goes EVA and still moves 2.4 to 2.8 m/s a second later, has travelled more than 2 m, and is held after about 7.5 s
(unbraked); with the brake on it is still above 2.5 m/s one step after going EVA and is held within a second; a craft at rest is held as before. Test seam
`SetPrimaryPhysicsOnGround`. Not run in the Godot harness. Deceleration figures are our own [H].
