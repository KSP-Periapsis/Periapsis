# Plan 2163: modded start-up log, items 3, 6 and 8 (file paths, quit order, doubled database walk)

Branch `2163-modded-log-urls-paths`. Not pushed. From `docs/plans/backlog/modded-startup-log-clean.md` (rows 3, 6, 8 deleted there).

**Fixes:** the known-bugs entry "Kerbal Changelog: its settings save throws "path cannot be empty" when the menu's addons end" (deleted).

## Problem

1. Kerbal Changelog's save on quit threw "The value cannot be an empty string (Parameter 'path')": a config the database gives by type has a `UrlFile`
   known by its url alone, and its `fullPath` was `""`, so `SaveConfigs` called `ConfigNode.Save("")`.
2. KSPTextureLoader logged "TextureLoader was destroyed! This should never happen." at quit. Its `OnDestroy` tests an `isQuitting` flag that only its
   `OnApplicationQuit` sets (IL read with `docs/analysis-tools/modil`). Unity sends `OnApplicationQuit` to every object before `OnDisable` and `OnDestroy`;
   the host's `DisableAll` sent the last two only. Not a destroyed `DontDestroyOnLoad` object, not a scene change: only the quit order.
3. ReStock logged each "No files found matching url ..." line twice (22 lines). `UrlDir.AllFiles` on the root walked the root's marker child (the alias that
   lists the root's own folders, plans 1653 and 2018) and then the real folders again, so every file of a walk from the root came twice and ReStock read
   each of its list files twice.

## Change

- `UrlFile.fullPath` of a file known by url is the mods' root (`ModWriteOverlay.ModsRootOr`, the run's overlay for a protected install, so a mod's save
  never reaches the install), `GameData`, the url and `.cfg`. `SaveConfigs` does nothing for a file with no place on disk.
- `EngineRuntime.DisableAll` sends `OnApplicationQuit` to every started object first.
- `UrlDir.AllFiles` and `AllDirectories` skip the marker child when walked from a non-marker folder; walked from the marker itself they list the folders once.

Tests (`modhost/Tests/GameDatabaseFilesTests.cs`, no install, temp folders only): the full path and a save that writes there; no path, no write, no throw;
`OnApplicationQuit`, `OnDisable`, `OnDestroy` in that order; a walk of the root lists each file and folder once and the marker lists them once.

## Outcome

Harness `pad-idle`, standard `-mods` list, `PERIAPSIS_MODHOST_NATIVE=1`, quality 0, on a copy of the modded install (the harness protects its install with an
overlay as well), build of this branch, one run before the walk and quit-order changes and one after:

| line in `godot.log` | before | after |
|---|---|---|
| `[Restock] No files found matching url ...` | 22 | 11 |
| `TextureLoader was destroyed!` | 1 | 0 |
| Changelog `The value cannot be an empty string` | 0 (path change already in) | 0 |

The settings file the mod saved at quit is in the run's overlay (`saves-mod-overlay/GameData/KerbalChangelog/KerbalChangelogSettings.cfg`); the copy's own
file kept its date. Before the path change the error was logged once a run (plan 2161's Outcome).

**Kept, the original prints them too (11 lines).** The urls are the entries of `Mk2Expansion/M2X.restockwhitelist` (7 textures of old stock part folders such
as `Squad/Parts/Engine/solidBoosterRT-10/model000.dds`) and of `ReStock/Restock.restockblacklist` (4 `Squad/zDeprecated/Parts/...` folders named without the
`_v1` suffix the install's folders have). None of those files or folders exists on disk in this install (checked with `ls`), and the original builds its
database from the disk, so it lists none of them and ReStock reports them there as well. The host omits nothing: its `UrlDir` lists every file of
`Squad` and `Squad/zDeprecated` (ReStock found its other 170 stock urls). No original log with these mods exists in the install to compare with.
