# 1300 task — Switch to vessel in the map menu

1. `godot/Scripts/Map/MapView.Target.cs`: add the entry for vessel picks via `SwitchRefusal` / `SwitchControlTo`.
2. `godot/Scripts/Harness/Map/MapCheck.Targeting.cs`: assert the entry and its enabled state.
3. Build `godot/Periapsis.Godot.csproj`, run the quick tier. Done when both are clean.
