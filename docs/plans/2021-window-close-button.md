# Plan 2021: a close X on every window's title bar

**Branch:** `2021-window-close-button`, on `origin/main`. Owner request (2026-11-24): every window gets a small X at the top right of its title bar, so a window can be closed without going back to the rail or the menu button that opened it.

## What the player gets

- **One X, drawn as a cross.** `UiKit.DrawCross` (next to `DrawEye` and `DrawArrow`) draws it; `UiKit.CloseButton(tooltip)` builds the button: named `Close`, the title button's size, tooltip `#PERI_l4_ui_close` ("Close"), no text. It brightens on hover.
- **The X does what the window's close path does.** A kit title bar (`UiKit.TitleBar`) hides the window, which is what Escape does for the windows that close on it. A window whose close is an event of its own (the transfer and contract dialogs, the part window, the recovery summary, the science dialog, the settings and debug windows) runs that event. A rail or hub button that shows the window as open follows its visibility, so it goes dark when the X closes it (see "Toggle state" below).
- **`UiKit.TitleBar(window, title, out close, onClose, extra...)`** is the new overload: `onClose` replaces the default hide. The old signature still works and hides the window.

## Windows and how each got the X

Kit title bar, X from `TitleBar` (the window already had one; it was a text "X", now a drawn cross):
- `AdministrationWindow`, `AstronautComplexWindow`, `FacilityInfoPanel`, `KalWindow`, `MissionControlWindow`, `ScanMapWindow`, `ScanSmallMapWindow`, `ScanInstrumentsPanel`, `ScienceArchiveWindow`, `TechTreeWindow`, `UpdateChannelPicker`: default close (hide).
- `ContractDialogWindow`, `CrewTransferWindow`, `ResourceTransferWindow`: `TitleBar` with `onClose` = their existing `Finished` event.

Had a heading but no title bar; moved to the kit (heading text kept, X added):
- `CrewPanel` (flight crew), `ContractsWindow` (flight tracker and hub contracts), `MessagesWindow` (flight and hub inbox), `OverlaysPanel`, `TransferPanel`, `VesselsPanel`: default close.
- `ResourcesPanel`: `TitleBar` with the scope button as its extra control, between the heading and the X.
- `EditorCrewWindow` (editor): `TitleBar` on its movable panel, `onClose` = its own `Close()` (the editor's close path).
- `ManoeuvrePanel`: its header row (previous, title, next) gets the X at the end; it hides the panel, and the flight's CancelDrag runs from the visibility hook.

Own title bar; the X is now `UiKit.CloseButton` (a drawn cross) and keeps its own close event:
- `PartWindow` (`CloseRequested`; the X keeps its place among the pin button and the title).
- `RecoverySummaryWindow` (`Closed`).
- `ScienceDialog` (`Dismiss`).
- `DebugWindow` (`CloseRequested`; was a "Close" text button in its header).
- `SettingsWindow` (`CloseRequested`; was a "Close" text button in its header, not a draggable panel).

Already the kit's `AlarmClockWindow` (mod head): the kit title bar, default close. Mod tool windows (`ModToolWindows`) use it too.

Not closable with a title bar, by design: modal dialogs with their own choice or cancel and no title bar of their own: `ConfirmDialog`, `RenameDialog`, `SaveAsDialog`, `FlagPicker`, `CraftPicker`, `SubassemblyDialog`, `PauseMenu`, `StartMenu`, `ModChoiceDialog`, `PathPicker`, `FlightReportView`, `UpdateDialog`, `LoadingScreen`. They are `UiKit.Panel`, not movable windows; none was changed.

## Toggle state

- **Flight (`Hud.cs`):** `FollowRail(panel, railId)` connects each rail tool window's `VisibilityChanged` to `ToolRail.SetOpen`, and re-places the panels. Covered: crew, resources, overlays, vessels, transfer, messages, scan map, scan small map, scan instruments, contracts, manoeuvre, and each mod tool window (its key is its rail id).
- **Hub (`HubView.cs`):** the message and contracts buttons follow their windows' `VisibilityChanged` (the other hub windows have no toggle button; they open from a facility).

## Harness

`-harness career-ui` (`godot/Scripts/Harness/Boot/CareerUiCheck.cs`, `CareerUiCheck.Steps.cs`): every career window checked for an X that is a drawn `Close` button inside its `TitleBar`, at the top right; the X is clicked (a real click, `FlowCheckInput.Click`), and the window closes. The Escape windows keep Escape. Two new windows (Messages and Contracts, hub rail) check that the rail button is lit while the window is open, and dark after the X closes it. `harness-career-ui.json` carries `closeInTitleBar`, `closeTopRight` and `closeDrawn` per window.

Not covered by the harness: the flight rail (`FollowRail`) and the title bars of the flight windows. They compile and follow the same visibility path, but no scenario closed them by X.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- `-harness career-ui` on the changed build: `scenario passed`, `failures: []`. Before and after pictures: `career-ui-mission-control-1152x648.png` (baseline text X, changed drawn cross).
