# 384-transfer-encounters-task.md

Read `docs/plans/384-transfer-encounters.md`. Done in one session.

| Part | Files | Check |
|---|---|---|
| Aim solver (burn time and size from the real states) | `sim/Orbit/TransferAim.cs`, `sim/Vessel/HohmannPlanner.cs` | `TransferEncounters384Tests` (propagation), `HohmannPlannerBodyTests` |
| Inclined target: no refusal, relative inclination, window choice | `sim/Orbit/TransferAim.cs`, `HohmannPlanner.cs`, `sim/Presentation/FlightToolRules.cs` | `TransferEncounters384Tests`, `EncounterPatches384Tests` |
| Names in the panel, warning and closest-approach lines | `godot/Scripts/Ui/TransferPanel.cs`, `sim/Presentation/DemoFreePlaySession.cs` (`LastHohmannPlan`) | `-harness map` (encounter phase) |
| Patch chain, patch geometry | `sim/Orbit/ForwardOrbitPath.cs`, `sim/Orbit/PatchGeometry.cs` | `EncounterPatches384Tests` |
| Patch lines and markers, focus anchoring | `sim/Presentation/OrbitLines.cs`, `godot/Scripts/Map/MapView.cs`, `MapView.Station.cs`, `OrbitLineNodes.cs`, `godot/Scripts/Ui/UiTheme.cs` | `EncounterPatches384Tests`, `-harness map` |
| Path menu and warp to a time | `godot/Scripts/Map/PathContextMenu.cs`, `ManoeuvreEditor.cs`, `MapView.cs`, `godot/Scripts/FlightInput.cs`, `Boot.cs`, `sim/Presentation/DemoFreePlaySession.cs` | `EncounterPatches384Tests` (warp), `-harness map`, `-harness manoeuvre` |
| Harness | `godot/Scripts/Map/MapCheck.cs`, `MapCheck.Orbits.cs`, `MapCheck.Encounters.cs`, `ManoeuvreCheck.cs`, `godot/Scripts/Harness.cs` | `-harness map -site orbit`, `-harness manoeuvre -site orbit` |
