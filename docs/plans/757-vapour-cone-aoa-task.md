# 757 task: vapour cone at an angle of attack

1. `godot/Scripts/CraftFlowProfile.cs`: `Step.Centre`, per-step slice centroid. `godot/Scripts/MachFxNodes.cs`: `Place` uses it, `DownwindOffsetFraction`, `LogPlacement`. `godot/Scripts/AeroFxScene.cs`: optional angle-of-attack field.
2. `godot/README.md` (scene variable), `docs/00-project-plan.md` item 139, delete the known-bugs entry.
3. Acceptance: `dotnet build godot/Periapsis.Godot.csproj` 0 warnings; harness pictures at 0, 10, 20 degrees for a rocket and a plane; `dotnet test Periapsis.sln` two `Passed!` lines.
