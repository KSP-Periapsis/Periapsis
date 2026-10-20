# parts-breaking.md - What separates when a joint is overloaded

**Status:** STUB. Plan 449 (robotics step 5) delivers the load and the event; nothing decides what comes apart.

## Goal

A joint (a servo today; a plain part-to-part joint, a decoupler, a strut later) that carries more than its limit breaks: the part or the subtree below it separates from the vessel, as a person flying it would expect after a hard landing, a hard turn under thrust or a swung load.

## What exists

- `JointLoadEvent(partId, force, torque, ratio)` per step above 70 % of a servo joint's limit (`DemoFreePlaySession.LastJointLoadEvents`), `ServoState.Overloaded` (the latch) and `JointOverloadCount`. The limit is the part's `breakingForce` and `breakingTorque` (200 on all 21 servo, rotor and rotor-engine parts) times `jointBreakForceFactor` and `jointBreakTorqueFactor` (50 in `Physics.cfg`); the unit (kN, kN m) and the factor for a locked servo are `[H]` (`docs/39` 5b).
- `BreakPart` (plan 433) breaks legs, wheels, panels, antennas and radiators with a message; `World.DecouplerSplit` / `SplitAtParts` separate a subtree into a new vessel.
- With no breaking an overloaded servo holds where it is and says so once.

## Missing

- The rule: break at ratio over 1, or over some multiple, or after a time over it; rigid part-to-part joints (`rigidJointBreakForceFactor`, `rigidJointBreakTorqueFactor`: 1 and 1 in `Physics.cfg`) need the same load computation for every attach link, which the vessel does not have (one rigid body: the load on a plain joint is the sum of the specific force times the mass below it, the same form as `LinkMass`).
- What the broken part does: a split through `SplitAtParts` with the servo's state, the debris physics.
- An owner observation of the first load that breaks a joint (roadmap section 7, item 6).
