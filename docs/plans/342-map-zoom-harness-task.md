# 342-map-zoom-harness-task.md

Read `docs/plans/342-map-zoom-harness.md`. Done in one session.

| Part | Files | Check |
|---|---|---|
| Map zoom limits and wheel step | `sim/Presentation/MapCameraRules.cs` | `OrbitLines269Tests` (three new facts) |
| Body focus camera no longer pulled to the surface | `sim/Presentation/CameraClearance.cs` | `CameraClearance333Tests`, `-harness input` |
| Hub camera on entry | `godot/Scripts/Hub/Boot.Hub.cs`, `godot/Scripts/Hub/DeployDebugCheck.Flight.cs` | `-harness deploy-debug` (`hubFrom-moon`, `hubFrom-home`) |
| Harness repairs | `godot/Scripts/Hub/CameraInputCheck.Keys.cs`, `DeployDebugCheck.Flight.cs`, `godot/Scripts/VesselsCheck.cs` | `input`, `deploy-debug`, `vessels` |
| Full scenario run | none | table in the plan's Outcome |
