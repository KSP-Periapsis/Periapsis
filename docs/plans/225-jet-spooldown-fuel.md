# 225-jet-spooldown-fuel.md — A spooling-down engine coasts without burning propellant

**Status:** DONE (2026-10-14). Propellant flow follows min(spooled output, target); a cut throttle stops fuel at once while thrust still fades. Non-spooling groups beside a spooling one follow the vessel throttle.
**Branch:** `225-jet-spooldown-fuel`
**Fixes:** owner report 2026-10-14 "jet engines use fuel on spool-down even if throttle is cut".

## Goal

Cutting the throttle on a jet stops its propellant use at once; the thrust still fades over the spool-down, as the
rotor coasts. Spool-up is unchanged. Engines without spool keys on the same craft follow the throttle exactly.

## Problem

Measured live (2026-10-14, `Aeris 4A` at 8 km / 250 m/s, `SpoolReport(12, 1, 0)` extended to log propellant used per
0.5 s): after the cut, output decays 0.82 → 0.008 over 12 s and propellant use tracks thrust exactly (0.42 units in
the first 0.5 s, 0.004 in the last). One spool-down burns ~2.2 units, about 2.6 s of full-throttle flow, and the
exponential tail never reaches zero.

Cause: plan 092 stamps each spooling group's `EffectiveThrottle` (`sim/Presentation/DemoFreePlaySession.cs`, spool
stamping) and `PoweredPhysics` (`StepWithThrusterGroups`, `GroupThrottle`) uses it for **both** thrust and mass flow.
`docs/09` §"Engine modes and spool": *"The output fraction replaces the throttle for that engine's thrust and flow"*.

Second, latent: when any group spools, the session passes the physics a `gateThrottle` = max(vessel throttle, every
group's effective throttle). A group with **no** spool keys keeps a null `EffectiveThrottle`, which `GroupThrottle`
reads as that gate, so a rocket sharing a craft with a spooling jet keeps burning at the jet's spooled level after the cut.

## Solution

Owner's model (design choice, `[H]` like the rest of the spool rules): the spool lag is rotor inertia; the fuel control
follows the command. So per engine, **fuel fraction = min(spooled output, target)**: on spool-up the engine burns at
its output (as now), on spool-down at its target (0 after a cut).

1. `ActiveEngines.ThrusterGroup` gains a nullable `FuelThrottle` beside `EffectiveThrottle`, same weighting
   (thrust-weighted mean of each engine's `min(output, target) / limit`). Null means "same as the thrust throttle".
2. The session's spool stamping fills it; the step-EC stamping (`WithStepEcCost`) uses it for the EC cost, and carries
   it through when re-stamping a group.
3. `PoweredPhysics`: mass flow (burn-time limit, drain) uses the fuel throttle; thrust keeps `GroupThrottle`. A group
   whose fuel flow is zero but thrust positive is a coasting engine: it applies thrust and drains nothing.
4. Latent fix: when any group spools, groups without spool keys are stamped with `EffectiveThrottle` = the vessel
   throttle (clamped), so the gate never leaks into them.
5. `docs/09` §"Engine modes and spool": replace the "thrust and flow" sentence with the new rule and label it `[H]`
   (owner's design choice 2026-10-14). Note that an engine starved of propellant also coasts down rather than stopping.

## File Changes Summary

| File | Change |
|---|---|
| `sim/Craft/ActiveEngines.cs` | `FuelThrottle` on `ThrusterGroup` |
| `sim/Presentation/DemoFreePlaySession.cs` | Stamp `FuelThrottle`; EC cost from it; stamp non-spool groups with the vessel throttle |
| `sim/Physics/PoweredPhysics.cs` | Mass flow from the fuel throttle |
| `tests/Periapsis.Sim.Tests/EngineSpool092Tests.cs` (or a new `JetSpoolFuel225Tests.cs`) | Tests below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | `SpoolReport` logs propellant used and can hold brakes (already written) |
| `docs/09-simulation-core.md`, `docs/TESTING.md` | Rule text; `SpoolReport` signature |

## Implementation Order

1. Milestone 1 (own commit): harness `SpoolReport` extension + TESTING line.
2. Milestone 2 (own commit): sim change, tests, docs/09.

## Verification

| Case | Expected |
|---|---|
| Unit: spooling group, throttle cut | thrust > 0 on the next steps, propellant mass unchanged |
| Unit: spool-up | propellant use follows the output, as before (unchanged numbers) |
| Unit: rocket group + spooling jet group, throttle cut | rocket thrust and flow 0 on the first step after the cut |
| Live `SpoolReport(12, 1, 0)` at 8 km / 250 m/s | thrust decays as before; propellant used 0.0000 every sample |
| `dotnet test Periapsis.sln` | green |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Free thrust during spool-down (≈ 2.6 s of full-throttle impulse per cut) | Low | Owner's chosen model |
| Reference game may bill fuel on output | Medium | `[H]`; an observation of fuel during a shipped-game cut would settle it |

## Outcome

Implemented by Sonnet, reviewed. `dotnet test Periapsis.sln`: Data 811, Sim 2,318 (3 new in `JetSpoolFuel225Tests`).
Live (`Aeris 4A`, 8 km / 250 m/s): `SpoolReport(6, 1, 0)` thrust 181 → 15.7 kN as before, propellant used 0.0000 in every
0.5 s sample (was 0.42 → 0.04); `SpoolReport(2, 0, 1)` spool-up still burns (0.021 → 0.124 per 0.5 s). The mixed
rocket-plus-jet case is covered by the unit test only; it was not run against the pre-change code.
