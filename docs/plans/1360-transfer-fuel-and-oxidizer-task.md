# 1360 task

1. `sim/Resources/ResourceTransfer.cs`: `Combined`, `CombinedShares`, `CombinedLimit`, combined branches in `Held`, `MovableResources`, `Move`, `Step`.
2. `sim/Presentation/DemoFreePlaySession.Transfer.cs`: refusal, partners filter, conflict between combined and single transfers.
3. `godot/Scripts/Ui/ResourceTransferWindow.cs`: label the choice "LF + Ox".
4. Tests in `tests/Periapsis.Sim.Tests/ResourceTransfer758Tests.cs`: ratio (0.9 : 1.1), source-limited stop, target-limited stop, no overshoot, locked tank.
5. Quick tier, targeted tests, no new warnings, godot build.
