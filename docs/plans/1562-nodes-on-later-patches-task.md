# Task 1562: nodes on later patches

Do not re-delegate. Work in the worktree only. Plan: `1562-nodes-on-later-patches.md`.

1. `sim/Vessel/PatchedPropagation.cs`: the walk over sphere changes (sphere trace, bisection, re-elementising with the ephemerides' places).
2. `sim/Vessel/RailsPropagator.cs` (`ApplyManoeuvreCore`), `sim/Vessel/ManoeuvrePlan.cs` (`BasisAtBurn`, bases with body places), `sim/Orbit/ForwardOrbitPath.cs` (two helpers internal).
3. `sim/Presentation/OrbitLines.cs`: pick paths record body and later-patch flag; a node on a later patch is anchored on the patch; `DemoFreePlaySession.cs` (`TryAddManoeuvreNodeAtUt`), `DemoFreePlaySession.Alarms.cs` (`PredictedApsisUt`).
4. Tests `tests/Periapsis.Sim.Tests/NodesOnLaterPatchesTests.cs`; `Plan435Tests` updated.
5. Quick tier plus the targeted tests; `dotnet build godot/Periapsis.Godot.csproj`; no new warnings; the `manoeuvre` and `map` harness scenarios.
