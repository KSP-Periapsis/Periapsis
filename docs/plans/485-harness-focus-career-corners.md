# 485-harness-focus-career-corners.md - harness window focus, career bar and cost line to the corners, goo button label

**Status:** DONE (2026-10-22). Branch `485-harness-focus-cost-line`.
**Fixes:** the owner's reports of harness windows not kept out of the way, of the editor cost line and the career bar sitting in the middle, and of the Mystery Goo button reading "autoLOC_502050". The known-bugs entries "Harness windows may come to the front again" and "Editor cost line sits in the middle of the view" were still on `main` when plan 485 merged (it did not touch the file); plan 501 deleted both as handled here.

## Harness window focus

Measured first: a `pad-idle` run on current `main` code with a sampler (every 0.25 s for the whole run: is the window the active one, is it topmost, how many windows are below it) gave 0 of 110 samples active and 0 topmost, window mode Windowed, NoFocus flag set. On this machine (Windows, `bottom` mode) nothing was found taking the focus. What the code allowed: `DisplayApplier.Apply` (run at start, on every settings change and when the map view opens) could restore a window that the `minimize` mode (macOS/Linux) keeps minimised, because the settings ask for Windowed, and `ApplyWindowSize`, the `PERIAPSIS_WINDOW_SIZE` path and `-tour-size` resize or move the window with nothing putting the background state back until the next 0.5 s tick.

Change: `BackgroundWindow.Reapply()` (no focus flag, not always-on-top, bottom of the z-order or minimised again, never activates) runs at the end of `DisplayApplier.Apply`, after `ApplyWindowSize` and after the `PERIAPSIS_WINDOW_SIZE` move; `Apply` no longer restores a minimised background window to Windowed; the keeper timer runs every 0.25 s. `backgroundWindow` in the harness JSON reports the mode, the window mode, the NoFocus and AlwaysOnTop flags, foreground and topmost now, the windows below it (min and max over the run) and `foregroundSamples`/`topmostSamples` (both 0 is the pass).

## Corners

- The editor's craft summary (parts, dry mass, cost, launch charge) is a pill in the top left corner (`EditorTopBar.SetStats`), the career bar a pill in the top right, both under the title bar and above the catalogue and staging columns (`EditorCatalogueTop`/`EditorStagingTop` 62 -> 136). The line of hints stays at the bottom and shows only while it has text. `StatusText` still reads both.
- The space centre's career bar is the top right corner; the message rail and the inbox sit under it.
- The flight shows no career bar (the `Hud` bar is never polled and stays hidden). The tracking station has no career bar.
- Checks: `CareerUiCheck` (bar at the right corner in the hub, none in the flight), `ScienceCheck` (the flight HUD shows none).

## Part cfg labels

`startEventGUIName`, `endEventGUIName` and `actionGUIName` are `#autoLOC_` keys in the install. `LocalizationDictionary.Ambient` (set when a game's data is read) and `LocalizationDictionary.GuiText` resolve a key where the label is read (`AnimateGenericDeploy.ButtonLabel`/`ActionLabel`); a key the dictionary lacks gives the neutral fallback, never the raw key. `GuiNameLocalization485Tests` resolves a key, and over every install part (Squad, Making History, Serenity) checks no button, action or action-group label contains "autoLOC". `-harness partwindow` with a craft that has a goo (`Science Jr.craft`) opens the goo window and checks its labels (`partwindow-goo.png`: "Deploy", "Observe Mystery Goo").
