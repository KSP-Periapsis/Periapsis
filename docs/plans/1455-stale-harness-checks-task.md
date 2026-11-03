# Task 1455: stale harness checks

1. Run `science` (all scripts, 1280x720 and 1600x900) and `editor-gizmo` (1600x900) on `origin/main`.
2. Per failing check, decide stale or real; fix the check or the code; record the evidence in plan 1455.
3. `godot/Scripts/Harness/Editor/EditorCheck.cs` and `EditorCheck.Gizmo.cs` only; no sim change.
4. Quick tier, `dotnet build godot/Periapsis.Godot.csproj` at 0 warnings, `editor-gizmo` passing.
