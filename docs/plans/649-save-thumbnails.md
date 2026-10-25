# 649 Save thumbnails

**Owner request (2026-10-24):** when saving a game, also save the current view as a thumbnail the load screens show. Craft saves first.

## Design

- **Craft:** `Ships/@thumbs/<VAB|SPH>/<craft file name>.png`, the install's own convention (the shipped install has `Ships/@thumbs/VAB/Agena 1.png`), so one function (`CraftThumbnails.PathFor`, `CraftListEntry.ThumbnailPath`) finds both the game's and the install's pictures. The editor's Save draws the craft from the camera's direction, framed to hold all parts.
- **Game save:** `<save point>.png` beside the `.sfs` (`GameFolder.SavePointThumbnailPath`). Written by F5, the pause menu's Save as, and the interval/pause-menu autosave (not by quit or main menu, where the scene is torn down at once). A new write of a save point deletes the old picture first (it shows another moment); deleting a save point deletes it.
- **No interface, no flicker, no hitch:** `ThumbnailCapture` renders the main viewport's 3D world a second time into a 320-wide `SubViewport` through a copy of the camera; the read-back is the one frame's work and the PNG encode and file write run on a worker (temp file, then rename).
- **Shown:** the craft picker (a 96 x 54 picture in each row, loaded when its tab is first shown), the start menu's save point list (128 px wide button icon).

## Outcome

- `editor` harness: Save wrote a 320 x 180 picture with 12+ colours; the craft list entry finds it; the picker shows it (`editor-craft-list-thumbnails.png`).
- `quicksave` harness: F5 wrote `quicksave.png` 320 x 180 beside the `.sfs`, readable as a texture after the reload.
- Unit tests: `CraftListTests` (path rule), `GameFolderTests` (beside the sfs, deleted with it, stale one removed on rewrite).
