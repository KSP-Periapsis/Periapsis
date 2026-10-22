# 477-ui-windows.md - Part windows that fit the screen, honest button names, quieter notices, staged graphics settings

**Status:** DONE (2026-10-22). Godot head (Unity frozen, ADR-017) plus the shared rules in `sim/`. **Branch:** `477-ui-windows`.
**Fixes:** the owner's 2026-10-21 known-bugs entries "Pod part window is too tall and runs off small screens; it has noise rows" (and the EVA person's window), "Part windows show an animation's action-group name instead of its Deploy/Close button", "Notification windows are much taller than their text" (the corner placement for the space centre and tracking station only), "Recovering a vessel shows both a notification and the recovery popup", "Overheating gauges show too early", and the Apply-button half of "Graphics settings apply on every change; switching FSR 1 to FSR 2.2 stalls about 10 s" (the stall itself stays open, reworded).

## Goal

A part window never runs off the screen and shows what is useful: the pod's and the person's windows scroll, fold their long groups and drop rows that only restate a button; an animated part's button says what it does; a toast is as tall as its text; recovery reports once; the heat gauge waits until a part is near its limit; graphics settings are applied together when the player says so.

## Solution

- **Fit and fold (UiKit, PartWindow).** `PartWindow` keeps its rows in `UiKit.Scroll` (wheel step `UiTheme.ScrollStep`); `FitHeight` makes the scroll area as tall as its rows up to the screen less a margin above and below and the window's own title bar and padding, and resets the panel's size when the rows shrink (a panel keeps the size it grew to). `UiKit.CollapsibleSection` is the shared folding group (flat header "- CREW" / "+ CREW", state kept per window across rebuilds). Groups: Inventory / Container / You carry (open), Resources (open), Status (open), Crew (n) (folded), Science (folded), Actions (open). The people's trait lines hang under their names; `PartWindowInfoRow` carries a `Section` for the model to say which group a line belongs to.
- **Noise rows.** The "Groups" info row ("Toggle cabin light: Light") is gone from the flight window (the button beside it says the same; the editor still shows groups through `PartGroupLines`).
- **Animation button.** `AnimateGenericDeploy.ButtonLabel` reads `startEventGUIName` while the part is closed and `endEventGUIName` while open (closed is position 0, or 1 when `closedPosition` says so), "Open"/"Close" when the module names none. `actionGUIName` is the label in the action-group editor (`ActionCatalogue`), "Toggle" without one.
- **Notices.** `FlightMessages.Show` sizes the pill to its text (a panel never shrinks by itself: a one-line toast after a three-line one stayed three lines tall). The space centre's and tracking station's notice moved from the bottom centre to the bottom left corner. The flight keeps the top strip: every flight corner holds a panel (status, altitude, signal, manoeuvre; data panel and rail; stage stack) `[H]`. Recovery posts no toast for the funds (the summary window shows them); the log keeps the message.
- **Heat gauge.** `HeatWarning.ShowRatio` is 0.7 (owner design choice; the one place to tune it; red from 0.8). The sim models one temperature per part, so "part or skin" is the part's.
- **Graphics Apply.** `SettingsGraphicsPage` stages display, quality and sun rows as edit functions, shows them at once, and replays them on the stored settings when Apply is pressed (so a setting another screen changed meanwhile is not overwritten); closing the window drops what was not applied. The overlay options and a kept resolution still apply when chosen. The upscaler change now stalls once, at the press (known-bugs keeps the stall).

## File changes

| File | Change |
|---|---|
| `godot/Scripts/Ui/UiKit.cs` | `CollapsibleSection`, `SectionHeaderText` |
| `godot/Scripts/Ui/PartWindow.cs` | scroll area, `FitHeight`, collapsible groups, crew traits under names |
| `sim/Presentation/PartWindowModel.cs` | `Section` on info rows, no "Groups" row |
| `sim/Craft/AnimateGenericDeploy.cs`, `sim/Presentation/PartActions.cs`, `sim/Craft/ActionCatalogue.cs` | button label from the module's event names; action name for the editor |
| `sim/Presentation/HeatWarning.cs` | `ShowRatio` 0.7 |
| `sim/Presentation/DemoFreePlaySession.Funds.cs` | no recovery toast |
| `godot/Scripts/Ui/FlightMessages.cs`, `Hub/HubView.cs`, `Tracking/TrackingStationView.cs` | toast size, corner |
| `godot/Scripts/Ui/SettingsGraphicsPage.cs` | staged rows, Apply |
| harness: `PartWindowCheck`, `EvaCheck`, `SettingsCheck`, `CareerUiCheck.Steps`, `AnimationCheck` | pod and person window pictures and checks; Apply; no recovery toast; 0.7 |
| tests: `AnimateButtonLabel477Tests` (new), `AnimateGenericDeploy193Tests`, `HeatWarningTests` | the label, the threshold |

## Outcome

See the report of the merge: pod window pictures `partwindow-pod-1280.png`, `partwindow-pod-unfolded-1280.png`, `partwindow-pod-1920.png`, `partwindow-pod-unfolded-1920.png`; person window `eva-window.png` at 1280x720 and 1920x1080. At 1280x720 the pod window with every group open is the screen high (scrolls); at 1920x1080 it fits whole.
