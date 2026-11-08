# Task 1570: the transfer to the innermost planet

Do not re-delegate. Work in the worktree only. Plan: `1570-inner-planet-transfer.md`.

1. `sim/Vessel/PatchedPropagation.cs`: `StaysClearOfEverySphere`.
2. `sim/Orbit/ForwardOrbitPath.cs`: `TryBuildPatch` traces a closed patch's revolution for the next sphere change, between-samples search, `captured` cleared on a crossing.
3. `sim/Vessel/ManoeuvrePlan.cs`: `SampleSegment` keeps the chain when it meets a sphere (`MeetsAnotherSphere`).
4. `sim/Vessel/InterplanetaryAim.cs` (new), `sim/Vessel/HohmannPlanner.cs`: ejection timing and the aim search; planets' phases at the craft's time.
5. Tests `tests/Periapsis.Sim.Tests/InnerPlanetTransferTests.cs`.
6. Quick tier, the install-backed targeted tests (Hohmann, TransferEncounters384, Plan435, InterplanetaryTransfer, EncounterPatches), `dotnet build godot/Periapsis.Godot.csproj`, no new warnings.
