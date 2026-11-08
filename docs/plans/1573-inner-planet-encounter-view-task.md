# Task 1573: the encounter after a transfer to the innermost planet

Do not re-delegate. Work in the worktree only. Plan: `1573-inner-planet-encounter-view.md`.

1. `sim/Vessel/InterplanetaryAim.cs`, `sim/Vessel/HohmannPlanner.cs`: windows by out-of-plane, the option passed through.
2. `sim/Orbit/ForwardOrbitPath.cs`: open patch to the radius cap, closed patch for a revolution, `PatchLimit`, `patchLimit` parameter.
3. `sim/Presentation/DemoFreePlaySession.cs`: node time against the clock.
4. `godot/Scripts/Settings/SettingsService.cs`, `godot/Scripts/Ui/SettingsGeneralPage.cs`, `data/Strings/*.cfg`: the conic patch limit.
5. `godot/Scripts/Harness/Map/MapCheck.Encounters.cs`: `PERIAPSIS_MAP_ENCOUNTER=planet`.
6. Tests `InnerPlanetTransferTests`, `NodeClickPlacementTests`; quick tier, install-backed targeted tests, `dotnet build godot/Periapsis.Godot.csproj` (no new warnings), the map harness in planet mode (both options).
