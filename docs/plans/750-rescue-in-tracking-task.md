# 750 task: stranded rescue vessel in the tracking station

1. `tests/Periapsis.Sim.Tests/RescueTracking750Tests.cs`: accepted rescue -> row in All and Crew (outside person), craft row for a cabin, switchable, kept through save and resume.
2. `godot/Scripts/Boot/MissionControlCheck.Rescue644.cs`: in the accepted-rescue station step check the vessel list row, the Crew count, select it, Fly offered; picture `rescue-tracking-station.png`.
3. Acceptance: `dotnet build godot/Periapsis.Godot.csproj` with 0 warnings, `-harness mission-control` passes, `dotnet test Periapsis.sln` two `Passed!` lines.
