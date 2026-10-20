# robotics-aero-on-links.md - Wings, engines and drag on a moving link

**Status:** STUB, part done. Plan 449 (robotics step 5) left it: a joint's load is the vessel's whole specific force acting through the link's mass. Plan 458 (robotics step 6) did the first item below for a rotor's blades: `LinkMotion` (`sim/Aero/RotorAero.cs`) is the per-link extra velocity in the lifting-surface flow rule (`VesselAeroSampler.SampleLiftingSurface`, an optional argument), and a hovering vessel's air works (the airflow gates take a vessel with a rotor). What is left is the same term for a hinge's or piston's link (its parts' speed `q'` times the lever), for the cube drag and body lift paths, and everything on the joint's load side.

## Goal

A moving link's parts meet the air at `v + w x r` plus their own link velocity (`q'` times the axis lever for a hinge, `q'` along the axis for a piston) at their force points, and the engines, wings and drag cubes on the link load their own joint at their own points: a swung wing makes lift on the arm, a thruster on a link pushes the link.

## What exists

- `VesselAeroSampler` takes the vessel's velocity relative to the air and one body angular velocity (`LocalFlow(velocity, angularVelocityBody, lever)`) at five call sites (cube flow, wind, body lift, lifting surfaces, control surfaces); plans 168 and 355 guard the lift model with stock-craft regressions. Plan 458 added `LinkMotion` to `SampleLiftingSurface` only (the rotor blades; the other four sites are untouched).
- `ServoState.Rate` and `LinkMass` give every link's velocity and mass point; `ServoRig` says which parts a joint carries.

## Missing

- A per-part extra velocity for a hinge's and a piston's link (a map from part to the velocity the links add, zero for a part on the base) threaded through the sampler and `PoweredPhysics`, with the stock-craft invariant (no servo: bit-identical) and the plan 391 and 401 budgets (a lookup per part only when a joint moves). A rotor's blades have theirs (plan 458, `VesselDragOcclusion.Rotors`).
- Per-part forces handed back so a joint can sum the load of what it carries (the sampler returns totals today).
- Thrust per engine on a link (`ThrusterGroup` is per vessel).
