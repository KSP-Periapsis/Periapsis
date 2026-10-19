# 397-known-bugs-sweep-task.md - task document

Read `docs/plans/397-known-bugs-sweep.md` and `docs/plans/known-bugs.md`.

## Blocks

- [x] Per-wheel brakes: `DriveCommand.BrakeParts` / `BrakesWheel`, `DemoFreePlaySession.WheelBrakeParts`, action-group trigger no longer latches the vessel brake for a wheel brake.
- [x] Every nozzle of a gimbal name posed: `ModelFrames.TryPartToNodes`, `PartPoseNodes`, `PartStateCheck` reads the node's own frame.
- [x] Editor periodic autosave (`VesselEditor.TickAutosave`).
- [x] Prebake test bound; `CataloguePanel.ScrollCategoryIntoView` in the `editor-catalogue` scenario.
- [x] Tests: `PerWheelBrake397Tests`, `MoonTopple397Tests`, `ManoeuvreHold397Tests`.
- [x] `known-bugs.md`: solved entries deleted, nose cone and manoeuvre entries rewritten.
- [x] Build `sim/` all targets and `godot/`; `dotnet test`.
