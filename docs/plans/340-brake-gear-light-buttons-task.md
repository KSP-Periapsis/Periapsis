# 340-brake-gear-light-buttons-task.md

Read `docs/plans/340-brake-gear-light-buttons.md`. Done in one session.

| Part | Files | Check |
|---|---|---|
| State and rules | `sim/Presentation/DemoFreePlaySession.CraftSwitches.cs`, `FlightHudSnapshot.cs`, `DemoFreePlaySession.cs` (snapshot fields) | `-harness switches` |
| U key | `data/Settings/InputActionCatalog.cs`, `godot/Scripts/FlightInput.cs` | `FlightKeyConflicts286Tests` |
| Buttons | `godot/Scripts/Ui/FlightReadouts.cs`, `Hud.cs` | `-harness switches` shots |
| Harness | `godot/Scripts/Hub/CameraInputCheck.Switches.cs`, `CameraInputCheck.cs`, `Boot/BootFlow.cs` | `-harness switches` |
