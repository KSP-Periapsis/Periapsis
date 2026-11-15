# Plan 1696 task: high physics rate while thrusting, readouts between ticks

Companion to `1696-high-rate-while-thrusting-smooth-readouts.md`.

## Files

- `sim/Presentation/PhysicsRate.cs`: `PhysicsRateReason.Thrust`, `PhysicsRateInputs.ThrustActive` (last parameter, default false).
- `sim/Presentation/DemoFreePlaySession.PhysicsRate.cs`: `ThrustActive: IsThrusting` in `ReadPhysicsRateInputs`.
- `sim/Presentation/FlightHudBlend.cs` (new): `Blend`, `SameReadout`.
- `sim/Presentation/DemoFreePlaySession.PhysicsClock.cs`: `_hudBefore`, captured in `StepFrame` beside the pose; `BuildFlightHudSnapshotBlended`, `RenderUniversalTime`; cleared in `InvalidatePoseBlend`, `SetPhysicsRates`, `ResetPhysicsClock` and rails frames.
- `sim/Presentation/DemoFreePlaySession.cs`: `Step` clears `_hudBefore` when called by hand.
- `godot/Scripts/Boot.cs`: `UpdateHud` builds the blended snapshot and passes `RenderUniversalTime` to `Hud.Refresh`.
- `tests/Periapsis.Sim.Tests/FlightHudBlendTests.cs` (new), `DynamicPhysicsRateTests.cs` (thrust reason, steady burn), `DynamicPhysicsRateFlightTests.cs` (two tests updated: a burn holds the high rate).
- `godot/README.md`: the physics-rate paragraph lists the thrust reason.

## Checks to repeat after a change

- `dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~DynamicPhysicsRate|FullyQualifiedName~FlightHudBlend|FullyQualifiedName~PoseBlend|FullyQualifiedName~FixedTickFlight"`.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental` (0 warnings).
- `-harness physics-rate -rate-script launch -site orbit -craft "<install>/Ships/VAB/Kerbal X.craft" -rate-seconds 12`: `rate changes 0`.
- `-harness tick-smooth -craft "<install>/Ships/VAB/Kerbal 1.craft" -site orbit`: passes at 30, 60 and uncapped.
