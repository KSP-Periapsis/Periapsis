# 440-leg-damping-break.md - Landing legs absorb a landing; the break check reads the load after the suspension; a broken leg stays visible

**Status:** IMPLEMENTED (2026-10-20), branch `435-leg-damping` (renumbered 440 at merge: 435 and 439 were taken). Shared `sim/` and `data/` plus the Godot head (Unity frozen). Follows plans 430 (part breakage), 105 (landing legs), 341 (suspension) and 433.

## Owner report

On a second Mun landing three landing legs broke on what felt like a normal landing.

## Findings

1. **Legs already have a spring and damper** (`ContactElement.FromSpec`: spring from `springRatio`, rated load and travel; damper from `damperRatio`). The break check (`ApplyWheelLoad`) reads `ContactElementState.LoadNewtons`, the force after the suspension, so there was no hard contact. The cause was the damper: the LT-1's `damperRatio` is 2.2, 2.2 times the critical damping, and a linear damper puts `c * v` on the leg in the first instant of contact. Measured on the LT-1 (travel 0.75 m, 20 t, ratio 30, impact 150): a 2 m/s touchdown would carry **184 kN** in the first instant, over the 150 kN limit, and the plan 430 impact rule (a load over the limit in the first second of contact) broke the leg.
2. **Unit of `impactTolerance`.** The install's leg values are LT-5 40 (rated load 3 t), LT-1 150 (20 t), LT-2 600 (40 t): they scale with the rated load, so they are loads and not speeds (a speed reading would be 40 to 600 m/s, never reached). They stay kilonewtons `[H]`. What changes is the load the rule sees.
3. **Broken look.** Only the four rover wheels name `damagedTransformName` (`undamagedTransformName` beside it); no leg or gear does.

## Solution

- **Damper cap** (`GroundContactDynamics`, `ContactElement.LegDamperForceFraction = 0.3`, `[H]`, owner design choice): a leg's damper force is at most 30 % of its rated load, as a relief valve would. Slow closing (resting, rocking) is far under the cap and keeps the full damper. The spring is unchanged. Measured, LT-1 legs, Mun gravity, 4 t lander on four legs: peak per-leg load 68 kN at 2 m/s, 101 kN at 4, 129 kN at 6 (the limit is 150: they survive); 8 t lander: 80, 128 and 187 kN (breaks at 6 m/s); 4 t at 10 m/s: 217 kN (breaks). No leg bottoms out at 6 m/s.
- **Data:** `WheelSpec.UndamagedTransformName`.
- **Godot head:** a broken leg or wheel is no longer hidden: the mount stays. `PartPoseNodes.ApplyBroken` shows the damaged transform in place of the undamaged one when the config names one; otherwise the strut stays, bent 30 degrees about its local X (`[H]`, owner design choice) and not compressed, and the wheel node is hidden. Repair restores both. A broken solar panel is still hidden (it is retracted and has no mount to show).

## Verification

`tests/Periapsis.Sim.Tests/LegLanding440Tests.cs`: the touchdown table above (below the limit survives, above breaks), the damper cap (instant spike 184 kN against a measured 68 kN peak), peak load rising with speed and no bottoming out, and the impact tolerance scaling with the rated load. Regression: ground contact, suspension, breakage and landing classes, then the full suite. The Godot broken look was built, not seen in a harness run (owner to look at a broken leg and check the bend reads well).

## Not built (owner items)

Whether the 0.3 share and the 30 degree bend suit; a progressive (non-linear) strut; a damaged transform for legs would need an authored mesh the install does not have.
