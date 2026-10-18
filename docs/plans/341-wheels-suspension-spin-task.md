# 341 task

Files: `sim/Physics/{WheelSuspension,GroundContactDynamics}.cs`, `sim/Presentation/DemoFreePlaySession.cs`, `data/Scene/StockBodyConfigGenerator.cs`, `godot/Scripts/{TerrainNodes,RoverTerrainCheck,Boot,Harness}.cs`.

Tests added: `RoverSuspension341Tests` (install-backed rover contacts and spin; spring sag and traction-limit units), `MoonSurface341Tests` (collision against sampler on the moon; mesh against sampler per level), `BodyRotation341Tests` (spinning moon: landed carry, warp, drawn angle, sourced period table), `BoardingJump341Tests` (install-backed).

Run: `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`, harness `-harness rover-terrain` with `-craft "<install>/Ships/SPH/Prospector Rover.craft"`, `-rt-body moon|home`, `-rt-lat`, `-rt-lon`; `-rt-board 1 -site runway` for the boarding read; temp `-saves`, `-content-settings`, `-game-settings`.
