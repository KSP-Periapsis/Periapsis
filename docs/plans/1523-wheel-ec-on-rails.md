# 1523: reaction wheels draw no charge in rails warp

**Owner report (2026-11-07):** if SAS was using electric charge when time warp started, the drain continued through the warp at the last rate,
although SAS does nothing on rails.

## Problem and root cause

`DemoFreePlaySession.WheelDemandFraction()` (read by the electrical step, plan 076/370) takes the wheel torque from the flight session, or
from `_railsWheelTorque` when there is none. `_railsWheelTorque` is written by `AdvanceAttitudeOnly`, which runs only for a 1x coast on rails.
A rails-warp step (`TimeWarp.AllowsPhysics` false) never calls it, so the value of the last 1x step stayed and `ApplyElectricalOnRails`
integrated it for every warp step. Measured with the new test on the unfixed build (stock `Aeris 4A`, 100 km, assist on, one second of full
stick, then 100x for 2 s of real time): 0.825 EC per sim second drawn after torquing against 0.0000 for the same craft left idle. Confirmed
as the cause by the numbers; the fix takes the difference to zero.

## Change

- `Step` marks a rails-warp step (`_railsWarpStep`) and zeroes `_railsWheelTorque` there; `WheelDemandFraction` returns 0 on such a step.
  Steady consumers (probe-core idle draw and so on) and producers are untouched: they do not go through the wheel demand.
- Physics warp (2x to 4x) is not a rails step: wheels still work and draw there.

## Tests

`AttitudeEc370Tests`: `Rails_warp_after_torquing_drains_only_the_steady_consumers` (drain after torquing equals the idle craft's within
0.02 EC/s) and `Physics_warp_still_draws_charge_for_the_wheels` (full stick at 2x draws more than 0.3 EC/s).

## Outcome

Targeted tests and the quick tier run on the branch; no harness scenario or screenshot (owner asked for none).
