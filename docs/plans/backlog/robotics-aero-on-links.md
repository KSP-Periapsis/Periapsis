# robotics-aero-on-links.md - Wings, engines and drag on a moving link

**Status:** STUB, part done. Plan 449 (robotics step 5) left it: a joint's load is the vessel's whole specific force acting through the link's mass. Plan 458 (robotics step 6) did the first item below for a rotor's blades: `LinkMotion` (`sim/Aero/RotorAero.cs`) is the per-link extra velocity in the lifting-surface flow rule (`VesselAeroSampler.SampleLiftingSurface`, an optional argument). Plan 463 did the same for the parts of a hinge or a piston: `VesselDragOcclusion.PartLinks` (part instance id to the link's motion, the links a part hangs on added through `LinkMotion.Outer`) is built per physics step by `DemoFreePlaySession.BuildPartLinks` from every joint with a rate (the articulated dynamics of plan 447 set `ServoState.Rate`), and the sampler adds the link's velocity at the part's point to the flow of its lifting surface and of its drag cube. What is left is below.

## Goal

A moving link's parts meet the air at `v + w x r` plus their own link velocity (`q'` times the axis lever for a hinge, `q'` along the axis for a piston) at their force points (done for wings and drag cubes), and the engines, wings and drag cubes on the link load their own joint at their own points: a swung wing makes lift on the arm, a thruster on a link pushes the link.

## What exists

- `VesselAeroSampler` takes the vessel's velocity relative to the air and one body angular velocity (`LocalFlow(velocity, angularVelocityBody, lever)`) at five call sites (cube flow, wind, body lift, lifting surfaces, control surfaces); plans 168 and 355 guard the lift model with stock-craft regressions. Plans 458 and 463 added the link velocity to the lifting-surface call and to the cube flow (bit for bit the same with no `PartLinks`).
- `ServoState.Rate` and `LinkMass` give every link's velocity and mass point; `ServoRig` says which parts a joint carries.
- A hinge or piston link moves only while the articulated joint dynamics run (`ArticulatedServos`, physics steps): the kinematic servos of step 4 set no rate, so they add no link velocity (the speed they move at is a command, not a state the aero reads).

## Missing

- The link velocity in the body lift, the wind term of a canopy and the control-surface authority measurement (`ControlSurfaces.FullDeflectionResponse` samples a part with no link).
- The link velocity of a rotor that itself hangs on a moving hinge or piston: a rotor's blades take the rotor's spin only (`RotorBladeAero.BladeAt`), not the carrier's.
- Per-part forces handed back so a joint can sum the load of what it carries (the sampler returns totals today).
- Thrust per engine on a link (`ThrusterGroup` is per vessel).
