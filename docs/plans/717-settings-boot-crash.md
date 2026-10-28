# Plan 717: a settings folder crashed the boot

## Problem
A Godot `-harness pad-idle` run with `PERIAPSIS_QUALITY=0` and a fresh temp `-game-settings` folder crashed in
`SettingsService.Update` (called from `BootFlow._Ready`); another run with the same setup hung. Without
`PERIAPSIS_QUALITY` it exited 0.

## Cause
`-game-settings` (and `PERIAPSIS_GAME_SETTINGS`) name a file. Given a folder that already exists, `GameSettingsStore.Save`
wrote `<folder>.tmp` and then `File.Move`d it onto the folder: `IOException: Cannot create a file when that file already
exists`. Boot saves settings only when something sets them (`PERIAPSIS_QUALITY`, `PERIAPSIS_UPSCALER`, a machine-default
quality outside a harness), so the same setup without the variable never wrote. The exception left `BootFlow._Ready`
half-run, so the harness never started and the run sat until its timeout: the hang is the same cause (reproduced: crash
log, then exit 124). A folder that did not exist yet was simply used as the file name, which is why only a pre-made
temp folder failed.

## Fix
`GameSettingsStore.ResolveSettingsPath` treats an existing folder, or a name ending in a path separator, as the folder
holding `settings.json` (`FileName`). Test: `ResolveSettingsPath_Folder_MeansTheFileInsideIt_AndSaveWorks`.

## Outcome
Same repro (pre-made `-game-settings` folder, `PERIAPSIS_GAME_SETTINGS` the same, `PERIAPSIS_QUALITY=0`, `-harness pad-idle`):
before, IOException and a hang (timeout 124); after, exit 0 and `settings.json` written inside the folder.
