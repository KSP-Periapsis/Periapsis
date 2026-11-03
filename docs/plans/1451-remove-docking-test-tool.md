# 1451 - remove the early Docking test tool

**Problem.** Plan 286's Docking tool (rail button, `DockingPanel`: "Orbit pair", "Place target", "Dock", the target line) and the Enter key were an early docking test. Owner, 2026-11-03: remove all of it. Real docking is the magnetic port latch (plan 1422), undocking from the part action, and the target/port targeting of plan 1350.

**Change.** Removed `godot/Scripts/Ui/DockingPanel.cs`, its Hud wiring, the rail entry (`ToolRail.DockingId`, `ToolIcons.Docking`), the `flight.dock_with_target` binding (Enter) and `FlightInput.DockWithTarget`, `DockingToolModel` and its test. Kept: `DemoFreePlaySession.TryDockWithTarget` (the latch's auto-capture and the docking tests call it), `SpawnDockingPair`/`SpawnDockingTarget` (harness fixtures, no longer reachable from the UI). The `docking` and `targeting` harness scenarios call the session directly instead of pressing the panel's button.

**Verify.** Build sim and godot with `--no-incremental` (0 warnings), quick tier plus docking tests, one flight harness launch with the rail.
