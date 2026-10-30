# Task 773: antenna transmit all

1. `sim/Presentation/DemoFreePlaySession.ScienceTransmit.cs`: antenna-pinned `BestAntenna`/`TransmitRefusal`/`StartTransmission`, the queue, `TransmitAll`, `TransmitAllRefusal`.
2. `sim/Presentation/DemoFreePlaySession.ScienceRun.cs`: `ActionScienceTransmitAll`, its part action and its execution.
3. `tests/Periapsis.Sim.Tests/ScienceTransmitAllTests.cs`; `godot/Scripts/ScienceCheck.TransmitAll.cs` (the `transmitall` script).
4. `docs/33` section 10 note, `docs/00-project-plan.md` item 156, delete the known-bugs entry.
5. Quick tier tests, build godot with 0 warnings.
