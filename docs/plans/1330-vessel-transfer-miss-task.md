# 1330 task

1. `sim/Orbit/TransferAim.cs`: iterate the aimed radius to the target's real radius at arrival.
2. `tests/Periapsis.Sim.Tests/VesselTransferMiss1330Tests.cs`: owner orbits at several phasings, eccentric target.
3. Relax two tests that asserted the circular Dv. Run quick tier, `TransferEncounters384Tests`, godot build.
