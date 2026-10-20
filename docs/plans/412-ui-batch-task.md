# Task 412 - ui batch

Implement `412-ui-batch.md`. Godot head and shared `sim/`/`data/`; no `unity/` edits.

## Files

| File | Change |
|---|---|
| `godot/Scripts/Boot/MenuScene.cs`, `MenuShot.cs`, `BootFlow.cs`, `StartMenu.cs`, `AtmosphereNodes.cs` | Item 1: planet scene behind the menu; nullable world and `SetVisual` for the haze and shell |
| `godot/Scripts/Hub/HubView.cs`, `HubController.cs`, `Boot.Hub.cs` | Item 2: resource pill; item 7 call site |
| `godot/Scripts/Ui/TechTreeCanvas.cs`, `TechTreeWindow.cs`, `ScienceArchiveWindow.cs` | Item 3 |
| `sim/Presentation/TechSearchRules.cs`, `DemoFreePlaySession.Tech.cs` | Item 3: search index and matcher |
| `data/Parts/PartSizeRules.cs`, `godot/Scripts/Ui/CataloguePanel.cs` | Item 4 |
| `sim/Presentation/DemoFreePlaySession.CrewReport.cs`, `godot/Scripts/Ui/CrewPanel.cs`, `CrewPortraitTile.cs`, `CrewContextMenu.cs` | Items 5 and 7 |
| `sim/Presentation/DemoFreePlaySession.ExperimentAnimation.cs`, `DemoFreePlaySession.ScienceRun.cs`, `DemoFreePlaySession.cs`, `data/Parts/DeployAnimationData.cs` | Item 6 |
| `godot/Scripts/Ui/AstronautComplexWindow.cs` | Item 7 |
| `godot/Scripts/Editor/EditorScene.cs` | Item 8 |
| `godot/Scripts/Editor/EditorCheck.Tech.cs` | Tech scenario follows the new behaviour |
| `tests/Periapsis.Data.Tests/PartSizeRulesTests.cs`, `ExperimentAnimationCensus412Tests.cs`, `tests/Periapsis.Sim.Tests/Ui412Tests.cs` | Tests |

## Order

1. Sim and data rules with tests. 2. Godot windows. 3. Menu scene. 4. Highlight. 5. Harness runs and screenshots. 6. Build every target, full tests once.

## Done when

The report of the plan lists each item with its evidence; `dotnet build` of `sim/` for all targets and `godot/` passes; targeted tests and the full suite (or the relevant classes, said so) pass.
