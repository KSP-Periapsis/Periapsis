# Task 1510: nested mirror

Done: `sim/Craft/EditorSymmetryCopies.cs` (`CarryToSibling`, `OppositeAboutPair`), `tests/Periapsis.Sim.Tests/NestedMirror1510Tests.cs`, harness `-reflection nested|nestedshot` in `EditorCheck.Reflection.cs`.
Verify: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), `-harness editor-fixes -reflection nested`.
