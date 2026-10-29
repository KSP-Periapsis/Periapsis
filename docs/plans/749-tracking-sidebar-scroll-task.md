# 749 task: tracking sidebar with many crew

1. `godot/Scripts/Tracking/TrackingStationView.cs`: wrap the `Crew` info line (stacked caption + wrapping label at the panel's inner width); call `Place` when its text changes.
2. `godot/Scripts/Tracking/TrackingCheck.cs`: step M2 (18 crew on "Sat 00", select, `CheckInfoFit`, picture `tracking-crew18`).
3. Acceptance: `dotnet build godot/Periapsis.Godot.csproj`, `-harness tracking` at the three sizes (infoFit checks pass), `dotnet test Periapsis.sln` two `Passed!` lines.
