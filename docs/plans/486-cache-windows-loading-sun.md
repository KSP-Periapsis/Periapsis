# 486-cache-windows-loading-sun.md - Cache page, window stacking, loading screen reveal, the sun's disc

**Status:** DONE (2026-10-22). Branch `486-cache-windows-loading-sun`.
**Fixes:** the known-bugs entries "Settings Cache page is very slow to show its information" (with its two sub-items, the rows that do not add up and the pause menu showing through Settings), "Editor loading screen goes away before the editor has finished loading" and "The sun is drawn many times too large in space; it should match its angular size" (all deleted).

## Cache page

- **Slow:** `SettingsCachePage.Refresh` ran `CacheManager.GetStatistics` on the frame: nine walks of the tree (one per category plus the whole root, each file opened through a new `FileInfo`) over 62,419 files. `GetStatistics` now walks the tree once (`EnumerateFiles` hands back the length with the name) and files each file under the category its folder names; the page runs it, and Clear cache, on a worker thread and shows "measuring..." until the numbers arrive (`IsMeasuring`; a newer call supersedes an older one).
- **Rows:** the page had no row for `terrain/` (61,200 chunk files) or for root files and unknown folders (`shaders/`). Rows are now Meshes, Textures, Terrain, Previews, Index, Other and Total; Total is the sum, so they add up by construction (`CacheManagerTests.GetStatistics_NamedRowsAndOtherAddUpToTheTotal_WithTerrainItsOwnRow`, and the `settings` harness checks it on the page).
- **Can the terrain folder shrink:** yes in principle (one file per tile is 4,392 bytes charged as two 4 KiB units; packing a level's tiles into one file would take the count from 61,200 to a few hundred and the size by about a third). Not done: only the Unity head writes `terrain/` (this head does not write its conversions to the shared cache yet) and Unity is frozen (ADR-017), the size cap (500 MB) already bounds it, and the page no longer pays for the count.

## Windows opened from windows

`UiKit.HideOpenerWhileOpen(opener, child)` hides the window that opened another and shows it again when the new one leaves the tree; the panels stay translucent (owner decision). Used for Settings opened from the pause menu and for the pause menu's recover confirm. The `settings` harness (verify phase) checks the pause menu is hidden under Settings and back after Close.

## Loading screen reveal

Measured with `-harness loading` (Low quality, 1280x720) on origin/main with the new `reveal-<load>` report: the editor's screen went with the bar at 0.907 (the room built, 65 part pictures still to be drawn); a launch's went at 0.527. Both came from `Boot.WatchTransition` ending the screen as soon as its ready function said so, while the bar still eased toward its target. Now:

- the editor is ready when the interior is drawn and the catalogue's first page has its pictures (`VesselEditor.FirstFrameReady`), and the bar follows those steps ("Building the hangar", "Drawing the part pictures (13 of 69)"; `LoadProgress`, passed to `BeginTransition` as `progress`);
- every transition (editor, launch) and the flight/hub load (`Boot.WatchReady`) keeps the screen until the scene has been ready for two frames and the bar has reached its end.

After: the editor's screen goes at a bar of 1.00 with 0 pictures pending, the launch's at 0.994, the hub and saved-game loads at 0.986 (unchanged; they ended at the bar already). `-harness loading` now fails a screen that goes under 0.98 and an editor revealed with its room or pictures unfinished. Going to the tracking station or back to the space centre has no loading screen (a few ms of work on nodes that already exist), so there is no early reveal there.

## The sun

Cause: the flight camera's far plane is 1e9 m and the star is 13.6e9 m from the home body, so the star's sphere was clipped and the flight view had no sun at all (`PERIAPSIS_ATMO_AT_SUN=1 -harness atmosphere` aimed at the star: nothing but stars, before). The map draws the star's sphere at its true scaled size (its floor of 0.6 % of the distance is below the true 2.2 degrees), so it was not too large there either; the white glow the owner saw was not reproduced on current main in either view.

Fix: the sun is a disc in the starfield sky shader (`AtmosphereShaders.Stars`, `AtmosphereNodes.UpdateSunDisc`), at `asin(R/d)` from the star's body data and the camera (2.0 degrees across from the home body's orbit height measured at 1280x720: 24 px at 12 px per degree, against the expected 26 px), coloured by the air it shines through (`Sunlight`) and raised by the starfield's exposure factor so the disc stays bright by day, with a separate faint glare of 14 % that falls off over a few radii and has no edge. Off in the map (which draws the sphere) and while the camera is inside the star.

## Files

`data/Cache/CacheManager.cs`, `tests/Periapsis.Data.Tests/CacheManagerTests.cs`, `godot/Scripts/Ui/SettingsCachePage.cs`, `godot/Scripts/Ui/UiKit.cs`, `godot/Scripts/Hub/Boot.Hub.cs`, `godot/Scripts/Boot.Loading.cs`, `godot/Scripts/Boot.cs`, `godot/Scripts/Editor/VesselEditor.cs`, `godot/Scripts/AtmosphereShaders.cs`, `godot/Scripts/AtmosphereNodes.cs`, `godot/Scripts/AtmosphereCheck.cs`, `godot/Scripts/Boot/LoadingCheck.cs`, `godot/Scripts/Hub/SettingsCheck.cs`, `godot/README.md`, `docs/plans/known-bugs.md`.
