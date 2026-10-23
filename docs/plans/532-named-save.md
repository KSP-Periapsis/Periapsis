# 532 - Named save from the pause menu

**Request (owner, 2026-10-23):** the Save button of the pause menu should be able to drop down a named save.

## Design

- The plain Save stays. An arrow button beside it opens a small modal (`SaveAsDialog`, kit style): a name box, the name as it will be written, Save and Cancel. Enter saves, Escape cancels.
- A named save is a separate save point of the active game: `<game>/<name>.sfs` plus the sidecar and camera files, written by the same `FlightSavePoint.Write` the quicksave uses. The Load page already lists every save point of a game and enters it, so a named save shows up there with no change.
- `SavePointNames.Sanitize` (sim) makes the typed text a safe file name: separators and characters a file name cannot hold become `_`, white space runs one space, ends trimmed of spaces and dots, 48 characters at most, Windows device names (`CON`, `NUL`, ...) get a leading `_`; empty when nothing is left. `persistent` and `quicksave` stay reserved (refused with a line in the box).
- A name that already exists asks "Overwrite save?" first; Cancel leaves the file and the box.
- The pause menu's Save entry now shows in flight too (it was hub only), so the arrow has a Save to sit beside; it writes the autosave save point as the hub's does.

## Files

`sim/Save/SavePointNames.cs`, `sim/Presentation/FlightSaveService.cs` (`NamedSave`), `godot/Scripts/Ui/SaveAsDialog.cs`, `PauseMenu.cs`, `godot/Scripts/Hub/Boot.Hub.cs`, `godot/Scripts/Boot/QuickSave.cs`, the `pause` harness (`PauseCheck.cs`), `tests/Periapsis.Sim.Tests/NamedSave532Tests.cs`.

## Outcome

- `NamedSave532Tests`: 16 pass (sanitising table, length cap, file path and listing, round trip of the flight state text and UT, reserved or empty names refused and nothing written, skipped without game or session).
- `-harness pause` (temp saves, low quality, silent): passed. The arrow opens the box, the preview reads `Written as Before_ the burn.sfs`, Save writes `Before_ the burn.sfs` and lists it, a second save under the name asks, Cancel leaves the file's time, Overwrite changes it, `quicksave` keeps the box open, and after the main menu the Load page lists the name and loading it resumes at the saved UT. Screenshots `pause-save-as.png`, `pause-save-as-overwrite.png`, `pause-named-loaded.png`.
