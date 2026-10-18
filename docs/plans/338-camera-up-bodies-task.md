# 338 task

Files: `godot/Scripts/Boot.cs`, `godot/Scripts/Hub/DeployDebugCheck.Flight.cs`, `sim/Presentation/DemoFreePlaySession.cs`, `tests/Periapsis.Sim.Tests/{BodyReadouts338Tests,WheelSpeed333Tests}.cs`.

Run: `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`, harness `-harness deploy-debug` with temp `-saves`, `-content-settings` and `PERIAPSIS_GAME_SETTINGS`; read `cameraUp` in `harness-deploy-debug.json`.
