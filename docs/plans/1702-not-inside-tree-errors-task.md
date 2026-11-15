# Plan 1702 task: engine errors "!is_inside_tree()" from the launch clamp probe

Companion to `1702-not-inside-tree-errors.md`.

## Files

- `godot/Scripts/LaunchClampNodes.cs`: `InTrussSpace(node)` (new), used by `MeasureMeshLength` and `MeasureSectionPitch` in place of `truss.GlobalTransform.AffineInverse() * mesh.GlobalTransform`.
- `godot/Scripts/LogRing.cs`: `EngineErrorTotal`, `EngineErrorSummary()`; `_LogError` counts engine errors (not warnings) by condition, function and place.
- `godot/Scripts/Harness/HarnessJson.cs`: `AddRawKeys` writes `engineErrors` when any were logged.
- `godot/Scripts/Harness/Flight/PhysicsRateCheck.cs`: `Finish` fails the run on any engine error.
- `godot/README.md`: the physics-rate paragraph names the check.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`.
- Harness: `physics-rate` (launch, Kerbal X, orbit), `pad-idle`, `launch`, `map -site orbit`. Outputs under `C:/tmp/p1702-run/`.
- Negative control: old `LaunchClampNodes.cs` + the check = FAILED (4 engine errors), exit 1.
