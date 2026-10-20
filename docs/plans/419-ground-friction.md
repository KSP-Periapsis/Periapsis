# 419 - Ground friction for parts on slopes

## Cause
A part with no wheel or leg rests on the ground through hull points (plan 105). Their friction limit was `HullFrictionCoefficient = 0.5` ([H], one value for static and kinetic), so a hull held only up to atan(0.5) = 27 degrees; the owner saw a Mk1 pod keep sliding until the slope eased to about 30 degrees. The install has no part-ground friction data: `Physics.cfg` holds only the EVA kerbal materials (1.1) and the part cfgs only wheel/leg keys (`frictionPeak`, `frictionAdherent`, which plan 341 uses and this plan leaves alone). The values below are owner observations, labelled [H].

A second contributor: `ParachuteState.ShouldCut` collapsed a landed canopy only below `autoCutSpeed` (0.5 m/s), so a pod sliding at 2.6 m/s kept an open canopy that kept dragging it.

## Change
- `GroundContactDynamics`: static hull mu 1.2, kinetic hull mu 1.05, blended on the contact's tangential speed (static at or under 0.02 m/s, kinetic from 0.1 m/s). Holds to about 50 degrees; a slide brakes at about 1 g. Wheels (`WheelFrictionCoefficient`, plan 341 drive grip) and legs (`LegFrictionCoefficient`) are untouched.
- `ParachuteState`: a landed canopy collapses below 2 m/s (`LandedCutSpeedMetresPerSecond`, as the splashed rule of plan 411).

## Measurements (1000 kg box 1.2 x 0.8 x 1.2 m, plane slope, speed after 10 s)
| Case | Before (mu 0.5) | After |
|---|---|---|
| rest, 20 deg | 0 | 0 |
| rest, 35 deg | 16.1 m/s (slid 81 m) | 0 (drift 7 mm) |
| rest, 45 deg | 34.7 m/s (slid 174 m) | 0 (drift 23 mm) |
| sliding 3 m/s, 20 deg | stops after 3.6 m | stops after 0.7 m |
| sliding 2.6 m/s, 45 deg | 37 m/s | stops, 9.7 m |

Tests: `GroundFriction419Tests`, `ParachuteStateTests` (landed 2 m/s), plus the plan 105/341/068 wheel and leg classes.
