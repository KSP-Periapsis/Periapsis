# 363 task - movable windows, Reset window positions, Recover vessel

Read first: `AGENTS.md`, `docs/plans/363-movable-windows.md`, `godot/Scripts/Ui/UiKit.cs`, `PartWindow.cs`, `Hud.cs` (`Place`), `PauseMenu.cs`, `docs/plans/334-tracking-station.md`.

1. `sim/Save/WindowLayout.cs`: anchors, `Resolve`, text format; `GameFolder.ReadWindowLayout/WriteWindowLayout` (`windows.cfg`).
2. `godot/Scripts/Ui/WindowLayoutStore.cs` and `DraggablePanel.cs`; `UiKit.MovablePanel`.
3. Derive `ResourcesPanel`, `ManoeuvrePanel`, `TransferPanel`, `DockingPanel`, `CrewPanel`, `VesselsPanel`, `DebugWindow`, `PartWindow` (handle = its title bar) from `DraggablePanel` with a key each; the editor crew window through `UiKit.MovablePanel`.
4. `Hud.Place` leaves a moved panel to `ApplyAnchor`; part windows and the debug window open at their stored place; `Boot` calls `WindowLayoutStore.Use` before building the HUD.
5. Pause menu: "Reset window positions" (calls `WindowLayoutStore.ResetAll`); "Recover vessel" (`TrackingStationRules.RecoverInFlight`, `DemoFreePlaySession.ActiveRecoverRefusal`, confirm in `Boot.Hub.cs`, autosave, hub).
6. Harness: `windows` scenario (`Hub/WindowsCheck.cs`, two phases, two resolutions); the `pause` scenario's new Recover section. README rows for both.
7. Tests: `tests/Periapsis.Sim.Tests/MovableWindows363Tests.cs`. Full `dotnet test` once with `PERIAPSIS_KSP_INSTALL` set.

Done when: the harness runs in the plan's Outcome pass and the tests are green. Do not commit; the merge procedure does.
