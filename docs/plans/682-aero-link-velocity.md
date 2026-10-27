# 682 - The link's velocity in the rest of the aero flow rule

**Status:** done. Owner decision 2026-10-27 (option b): the velocity items of the stub `robotics-aero-on-links` only; joint load and per-engine thrust per link stay in the backlog ("in gaming we sometimes cheat a little for performance; it must be fun and not too real").

## Problem

Plans 458 and 463 added a moving link's velocity (`LinkMotion`, `VesselDragOcclusion.PartLinks`) to the lifting-surface flow and the drag-cube flow. Four places still met the air as if the part were fixed to the vessel.

## Change

- **Body lift** (`VesselAeroSampler.SampleBodyLift`, new optional `link`): the flow at the cube centre adds `link.VelocityAt(lever)`; the Mach number follows the local speed as before.
- **Canopy wind term** (flow-aligned parts in `SampleCore`): the wind at the part adds its link's velocity at the part's position.
- **Rotor carrier** (`RotorBladeAero`): a rotor that hangs on a moving hinge or piston gives each of its blades the carrier's velocity through `LinkMotion.Outer` (the spin link first, the carrier's added at the same point), cheap and consistent with plan 463's composition. A stopped rotor on a moving carrier takes the carrier alone. Also in `SteeringAuthority`.
- **Control-surface authority** (`ControlSurfaces.FullDeflectionResponse` and `Measure`, new optional `partLinks`; `FlightSession` passes `dragOcclusion.PartLinks`): a surface on a moving link is measured in its link's air, as the physics applies it.

No `PartLinks` (no rate, no robotics): every path is bit for bit what it was. Cost: one dictionary lookup per body-lift part and per authority surface, only when `PartLinks` exists; the same kind of lookup the cube path already makes. No cache keyed by a part list or pose is added (plans 474/476 rules untouched).

## Tests

`AeroLinkVelocity682Tests`: a rotor (stopped and spinning) on a sliding carrier equals the same rotor in the air of vessel plus slide; a carrier that does not move changes nothing; a control surface on a sliding link equals the surface at the summed velocity.

## Not done (stays in the stub)

Per-part forces handed back so a joint sums the load of what it carries, and thrust per engine on a link.
