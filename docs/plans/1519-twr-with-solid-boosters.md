# Plan 1519: TWR readout counts solid boosters

**Status:** done. **Branch:** 1519-twr-with-solid-boosters.

## Problem
Owner report 2026-11-07: in flight, shutting down the main liquid engine made the TWR readout show 0.00 while two large solid boosters were still firing.

## Diagnosis
`DemoFreePlaySession.BuildFlightHudSnapshot` computed TWR as the rated thrust of the activated engines times the vessel throttle (`ThrustAtRadiusNewtons * throttle`), over weight. A throttle-locked engine (a solid booster, plan 411) ignores the throttle, so with the throttle at 0 (or the throttle-controlled engines shut down) the product was 0 while the physics still applied the boosters' thrust. At partial throttle it undercounted by the boosters' unscaled share. Only the flight HUD readout (`FlightHudSnapshot.ThrustToWeightRatio`, shown by `FlightReadouts` and `HudText.TwrLine`) reads this number; the editor stage table is a design-time figure at full thrust and was not wrong.

## Change
The readout takes the larger of the throttle-scaled rated thrust and `AppliedThrustNewtons` (the thrust the last physics step really applied, from the integrated acceleration), so every burning engine counts, solids included. Where the rated figure is higher (an engine spooling up, no step yet) it still shows, as before. A jet keeps its own rule (plan 368: applied thrust only).

## Tests
`TwrWithSolidBoosters1519Tests.Throttle_zero_with_a_solid_burning_reads_the_solid_thrust_over_weight`: a pod with a liquid engine and a solid booster on its own case, both lit; the liquid engine is shut down, throttle 0; the booster applies about 200 kN and the readout is above 0 and equals applied thrust / (mass x g). The test reads TWR 0 with the change removed.
