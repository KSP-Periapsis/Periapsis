# 850 - Pause menu Load: task

Read `850-pause-menu-load.md` first (design, owner decisions, check). Work in your own worktree on branch `850-pause-menu-load-impl` from fresh origin/main. Do not commit; stop before commit.

## Steps

1. `sim/Save/GameFolder.cs`: `autosave-1`, `autosave-2` into `ReservedNames`; `RotateAutosaves(slug)` moving every companion file (`.sfs`, `.meta.json`, `.camera.cfg`, `.career.snap`, `.messages.snap`, `.png`) `autosave-1` -> `autosave-2`, `persistent` -> `autosave-1` (oldest dropped, missing files skipped, `DeleteSavePoint` also covers the new names). Call it from `FlightSaveService.Autosave` before `persistent` is written (not for a second write within 1 s). Tests in `tests/Periapsis.Sim.Tests` (a topic-named class, no plan number in the name).
2. `godot/Scripts/Ui/SavePointList.cs` (licence header): shared row building moved out of `StartMenu.SelectGame` (label rule: persistent "Autosave", `autosave-1` "Autosave 2", `autosave-2` "Autosave 3", quicksave "Quicksave", else the name; scene from `ReadSavePointWorldMode`; thumbnail; `Describe`). `StartMenu` calls it; `ListedSavePoints`, `ListedSavePointPictures`, `Load` keep working.
3. `PauseMenuActions.Load` (`Action<string>?`), Load entry after Save as in `PauseMenu`, list page with Back; quicksave row disabled when `AllowQuickload` is false. Hidden when the flight belongs to no game.
4. `QuickSave.LastSavedUt`; prompt (Load / Cancel only) when UT is more than 1 s past it or nothing saved; none when loading the point just written.
5. `BootRequest.RewindCareer` (default false); set by the menu's Load and F9; `Boot.cs` restores when it is set or the point is not `persistent`. Continue and the start-menu list leave it false.
6. Extend `PauseCheck` (the `pause` scenario) with the Load stage in the plan's "Check by numbers" plus the owner-decision additions; numbers and denominators in the JSON, no screenshots.

## Rules

Quick tier plus targeted tests (`GameFolder`, autosave, `PauseCheck`, start menu); build `sim/` (net8.0) and `godot/`, 0 new warnings; harness with temp `-saves`/`-content-settings`/`-game-settings`, `--audio-driver Dummy --max-fps 30`, low quality, never `-foreground`. Update `docs/plans/known-bugs.md` only if you defer something. Report which tests and scenarios ran and the numbers.
