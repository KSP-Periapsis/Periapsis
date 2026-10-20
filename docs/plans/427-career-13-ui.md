# 427-career-13-ui.md - The career UI as one whole (career step 13)

**Status:** IMPLEMENTED (2026-10-20), branch `427-career-13`. **Roadmap:** `docs/plans/career/13-career-ui.md`. Godot head plus shared `sim/Presentation` (Unity is frozen, ADR-017). Depends on plans 402, 404-408, 412, 415, 417, 421-424 (the screens it unifies) and 364 (the messages the toasts come from).

## Goal

Each career step shipped its own panel; this pass makes them one product. The player sees one career bar at the top of the space centre, the assembly buildings and the flight: funds, science and reputation with the change that just happened and the way reputation moves, and a small marker while a strategy is in force. Gains and losses read the same everywhere (the same number format, the same green and red). A reward or a penalty shows as a short toast wherever the player is. The editor's cost readout says what a strategy does to the launch and to a part's entry cost. Every career window has the same title bar, the same near-opaque fill, the same placement below the bar, closes with X and with Escape, and nothing clips at 1280x720, 1920x1080 or an ultrawide screen.

## What the earlier plans left for this step

Plan 424 (strategies): the converting marker in the top bar and the in-flight strategy marker, strategy effects in the editor's cost readout. Plan 422 (Mission Control) promised a reputation trend arrow in the top bar that was never drawn; plan 426 (more contract types) built it while this plan was in progress (`ReputationTrend`, `TrendArrow`), and the bar uses those rules and that control rather than a second copy. Plan 364 (messages): career toasts. Plans 402, 404-408, 412, 415, 417, 421 and 423 name nothing beyond what the step doc lists (consistency, notifications, the career flight report). Built here: the marker, the trend, the editor note, the toasts and the window pass. **Not built:** notification pips on the hub buildings (new offers, an affordable node, applicants), the career flight report's launch cost and net lines (the career state keeps one launch charge for the last launch, not one per vessel, so a vessel recovered from the tracking station would be shown another vessel's cost), the difficulty page in game (settings), the debug window's cheat set by mode.

## Solution

**One view model (`sim/Presentation/CareerSummary`).** `CareerFormat` is the one place a balance and a change are written (funds whole, science one decimal, reputation whole; a change keeps its sign) and the tone of a change (gain, loss, none). `CareerSummary.Build(mode, ...)` says what the bar shows: sandbox nothing, science science only, career all three; the reputation trend from the last log line and the log (newest five) as the tooltip; the strategies in force, a "CONVERTING" marker while one converts a currency into another and "STRATEGY" otherwise, with the count when more than one, and each strategy's title, commitment and effect lines as the tooltip. `CareerDeltaTracker` keeps the change beside each value: held 4 s, faded over 0.6 s, a second change while one shows adds to it (a recovery that pays in three lines reads as one number). The session builds the summary from its own accounts (`BuildCareerSummary`), the hub from the career state; both use the same function, so the three bars agree.

**One bar (`godot/Scripts/Ui/CareerBar`).** A kit pill (rounded panel style, the kit's fonts and colours) with a cell per currency, the change beside each value in `UiTheme.Gain` or `UiTheme.Loss`, plan 426's `TrendArrow` beside reputation, and the strategy chip. It polls the summary ten times a second (it builds strings), draws only what changed and asks its host to place it again when its size changed. The hub, the flight HUD and the assembly building each own one; the hub's `ResourcePill` is now this bar, and the flight status panel's science row is gone (the bar has it).

**Placement.** Hub and editor: top centre. Flight: top centre between the altitude box and the data panel when it fits, under whichever it would touch otherwise. The editor's top bar was wider than a 1280 screen (the title and the Return button were cut off): the buttons are 84 unscaled pixels (were 128) and the name field 170 (was 200). Under the tool strip the editor has one **summary strip**: the career bar, then the facility limits line, wrapped to the width the catalogue and the staging column leave (never over either), in a rounded panel (the stadium shape cut the corners of a wrapped text).

**Toasts.** `PostMessage(..., toast: true)` and `CareerToasts.Qualifies` decide which messages of the log (plan 364) are also shown on the screen: every contract message; good science news (points banked, a technology researched, a part bought); and the posts that ask for it (funds recovered, the launch charge, a strategy's price in reputation, a building upgraded, the reputation lost with a person). Only in a mode that has a career resource. The session queues them (`TakeCareerToasts`); the hub, the tracking station and the flight take the queue every frame and show one toast, one line each, coloured by the worst severity (a loss wins over a gain). New: the crew-loss reputation penalty is told (before, the reputation log was the only place). Layout: flight toasts moved from the top left (where three lines reached over the altitude box) to the top centre under the bar; hub and station toasts grow upward from the bottom edge instead of falling off the screen, and sit over the windows.

**Editor cost.** The status line shows the cost, and, when the launch charge differs (launch clamps or a strategy), the charge with the strategy's share and its price: "launch 15,086, strategy -1.5 %, costs 1.3 reputation". A catalogue tile's tooltip shows the entry cost with a strategy's discount. The funds in hand left the status line for the bar. `DemoFreePlaySession.StrategyChargeNote(reason, funds)` is the one sentence for both.

**Windows.** `UiKit.TitleBar` (heading, optional extras, the X button named `Close`, the whole bar the drag handle), `UiKit.WindowStyle` (the panel with its glow on a 95 % opaque fill, so the panels behind a large window do not show through its text), `DraggablePanel.FitToScreen` (sizes a window, keeps it below `UiTheme.WindowTopInset` so the career bar stays clear, centres it unless moved) and `DraggablePanel.CloseOnEscape` (the window takes Escape before the space centre's pause menu). Mission Control, R&D, the science archive, Administration, the Astronaut Complex and a building's info panel use all four; the recovery summary has the same heading and X and fill, and its gains in the gain colour with signs through `CareerFormat`. Mission Control's reward lines are coloured by sign. The R&D window is no longer drawn over the bar (it keeps the margin, less the strip on top).

## File changes

| File | Change |
|---|---|
| `sim/Presentation/CareerSummary.cs` | New: `CareerFormat`, `CareerSummary`, `CareerDeltaTracker` |
| `sim/Presentation/CareerToasts.cs` | New: which messages toast, the toast text |
| `sim/Presentation/DemoFreePlaySession.CareerBar.cs`, `.Messages.cs`, `.Strategies.cs`, `.Funds.cs`, `.Contracts.cs` | The summary from the accounts; the toast queue; `StrategyChargeNote`; toast flags; the crew-loss reputation message |
| `godot/Scripts/Ui/CareerBar.cs` | New: the bar |
| `godot/Scripts/Ui/UiTheme.cs`, `UiKit.cs`, `DraggablePanel.cs`, `FlightMessages.cs` | Gain and loss colours, window fill and top inset, `TitleBar`, `WindowStyle`, `FitToScreen`, `CloseOnEscape`, toasts of several lines, `GrowUp` |
| `godot/Scripts/Hub/HubView.cs`, `Boot.Hub.cs`, `Hud.cs`, `Boot.cs`, `Tracking/*`, `Ui/EditorTopBar.cs`, `Editor/VesselEditor.cs`, `Ui/FlightReadouts.cs` | The bar in the hub, flight and editor; toast delivery; the editor strip and the narrower top bar; the cost note |
| `godot/Scripts/Ui/*Window.cs`, `FacilityInfoPanel.cs`, `RecoverySummaryWindow.cs` | Shared title bar, fill, fit and Escape; colours |
| `godot/Scripts/Boot/CareerUiCheck*.cs`, `BootFlow.cs` | The `career-ui` scenario |
| `godot/Scripts/Boot/FundsCheck.cs`, `MissionControlCheck.cs`, `ScienceCheck.cs`, `Editor/EditorCheck.Tech.cs` | Follow the bar and the strip; the top buildings level for a 33-part craft (see Outcome) |
| `tests/Periapsis.Sim.Tests/CareerUi427Tests.cs` | New: 18 tests |
| `docs/` | This plan and task, career README, plan 424's not-built line, godot README, project plan |

## Implementation order

1. The shared rules and their tests (`CareerSummary`, `CareerToasts`, the session's summary, toast queue and strategy note).
2. The bar; the hub, flight and editor hosts; toast delivery.
3. The editor's summary strip, narrower top bar and cost note.
4. The window kit (title bar, fill, fit, Escape) and the six windows plus the recovery summary.
5. The `career-ui` scenario; run at 1280x720, 1920x1080 and the ultrawide emulation; fix what it finds.
6. Docs.

## Verification

- `CareerUi427Tests` (18): the number format, the sign and tone, the bar by mode (sandbox nothing, science science only, career all), the trend and the log tip (plan 426's wording), the marker for a converter and for another strategy, the tracker's hold, fade, sum and per-currency reset, the strategy note (30 % off and 6 reputation worked from the fixture), the toast rule and text, the session's queue (once, only in a career or science game, capped at 8), the summary from the session's accounts.
- Harness `career-ui` (`-install`, `-saves`, `-content-settings`, `-out`; `--audio-driver Dummy`; `PERIAPSIS_QUALITY=0`): a new Career game; a converting strategy and a discounting one; the bar's values, the marker and its tooltip, a gain (+1,200 / +3.5 / +4 in green, the arrow up, the log in the tooltip), a loss added to the gain showing (+900), the arrow down, a later loss alone (-300 in red); each of the six windows opened by its building, inside the screen, with a Close button, closed by the button or by Escape (and no pause menu); the assembly building (top bar inside the screen, the strip between the catalogue and the staging column, the cost readout with the strategy's discount); the flight (the bar, the launch toast on the screen and clear of the altitude box, the data panel and the bar); the recovery (the summary's heading and X, the toast in the space centre on the screen). Screenshots of every window at 1280x720 and 1920x1080, and an ultrawide emulation (1924x806 at `-ui-scale 0.56`, the layout of 3440x1440).
- Regression scenarios run against the branch: `funds`, `mission-control`, `strategies`, `facilities`, `tech`, `inbox`, `hub`, `messages`, `hud-layout`.

## Risk / trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Layout crowding at the top at 1280x720 (the step doc's risk) | Medium | The flight bar moves under the panel it would touch; the editor bar lives in the strip under the tool strip, not in the top bar; the harness measures every rectangle |
| A mode flag leaking career elements into sandbox | High | One function decides (`CareerSummary.Build` through `GameModeRules`); tested for sandbox and science; the toast rule and the cost note use the same flags |
| Toasts pile up while the player is in a window | Low | One line per toast, the worst severity colours the lot; the queue keeps eight |
| Windows now start below the bar, so R&D is a little smaller | Low | It keeps its own margin; the tree still opens zoomed to fit |

## Outcome

Run 2026-10-20 on the branch rebased onto `origin/main` at plan 426 (the contracts-more plan landed the reputation arrow and tooltip meanwhile; the bar uses its `ReputationTrend` and `TrendArrow`).

- **Harness `career-ui` passed** at 1280x720 and 1920x1080 (and at 1924x806 with `-ui-scale 0.56`, the layout of a 3440x1440 screen; a window cannot be larger than the display, so the ultrawide is emulated). Every one of the six windows lies inside the screen with a Close button, closes by it or by Escape without opening the pause menu; the editor's top bar, the strip and the limits line lie between the catalogue and the staging column; the flight's bar and toast are on the screen and clear of the altitude box, the data panel and each other; the hub, tracking station and flight toasts stay on the screen. Screenshots of every window at both sizes: `career-ui-{hub-gain,hub-loss,mission-control,tech-tree,archive,administration,astronaut-complex,facility-panel,editor-limits,editor,flight-toast,flight,recovery}-<size>.png`, written by the scenario into its `-out` folder.
- **What the screenshots showed and was fixed:** the editor's top bar ran off a 1280 screen (title and Return cut off) and the limits line ran across the catalogue's search box and the staging column (a stadium-shaped pill over three lines); flight toasts of three lines landed on the altitude box; hub toasts of two lines fell off the bottom of the screen and sat under a window's edge; R&D lay over the career bar with the space centre's own panels showing through its text; Administration started over the bar; the recovery summary had a different title style from every other window.
- **Unit tests:** `CareerUi427Tests` 18 of 18. Full `dotnet test Periapsis.sln` once (before the rebase): Data 1,355 of 1,355; Sim 4,045 of 4,049 with four failures in `EvaChuteTests` (2) and `EvaVesselCollision323Tests` (2), none of them near this change; they pass on `origin/main` (plan 428's "EVA test fixes") and passed again on the rebased tree together with 177 other classes of this change's reach (contracts, strategies, messages, Mission Control, reputation trend): 181 of 181. The full Sim suite takes about 16 minutes on this machine and was not run a second time after the rebase.
- **Regression scenarios** (1280x720): `strategies`, `facilities`, `inbox`, `hub`, `messages`, `hud-layout`, `funds`, `mission-control` pass. `funds` and `mission-control` were failing at the launch step on `origin/main` before this change (the 33-part stock craft is over the level 1 limit of 30 that plan 423 filled in): their checks now raise the buildings to the top level first. Failing the same way on `origin/main` and not touched: `modes` (the launch of the Kerbal X is refused for funds in a career game that starts with 25,000), `science` (Keep leaves the pod with no data), `tech` (the tree opens at zoom 2.88 below the maximum), `editor` and `editor-actiongroups` (no `liquidEngine` in the catalogue of the harness game). Each was run on a worktree of `origin/main` to confirm.
- **Not built (owner's call or a later plan):** hub notification pips and the step doc's building tooltips beyond plan 417's; the flight report's launch cost and net funds (one launch charge is kept, so the number could belong to another vessel); the in-game difficulty page; debug cheats by mode; the 3440x1440 screen itself (emulated).
