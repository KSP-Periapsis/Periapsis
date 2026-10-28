# 727 task: control of a wreck, and the crash stub

Done in one pass by the planning agent (small change, one file family); this records what was implemented and how it was checked.

1. `sim/Presentation/DemoFreePlaySession.Power.cs`: `HasLostCommand`, `NoCommandNoControlMessage`; `HasControlAuthority` false for it (before clamp/unlimited propellant); `ApplyControlAuthority` holds throttle 0, zeroes brake and wheel steering, staging refusal message; `ControlLossMessage` first.
2. `sim/Presentation/DemoFreePlaySession.CommNetControl.cs`: `ControlRefusal` returns the message for a wreck.
3. `sim/Presentation/PartActions.cs`: `ExecuteAction` refuses on the controlled wreck.
4. `sim/Presentation/DemoFreePlaySession.Thermal.cs`: `OverheatCommandParts()` seam.
5. Tests: `WreckNoControl727Tests` (3 cases).
6. Harness: `WreckCheck` and its wiring (`Boot.cs`, `Harness.cs`, `HarnessDefaults.cs`).
7. Docs: known-bugs entry deleted; stub `backlog/ground-crash-breakup.md` and its README row.

Acceptance: `dotnet test --filter WreckNoControl727` passes; `-harness wreck` passes on `-site orbit` and `-site runway`; full `dotnet test Periapsis.sln` (Data and Sim lines) and `dotnet build godot/Periapsis.Godot.csproj`.
