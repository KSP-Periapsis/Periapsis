# 656 - Booster plume ignores the lock, Alt reads as throttle

**Fixes:** known-bugs entries "Solid boosters can still be throttled" and "Alt lowers the throttle" (both deleted).

## Problem

1. A lit solid booster (`throttleLocked = True`) must burn at full thrust whatever the throttle. The sim force, fuel flow and
   sound already did (plan 411). Measured before the change on a pod, booster, tank and liquid engine stack (both lit):
   applied force 369,778 N at throttle 1, 287,134 N at 0.5, 202,501 N at 0; the booster's output fraction is 1.000 at all
   three, so the force that remains at 0 is the booster's. The path that still applied the throttle was the **plume**:
   `VesselNodes` passed the vessel throttle to every nozzle, so a booster's flame shrank with the throttle.
2. Alt lowered the throttle. The bindings are Shift (up) and Ctrl (down); a keyboard's AltGr (the right Alt of many layouts)
   also reads as Ctrl, which is throttle down. Owner decision: Alt is not a throttle key and stays the physics-warp modifier.

## Change

- `godot/Scripts/VesselNodes.cs`: the plume's throttle is `SoundRules.EnginePower(firing, style == Solid, throttle)`, the rule
  the sound already used.
- `sim/Presentation/FlightInputRules.cs`: the throttle ramp keys do nothing while the physics-warp modifier (Alt) is down.

## Tests

`SrbThrottle656Tests` (force and output at throttle 1, 0.5, 0), `AltNotThrottle656Tests` (Alt with Ctrl or Shift leaves the
throttle, Alt + warp keys walk the physics rates, the solid power rule).
