# Task 730: move the mod API to net8.0

1. Set `TargetFramework` to net8.0 in `api/Periapsis.Api.csproj`.
2. Confirm no other project file contains `netstandard2.1` (grep `*.csproj`, `*.props`, `*.targets`).
3. Fix `AGENTS.md`'s pre-push build line.
4. Acceptance: `dotnet build Periapsis.sln`, `dotnet build godot/Periapsis.Godot.csproj`, `dotnet test Periapsis.sln` (two
   `Passed!` lines, `PERIAPSIS_KSP_INSTALL` set).
