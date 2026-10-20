# 427 task - the career UI as one whole

Read `docs/plans/427-career-13-ui.md` for the full context, `docs/plans/career/13-career-ui.md` for the step, and `AGENTS.md` (Agent working rules, hard rules, the plan 427 bullet). Stop before committing. Godot head and shared `sim/Presentation` only (Unity is frozen). Keep `UiKit`/`UiTheme`: every look goes through them.

## Read first

- `godot/Scripts/Hub/HubView.cs` (the resource pill), `Hud.cs` (`Place`), `Ui/EditorTopBar.cs`, `Ui/FlightMessages.cs`, `Ui/DraggablePanel.cs`, `Ui/UiKit.cs`, `Ui/UiTheme.cs`.
- `sim/Presentation/DemoFreePlaySession.Messages.cs`, `.Funds.cs`, `.Strategies.cs`, `.Contracts.cs`; `sim/Career/StrategyEngine.cs`, `ReputationAccount.cs`.
- `godot/Scripts/Boot/FundsCheck.cs`, `StrategiesCheck.cs` (the boot-flow scenario pattern), `Ui/AdministrationWindow.cs` (a window).

## Blocks

1. **Shared rules**: `CareerFormat`, `CareerSummary`, `CareerDeltaTracker`, `CareerToasts`; the session's `BuildCareerSummary`, the toast queue in `PostMessage(..., toast)`, `StrategyChargeNote`; toast flags at funds recovered, launch cost, strategies' notes, the crew-loss reputation message.
2. **The bar**: `CareerBar` with `Poll`, `Show`, the texts the harness reads; the hub's `ResourcePill` becomes it; the flight HUD owns one and loses the science row; placement in `Hud.Place`.
3. **Toasts**: `FlightMessages.ShowToasts`, wrapped text, `GrowUp`; delivery in the hub, the tracking station and the flight; flight toasts at the top centre; toasts over the windows.
4. **Editor**: narrower top bar, the summary strip (bar plus wrapped limits line in a rounded panel), the status line's cost note, the tile tooltip's discounted entry cost.
5. **Windows**: `UiKit.TitleBar`, `UiKit.WindowStyle`, `UiTheme.WindowBg` and `WindowTopInset`, `DraggablePanel.FitToScreen` and `CloseOnEscape`; Mission Control, R&D, archive, Administration, Astronaut Complex, facility panel; the recovery summary's heading, X, fill and tone colours; Mission Control's reward colours.
6. **Harness**: `CareerUiCheck` (+ `.Steps`), registered in `BootFlow`; the existing checks that read the old pill, the status line's funds or the tree window's size follow.
7. **Tests**: `CareerUi427Tests`.
8. **Docs**: plan Outcome, career README mark, plan 424's not-built line, godot README row, project plan, AGENTS.md bullet.

## Acceptance criteria

- [ ] `CareerUi427Tests` pass; sandbox has no career element (bar, marker, toasts) in a unit test and in the scenario's rules.
- [ ] `-harness career-ui` passes at 1280x720 and 1920x1080 (`--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temporary saves and settings) and at the ultrawide emulation; every window lies inside the screen, has a Close button and closes by it or Escape; the editor's top bar and strip, the flight's toast and bar lie inside the screen and clear of the panels.
- [ ] Screenshots of every window at 1280x720 and 1920x1080 reviewed: no clipped text, nothing under the bar.
- [ ] `funds`, `mission-control`, `strategies`, `facilities`, `tech`, `inbox`, `hub`, `messages`, `hud-layout` give the same results as `origin/main` (failures that exist there are listed in the Outcome, not hidden).
- [ ] `sim/` builds for net8.0 and netstandard2.1; `godot/` builds; `dotnet test Periapsis.sln` prints two `Passed!` lines (or the Outcome says which classes ran).
