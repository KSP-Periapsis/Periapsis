# Task 1576: the craft lit when the star is its dominant body

Do not re-delegate. Work in the worktree only. Plan: `1576-lit-in-star-orbit.md`.

1. `sim/Presentation/AtmosphereRules.cs`: `SunLightLevel`.
2. `godot/Scripts/AtmosphereNodes.cs`: use it for `SunLevel`; `LastSunLevel` for the harness.
3. `godot/Scripts/Harness/Harness.cs`: the `sunLight` report block.
4. Tests in `AtmosphereRules283Tests`; quick tier, `dotnet build godot/Periapsis.Godot.csproj` (no new warnings), `-harness pad-idle -site orbit -orbit-body 1 -orbit-alt 4000000000`.
