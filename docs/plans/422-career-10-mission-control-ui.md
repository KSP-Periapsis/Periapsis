# 422-career-10-mission-control-ui.md — Mission Control and the in-flight contract tracker (career step 10)

**Roadmap:** `docs/plans/career/10-mission-control-ui.md`. Depends on plan 421 (the reputation account and the contracts engine), plan 417 (`ActiveContractLimit`, the building levels), plan 364 (messages) and plan 416 (targeting). Godot head only; the view model is shared `sim/Presentation`.

## Goal

From the space-centre hub the player opens Mission Control and sees Available, Active and Archive lists. Selecting a contract shows its issuer, briefing, parameters with done, pending and failed marks, deadline, and the rewards for advance, completion and failure in funds, science and reputation. The player accepts or declines an offer (with the penalty for declining shown when the difficulty has one), and cancels an active contract (with the penalty shown), up to the active-contract limit of the building's level. In flight a Contracts window opens from the tool rail and lists the active contracts with live parameter progress. Completion, failure, expiry, new offers and milestones appear in the message log and as toasts, and the top bar shows reputation beside funds. Career only.

## Solution

**View model (`sim/Presentation/MissionControlModel`).** Like `TrackingStationModel` it holds no engine objects the view must understand: rows (type icon key, title, issuer, deadline chip text, state), the three lists with sorting and a type filter, the selected contract's detail (briefing text, parameter tree lines with marks and progress, reward lines, penalty preview, refusal text for each button). The active-count line uses the facility hook ("Active contracts: n, max m"), and the screen is blocked with the level text when the building's level offers none. Text comes from plan 421's contract texts; rewards are formatted with the same funds, science and reputation words the recovery summary uses.

**Messages.** The session turns the engine's notices into messages in the Contract category (new offer, accepted, parameter complete, completed with the payout, failed, expired, withdrawn, milestone) and the HUD toast uses the same path. Message wording is the dictionary's where the install has it ("Contract Complete", "Contract Failed", "Contract Deadline Expired", "Contract Parameter Complete", "Contract Accepted!").

**Mission Control window (`godot/Scripts/Ui/MissionControlWindow`).** The Mission Control building opens it (a new hub click kind beside the astronaut complex). Layout: tabs and a type filter above a left list (type tile, title, deadline chip), a centre detail (briefing, parameter tree, deadline), a right reward panel and the Accept, Decline and Cancel buttons; the layout follows the tracking station's list and detail pattern and the UI kit; both window sizes. The building info panel's upgrade page already shows the contract limit.

**Flight tracker (`ContractsWindow`).** A new `contracts` tool in the rail (career only; absent otherwise) opens a collapsible window listing active contracts, each with its parameters and a live mark, the nearest deadline, and a button that sets the contract's target where there is one (the target marker of plan 416 for a rescue person). Parameters with an orbit or a place are shown as text in this first version.

**Top bar.** The resource pill gains the reputation value with its trend arrow from the last change and a tooltip with the log (plan 421 keeps the last 20 reasons).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/MissionControlModel.cs` | New | Lists, detail, previews, refusals, texts |
| `sim/Presentation/DemoFreePlaySession.Contracts.cs` | Modify | Notices to messages and toasts |
| `godot/Scripts/Ui/MissionControlWindow.cs` | New | The screen |
| `godot/Scripts/Ui/ContractsWindow.cs` | New | The in-flight tracker |
| `godot/Scripts/Ui/ToolRail.cs`, `Hud.cs` | Modify | The `contracts` tool and its window |
| `godot/Scripts/Hub/HubView.cs`, `HubController.cs`, `Boot.Hub.cs` | Modify | Mission Control click opens the window; the pill shows reputation |
| `godot/Scripts/Hub/MissionControlCheck.cs` (and `Harness.cs` registration) | New | Harness scenario with screenshots |
| `tests/Periapsis.Sim.Tests/MissionControl422Tests.cs` | New | Model tests |
| `docs/plans/career/README.md`, `10-mission-control-ui.md`, `docs/00-project-plan.md` | Modify | Mark step 10 |

## Implementation Order

1. The model and its tests.
2. Notices to messages and toasts.
3. The Mission Control window and the hub click.
4. The tracker window and the rail tool; the pill.
5. The harness scenario: real clicks, screenshots at both window sizes.
6. Docs, marks, full test run.

## Verification

- Model: sorting, filtering, placeholder substitution, penalty preview text, refusal text at the limit, a blocked screen at a level with no contracts.
- Harness (`-harness mission-control`, temporary saves root): open from the hub, accept the first offer by a real click, see it move to Active, cancel with the penalty shown, accept again, complete it with the engine's cheat or a simulated event, see the toast and message; the tracker shows live marks; screenshots of Mission Control (offers, active, archive) and the tracker at 1600x900 and 1280x720; no clipping.
- Regression: full `dotnet test`, `godot/` build, existing harness scenarios that touch the rail and the hub.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Long briefings and many parameters | Medium | Scroll areas, text wrap, tested at the small size |
| The rail gains a button | Low | Present only in career; the existing rail checks read the tool list |
| Orbit targets drawn as text only | Low | Explicit first-version scope |

## Future Enhancements

1. Orbit and waypoint markers for contracts in map view and the tracking station.
2. Agent logos from the install's agency textures.
3. Contract type icons from the install's UI atlas.

## Owner observations needed

None blocks it. Screenshots of the original's Mission Control would help layout polish.
