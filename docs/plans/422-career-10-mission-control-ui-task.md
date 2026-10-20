# 422 task — Mission Control and the contract tracker

Read `docs/plans/422-career-10-mission-control-ui.md` and plan 421's plan and `docs/36-contracts.md`. Follow `AGENTS.md` (Agent working rules: own worktree, temporary saves and settings for harness runs, low quality unless the check is visual, no background helper scripts). Stop before committing.

## Read first

- `sim/Presentation/TrackingStationModel.cs` and `godot/Scripts/Ui/` tracking station files (list and detail pattern), `AstronautComplexWindow.cs` (a window opened by a building click), `ScienceArchiveWindow.cs`, `FacilityInfoPanel.cs`.
- `godot/Scripts/Ui/UiKit.cs`, `UiTheme.cs` (restyle only through the kit), `ToolRail.cs`, `Hud.cs`, `FlightMessages.cs`, `MessagesWindow.cs`.
- `godot/Scripts/Hub/HubView.cs`, `HubController.cs` (`HubClickKind`), `Boot.Hub.cs`; a hub harness check such as `HubCheck.cs` or `InboxCheck.cs` for the scenario pattern and screenshots.
- Plan 421's `DemoFreePlaySession.Contracts.cs` and the engine's public surface.

## Blocks

1. `MissionControlModel` and its tests.
2. Notices to messages (Contract category) and toasts.
3. `MissionControlWindow`, the hub click kind and the building focus.
4. `ContractsWindow`, the `contracts` rail tool (career only), the reputation field in the resource pill.
5. Harness scenario `mission-control` with screenshots at 1600x900 and 1280x720.
6. Docs and marks.

## Acceptance criteria

- [ ] Model tests: sorting, filtering, placeholders, penalty preview, refusal at the limit, blocked level.
- [ ] Mission Control opens from the hub; Accept, Decline and Cancel work by real clicks; the lists update; the active limit refuses with text.
- [ ] Completion, failure and expiry post messages and show a toast.
- [ ] The tracker shows live parameter marks in flight and is absent from the rail in sandbox and science games.
- [ ] Screenshots read well at both sizes; no clipped text.
- [ ] `dotnet test Periapsis.sln` two `Passed!` lines; `godot/` and `sim/` (both targets) build.

## Notes

- Every `ScrollRect`-like list uses at least the kit's scroll step. UI style lives in the kit.
- No hardcoded install path; the harness gets the install the usual way. No Unity edits.
