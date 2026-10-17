# 327-ui-fixes-task.md

Read `docs/plans/327-ui-fixes.md`. Done in one session; this lists where each item lives and how it is checked.

| Item | Files | Check |
|---|---|---|
| 1, 2 | `godot/Scripts/Ui/FlightReadouts.cs`, `Hud.cs`, `Hub/CameraInputCheck.cs` | `-harness input` |
| 3 | `Editor/PartPreviewRenderer.cs` | `-harness editor-catalogue` shots |
| 4, 5 | `Editor/VesselEditor.cs`, `Editor/EditorCheck.Catalogue.cs` | `editor-catalogue` |
| 6 | `sim/Bodies/SiteDaylight.cs`, `sim/Presentation/DemoFreePlaySession.HubClock.cs`, `Hub/HubView.cs`, `Hub/Boot.Hub.cs`, `Ui/ToolIcons.cs`, `tests/.../SolarTime327Tests.cs` | `-harness hub`, tests |
| 7 | `Ui/CraftPicker.cs`, `Hub/HubCheck.cs` | `-harness hub` |
| 8, 8b, 9 | `sim/Craft/EditorPlacement.cs`, `EditorSymmetry.cs`, `EditorSymmetryCopies.cs`, `Ui/SymmetryBar.cs`, `Editor/EditorCheck.Symmetry.cs`, `tests/.../EditorPlacementTests.cs` | `-harness editor-symmetry`, tests |
| 10 | `Ui/CataloguePanel.cs` | `editor-catalogue` |
| 11, 12 | `Ui/UiKit.cs`, `Ui/ToolRail.cs`, `Hud.cs` (`FlightMenu` deleted) | `hud-layout`, `pause`, `hub`, `settings` |
| 13 | `sim/Presentation/HudText.cs` | tests |
| 14 | `Ui/NavballView.cs`, `NavballCheck.cs` | `-harness navball` |

Harness runs: `-saves`, `-content-settings` and `-game-settings` in a fresh temp folder each (a reused folder breaks a new-game scenario). `editor-gizmo` needs `--resolution 1600x900`.
