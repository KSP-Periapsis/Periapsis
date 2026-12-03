# Plan 2024: mod toolbar buttons, lifecycle and saved state (native mod host)

**Scope:** the native mod host (`modhost/`, `godot/Scripts/Ui/ToolRail.cs`, `Boot`), owner bugs (a) to (e) reported on the full mod list.
Each fix is for every mod, not only the one named. Mod sources were read as IL metadata only (`docs/analysis-tools/modil`, with a new
`--attrs` mode for custom attributes); no decompiled source was used. The mod named in each item is Kerbal Changelog (`KerbalChangelog.dll`),
Kerbal Engineer (`KerbalEngineer.dll`) for (e).

Test setup: `<install>` = the owner's read-only mod test copy (`KSP-modtest`), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` =
the standard list (`modhost/README.md`, 58 folders and 2 DLLs), `--max-fps 30`, `--audio-driver Dummy`, `--log-file` per run, fresh folders under the
run root (removed at the end).

## Status at a glance

| Item | Owner symptom | Result |
|---|---|---|
| (a) | second rail click does not close the Changelog window | **Not fixed.** The mod itself turns its button off inside its open callback (see below). Needs an owner decision |
| (b) | "3 mods updated" every start | **Fixed in the second pass.** The save reaches disk and the next start reads it (`changelogOpenAtStart` false on the restart, run E) |
| (c) | every editor/space centre round trip adds a Changelog button | **Fixed.** Counts stay at 1 across three round trips; the flight has none |
| (d) | exit to main menu opens the Changelog window | **Fixed** for the menu return (`changelogOpenAtMenu` false). The start-of-run window is still open (item b) |
| (e) | "buildAppLauncher" with no icon, clicks do nothing | **Cause found, icon not fixed:** the bundle format is not read. The press does reach the mod in the harness |

## Causes and changes

### (b) saved "already seen" state

Kerbal Changelog keeps its seen versions in `KerbalChangelogSettings.cfg` beside its own GameData folder. It writes them in
`ChangelogAddonMainMenu.OnDisable` (`ChangelogSettings.Save`), and nowhere else.

Causes, in the order they were met:

1. `UrlFile.SaveConfigs` and `UrlDir.UrlConfig(UrlFile, ConfigNode)` were missing from the stand-ins. The save threw
   `MissingMethodException: Method not found: 'Void UrlConfig..ctor(UrlFile, ConfigNode)'` and nothing was written (run log, first run).
   Added: `UrlFile.SaveConfigs()` writes the file's nodes to `fullPath` (`modhost/Stubs/Assembly-CSharp/Loader.cs`); `UrlConfig(UrlFile, ConfigNode)`.
2. The game never disabled its objects at quit. Unity calls `OnDisable` on every enabled object when the application quits; the host did not, so the
   main menu addon's save never ran. Added `EngineRuntime.DisableAll()`, `NativeModuleProvider.QuitMods()` and a call from `Boot._ExitTree`
   (`godot/Scripts/Hub/Boot.Hub.cs`).
3. A persistent overlay (`-saves` with `-mod-overlay` after it, the harness's protected install) was re-seeded from the corpus on every start with
   `File.Copy(..., overwrite: true)`. Seeding now copies only when the overlay has no file or the corpus file is newer, and gives the copy the corpus
   file's write time (`ModWriteOverlay.CopyIfNewer`). A normal (non-harness) run writes to the install folder directly: the overlay is used only for a
   protected install (`PERIAPSIS_MOD_CORPUS` or a harness `-install`), so that is where a run's writes land.

After the change the file exists and holds the three mods with changelog nodes (`Click Through Blocker`, `Kerbal Changelog`, `ROUtils`), with their
seen versions (run A, `<overlay>/GameData/KerbalChangelog/KerbalChangelogSettings.cfg`).

**Still open:** on the second start the mod still creates its window (`changelogOpenAtStart` true in run B2, same overlay). The file is read (no load
exception in the log), and `ChangelogAddonMainMenu.Start` raised nothing. The step from the loaded `versionsSeen` to the `alreadySeen` flag of each
changelog is not yet traced (`Changelog.alreadySeen` is set in a method other than the constructor; IL in `KerbalChangelog.dll`). This is the next step
for (b).

### (c) one button per mod button, and (d) once addons

- Destroying an enabled behaviour sent only `OnDestroy`; Unity sends `OnDisable` first. The mod's `OnDisable` is what unsubscribes its ready/destroyed
  events and removes its button. `EngineRuntime.DestroyNow` now sends `OnDisable` before `OnDestroy` when the behaviour was started and enabled.
- Kerbal Changelog's `OnDisable` reads its `launcher` field first, without a null check. When the addon never added its button (the launcher is null),
  the mod throws there and never reaches its unsubscribe lines, so the destroyed addon stayed subscribed to the toolbar's ready event and added a
  second button in the next scene (run 1, flight: two Changelog buttons, `toolbar/1` and `toolbar/2`). Contained in `ApplicationLauncher.AddModApplication`:
  a destroyed mod object gets an unlisted button and never a listed one. The mod's own `NullReferenceException` in `OnDisable` is still logged (two lines per run).
- Equal callbacks are one button: `AddModApplication` returns the existing button when its `onTrue` delegate is already on the toolbar (the kept-button path
  already did this for kept buttons).
- The main menu addon (`KSPAddon` once=true, `KSPAddon::.ctor` blob `0x0002`, `once` = 1, read with `modil --attrs`) was started at boot with a menu-only
  once set, and again on every return to the menu with the session set. So the return started every once addon again, and the menu's addon
  opened its window again. The boot path now uses the session set and keeps once addons across scenes (`NativeModuleProvider.KeepOnceAddons`).
  Plan 1652's double-copy guard is kept (one session set).

Measured (harness, `-mods-button-lifecycle`, runs A and B2):

| Stage | Changelog buttons before (run 1) | after (run A) |
|---|---|---|
| space centre, round 0 | 1 | 1 |
| editor (3 round trips, each way) | 1 | 1 (`countsStable` true) |
| flight | **2** | **0** (the mod's scene flag is space centre only) |
| main menu return | not measured before the change | `changelogOpenAtMenu` false (runs A and B2) |

### (e) KerbalEngineer's editor button: no icon

The button is `KerbalEngineer.Editor.BuildAppLauncher` (the label is its class name's last segment; the picture is missing, so the rail shows the
label). Its icon comes from `AssetBundleLoader.Images`, `LoadAsset<Texture2D>("app-launcher-icon")`, and the bundle file is not read:
`Failed to read asset bundle .../AssetBundles/images: serialized file version 15 not handled (17 to 21 are)`. The `prefabs` bundle fails the same way.
So the icon is null (`pictureName` empty, `iconLoaded` false in the report). This is a format gap in the asset reader, not a toolbar fault; a fix means
reading version-15 serialized files (`sim`/`data` asset reader), which is a plan of its own.

Clicks: the harness press reaches the mod (state on after the first press, off after the second, `reached` true in every editor and flight row). The
visible effect is `BuildAdvanced.Visible`, which is not in the window model, so the harness cannot see it. The owner's "does nothing" was not reproduced
in the harness; with the bundle missing, the rail shows no picture, which may be what was seen.

### (a) rail toggle-off

- The rail's press (`ToolbarPress` → `ApplicationLauncherButton.Press`) toggles on `IsOn`: off → `onTrue`, on → `onFalse`. For mods that keep their button
  on (MechJeb, Dynamic Battery Storage, FAR, SCANsat: `reached` true in the harness) a second click reaches `onFalse`.
- Kerbal Changelog does not work that way. `onAppLaunchToggleOn` (its `onTrue`) ends with `launcher.SetFalse(true)` (IL, `callvirt SetFalse`, `ldc.i4.1`), and
  its `onFalse` is null (`ldnull` in `AddModApplication`). So its button is off as soon as the window opens, the rail can never show it on, and the next
  click is a new `onTrue`, which replaces the controller (the window stays open). The window's Close does the only close; the mod never calls the button
  when it closes.
- Making that second click close the window would mean the host keeps the button on while the mod's window is open. That is a deviation from the
  stock toolbar, which the mod does not use (MechJeb's plan, 1985, shows the stock model). **Not done. Owner decision needed.**
- The rail's state already follows the mod's own `SetTrue`/`SetFalse` (`ToolbarButtons().On`), so a mod that closes its window and turns its button off
  is shown off.

## Harness

`editor-part-mods -mods-button-lifecycle` (`godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs`, dispatched from `EditorCheck.PartMods.cs`):

- from the hub: each mod button of the provider (toolbar list) and of the visible tool rails (`ToolRail.ExternalButtons`) with its picture state;
  each press checked on, then off (`on` states, mod window counts per namespace, `reached`);
- the editor; then three round trips space centre → editor and back (`countsStable`);
- the flight (launch of the Kerbal X from the editor);
- the main menu (pause → save and go to the main menu); `changelogOpenAtStart`, `changelogOpenAtMenu`.

Two launches on one `-saves` folder check the restart. Run B2 used a copy of run A's overlay beside a fresh saves folder: the harness's start-menu
automation creates a new game and stalls when the game name already exists (a limitation of the menu automation, not of the mod host).

Known limitations of the scenario: the press test leaves the SCANsat window open, which covers the rail in the space-centre frame; `reached` is recorded,
not asserted (so Kerbal Changelog's `reached: false` does not fail the run); the flight rail is read but not photographed with the mods' windows closed.

Pictures (`<scratchpad>`): `p2024-runA-mod-buttons-{space-centre,editor,flight,main-menu}.png` and the same for run B.

## Verification

- Build: `godot/Periapsis.Godot.csproj` builds clean (no errors, no warnings) after each change.
- Harness: run A `scenario passed` (fresh saves); run B2 `scenario passed` (restart, copied overlay). `countsStable` true in both runs.
- Quick tier: `Periapsis.Data.Tests` 1377 passed, 0 failed; `Periapsis.ModHost.Native.Tests` 448 passed, 8 skipped (install-tier), 0 failed;
  `Periapsis.Sim.Tests` 6222 passed, 1 skipped, 0 failed. Run with `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (two-plus `Passed!` lines: Data, ModHost.Native, Sim).
- Targeted: no install-tier test was run (the install-backed tests need `PERIAPSIS_KSP_INSTALL`; the lifecycle behaviour is covered by the harness runs above).

## Second pass: (b) read-back and the launcher NullReference

**(b) cause.** The mod's window test is `ChangelogController.canShow` → `Changelog.HasUnseen(settings.SeenVersions(modName))` (IL). The seen list is
right in the file. The read was wrong: `NativeModuleProvider.EnsureWorld` builds the config database from the install (`ConfigDatabase.ForInstall`), so a
node a mod writes into the run's overlay (a file the install lacks) was never returned by `GameDatabase.GetConfigs`. In a protected (harness) run the
write went to the overlay and the read came from the corpus, so the second start saw no settings. A normal run writes and reads the install folder,
so it is not affected by this path.

**(b) fix.** `NativeWorld.DatabaseConfigs` also returns the top-level nodes of the GameData files that exist only in the mods' root
(`ModWriteOverlay.ModsRoot`) and not in the install (`WrittenNodes`, parsed with `ConfigParser.ParseFile`, read once per world). Corpus files are
not added, so their patched nodes are not duplicated.

**Launcher NullReference.** The mod's `OnDisable` reads its `launcher` field first. When the addon never added its button, the field is null and the
mod throws before it unsubscribes. `EngineRuntime.PeriapsisBeforeDisable` (set by the provider) gives such a field the host's own unlisted button
before `OnDisable` runs (at a scene end and at quit). Also, `StartScene` tears the toolbar down when it is still `Ready` before the new scene's addons
start. Result: the Changelog `OnDisable` NullReference is gone (run C: 0; was 2 per run). One NullReference remains, from Kopernicus's own
`ToolbarButton.OnDestroy` (a different mod; not in this plan).

**Measured (restart pair, final build):**

| Run | Saves | `changelogOpenAtStart` | `changelogOpenAtMenu` | `countsStable` | Changelog NullReference |
|---|---|---|---|---|---|
| C (fresh, writes the file) | new | true (expected: nothing seen yet) | false | true | 0 |
| E (restart, same overlay) | overlay copied from C | **false** | false | true | 0 |

Run E used a copy of run C's `-saves-mod-overlay` beside a new saves folder (the start-menu automation stalls on an existing game name; see the
harness note). Run D was stopped at the harness's stall guard (first-start load) and is not used. Run E was made with `-harness-stall 600`.

## Not done / next

1. (a) decided by the owner: keep the stock behaviour, no change.
2. (e) reader for version-15 serialized files (asset bundles of older mods): a separate plan.
3. Kopernicus's `ToolbarButton.OnDestroy` NullReference (a different mod).
