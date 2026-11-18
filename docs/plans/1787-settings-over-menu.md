# 1787: the settings window stays under the main menu's Change install folder

**Status:** done in the branch; the harness picture is not taken (see Outcome).

## Problem

The owner's report: in Settings > General, Change install folder, pick a folder, press "Use this folder". Afterwards the main
menu is drawn on top of the Settings window: both are visible and overlap.

## Cause

`BootFlow.OpenMenuSettings` adds the menu's settings window to the flow's `CanvasLayer` and keeps it in `_menuSettings`.
The window's General page calls `ShowPicker(_installRoot)` directly. `ShowPicker` runs `ClearScreen`, which removes and frees
only the current screen (the menu), so `_menuSettings` stays in the layer. The picker is added after it, and on confirm
`Route` → `ShowMenu` adds a new menu after it too. Children drawn later are on top, so the menu lands over the window that
was opened first. The stale `_menuSettings` also stays set, so Settings cannot be opened again from the new menu either.

The menu's own Change install folder button takes the same `ShowPicker` route, so it had the same problem when a settings
window was open at the time (it is not reachable from the menu with the window open, but the rule is the same).

## Fix

- `BootFlow.ClearScreen` closes the menu's settings window (`CloseMenuSettings`) before it replaces the screen. Any screen
  that replaces the menu (the picker, a menu rebuilt after it, a flight starting) therefore ends the window opened over it.
  A modal window stays with the menu it was opened from.
- The window's own close and `CloseMenuSettings` share one path (remove from the layer, free, clear `_menuSettings`).

The intent of the code is the one chosen here: the settings window belongs to the menu, and leaving the menu for the picker
ends it. The player returns to a plain menu.

## Harness

`settings-menu` (`SettingsMenuCheck`) gained steps after the reopened-window check:

1. Change install folder in the settings window's General page shows the picker, and the window is gone.
2. Use this folder returns to the start menu; no `SettingsWindow` is left in the scene tree. Screenshot `settings-menu-after-picker.png`.
3. The menu's own Change install folder button shows the picker; Use this folder returns to the menu with no settings window.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: see Outcome for the warning count.
- Quick tier of `Periapsis.sln`: see Outcome.
- Harness `settings-menu`: written, not run. The engine binary (`GODOT_BIN`) is not set in this worktree, and locating it
  would mean searching outside the repository, which AGENTS.md forbids.

## Outcome

- Code: `godot/Scripts/Boot/BootFlow.cs` (`ClearScreen`, `OpenMenuSettings`, new `CloseMenuSettings`).
- Harness: `godot/Scripts/Harness/Hub/SettingsMenuCheck.cs` (the three steps above).
- Not verified in the running game: the harness picture of the flow after "Use this folder" (`C:\tmp\setz-shots`) was not
  taken. The owner or a run with `GODOT_BIN` should run `-harness settings-menu` with `-install <install>` and check that
  `settings-menu-after-picker.png` shows the start menu with no window behind it.
