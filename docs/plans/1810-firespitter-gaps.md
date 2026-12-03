# Plan 1810: Firespitter's propeller, alternator, brakes and steering (native host)

## Goal

The Firespitter parts run their own DLL behaviour in flight: a propeller spins with its engine, an alternator charges the battery, the brake key
stops a wheeled craft, and a steerable gear turns with the player's steer input.

## Problem

Plan 1801 left four items open on the biplane and the fighter tail gear. Measured on the modded copy (plan 1810 probes, `FirespitterPartsFromDllTests`):

- **Propeller (`FSplanePropellerSpinner`) does not spin.** Its `engineID` is a public string with no initializer, so it is null in our stand-in.
  The mod's `OnStart` tests it against `String.Empty` (false for null), so it builds its engine wrapper by name, finds no module, and the wrapper
  type is NONE. The spinner then takes the windmill branch: `targetRPM` 0, `currentRPM` 0 for the whole run, while the engine's RPM climbs to 200.
  The original's serializer has no null string, so the field reads "" there.
- **Alternator (`FSalternator`) inert.** Not a host fault: the probe's craft had a full battery (50 of 50), so there was no room to charge. With
  the battery drained to 5 of 50, it charges (EC 4.999 to 5.417 in 5 s, the rate rising with the engine's RPM).
- **Steering (`FSpartTurner` on the fighter tail gear).** The mod reads `vessel.ctrlState.wheelSteer`; the host set only `wheelThrottle`, so the gear
  never turned. Measured after the fix: the gear's transform turns to -25 and +25 degrees with full input (steer multiplier 25).
- **Brakes.** Not fixed in this plan (see the task doc): the stop is set by the hull's contact, not the wheels.

## Solution

- A null serialized string field of a DLL module reads as "" before the module loads (`SerializedCopy.EmptyNullStrings`, called in `NativeWorld`
  next to the copy of the prefab's fields). Generic: it follows the serializer's rule for every mod, no mod names.
- The vessel's wheel steer (the stock wheels' command: yaw rate plus wheel steer, clamped) is passed to the stand-in vessel's `ctrlState.wheelSteer`,
  next to the throttle (`ExternalVesselState.WheelSteer`, set in `DemoFreePlaySession.ExternalModules.cs`, applied in `NativeModuleProvider.Step`).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `modhost/Runtime/SerializedCopy.cs` | Modify | `EmptyNullStrings`: a null serialized string becomes "" (the serializer's rule) |
| `modhost/Runtime/NativeWorld.cs` | Modify | Call `EmptyNullStrings` on each module before its `Load` |
| `modhost/Runtime/NativeModuleProvider.cs` | Modify | `vessel.ctrlState.wheelSteer` from the vessel's steer input |
| `sim/World/ExternalModules.cs` | Modify | `ExternalVesselState.WheelSteer` |
| `sim/Presentation/DemoFreePlaySession.ExternalModules.cs` | Modify | Fill `WheelSteer` for the controlled vessel |
| `modhost/Tests/FirespitterPartsFromDllTests.cs` | New | Propeller spin, alternator charge, tail gear steering (install-tier, mod corpus) |
| `docs/plans/1810-firespitter-gaps.md` | New | This plan |
| `docs/plans/1810-firespitter-gaps-task.md` | New | Measurements and open items |

## Implementation Order

1. Serialized-string rule in the module load path.
2. Wheel steer through the external vessel state.
3. Tests and harness numbers.

## Open

- **Brakes.** The brake key reaches the mod's wheels (plan 1801), but the stop from 30 m/s is unchanged. Hypothesis: the hull stays on the
  runway at speed and its friction (1.2) sets the 1.1 g stop, so wheel brakes cannot shorten it. Not confirmed (no per-element contact forces).
  Fix needed: confirm the contact, then make brakes shorten the stop (a taildragger should roll on its wheels, so a hull touch at speed is a bug).
- **Ground steering.** The gear's transform turns with the steer input (this plan), but the sim's contact for a mod wheel keeps its fixed heading,
  so the craft does not turn on the ground. Fix needed: the mod wheel's contact heading follows the steered transform; measure a turn on the runway.
- **Propeller visual spin.** `currentRPM` is proven; a picture or transform-rate check of `PropTurner` is not.

## Verification

- Propeller: the wrapper is FSengine, currentRPM equals the engine's RPM over 600 within 0.02 (after 5 s).
- Alternator: the battery gains more than 0.2 EC in 5 s on a drained battery.
- Tail gear: input +1 and -1 turn the gear transform to -25 and +25 degrees (within 1 degree).
- Quick tier and the Firespitter DLL tests pass; 0 new warnings on `Periapsis.sln` and the Godot project.
