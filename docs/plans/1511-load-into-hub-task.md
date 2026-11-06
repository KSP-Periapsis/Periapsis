# Task 1511: load into the space centre

Implement `1511-load-into-hub.md`: `sim/Presentation/LoadDestination.cs`, `DemoFreePlaySession.IsContractStranded` (ContractTargets partial), the `FlightResume` candidate filter, `Boot.cs` using `LoadDestination.Decide`, harness `pause` and `inbox` updated, `tests/Periapsis.Sim.Tests/LoadDestinationTests.cs`. Verify: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, targeted `LoadDestinationTests|RescueTracking750|ResumeNeverDebris626|FlightResume260`, `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), `-harness pause`.
