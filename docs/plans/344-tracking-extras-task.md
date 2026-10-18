# 344 task

Branch `344-tracking-extras` (Godot head and shared `sim/`; Unity is frozen). Read `AGENTS.md`, `docs/plans/how-to-implement-a-plan.md`, plan 334 and `docs/plans/344-tracking-extras.md`. Keep the `UiKit`/`UiTheme` style.

1. Shared: `GameModeRules`, `GameFolder.ReadMode`, `World.CrewReturnsAtOnce`, the vessel type through `WorldVessel`, the snapshot and the `type` key, `VesselTypes`, `RenameVesselTo`, `SetVesselTypeTo`, the model and rules. Targeted tests.
2. Godot: rename in place and the type selector in the info panel, controller, map colour, `Boot` reads the mode.
3. Extend the `tracking` scenario (rename by Enter, click away, Escape; retype; flag not editable; career crew loss) and run it at 1600x900 and 1280x720 with temp saves, content settings and game settings.
4. Docs. Full `dotnet test` once; leave nothing committed to main.
