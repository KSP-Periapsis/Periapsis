# 060 task — one folder per game

Read `docs/plans/060-per-game-save-folders.md` first for the full architectural context.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9. That means no file-scoped namespaces, no `with` on structs, no raw strings and no
  `global using`.
- After any `sim/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. Do not hand the in-Editor checks back to the
  user.
- **Never delete player data.** Migration moves files, and only on a path the tests cover.

**Read before starting**
- `unity/Assets/Periapsis/Scripts/GameSaveService.cs`, the whole file.
- `sim/Save/GameSave.cs`.
- `unity/Assets/Periapsis/Scripts/WorldState.cs` and `EditorLaunchHandoff.cs`.
- `StartMenuUI.cs`: `NewestResumableSlot`, `OnNewGameConfirm`, `OnOverwriteConfirm`, `CreateAndLaunchNewGame`,
  `RefreshLoadList`, `OnDeleteSaveClicked`, `BuildSaveDisplayText`, `HandOffTo*`.
- `SettingsUI.cs`: `OnSaveGame`, `PerformPendingExit`.
- `DemoFreePlayHost.cs`: `Start` (entry intent, craft resolution, resume block), `AutosaveFlight`,
  `HandleQuicksave`, `HandleQuickload`, `ResolveDockingPairCraftPath`, `ResolveExistingCraftPath`.
- `VesselEditor/EditorSaveLoadUI.cs` and `VesselEditor/EditorLaunchUI.cs`.
- `SpaceCenter/CraftPickerUI.cs`.
- `PeriapsisHarness.cs`: `ListCraft`, `ResolveCraftPath`.
- `DemoFreePlaySession.Create`, for the probe fallback.
- `docs/plans/known-bugs.md`, the two save and craft entries.

### Block 1 — game-folder model (sim)
- [ ] `sim/Save/GameInfo.cs`: the `game.json` model with name, mode, created, last played, last save point
      and format version 3.
- [ ] `sim/Save/GameSave.cs` becomes the save-point sidecar (`<name>.meta.json`). Drop the game name from it,
      bump the version to 3, and correct the doc comment about its root.
- [ ] `sim/Save/GameFolder.cs`, working on a given root directory. It must:
  - create a game (unique slug and `game.json`);
  - enumerate games;
  - list save points newest-first by sidecar write time (only those with an `.sfs`);
  - read and write a save point (`.sfs`, sidecar, `.camera.cfg`);
  - enforce the reserved `persistent` and `quicksave` names;
  - give `Ships/VAB`, `Ships/SPH` and `Editor/` paths;
  - list craft per facility newest-first;
  - delete a save point, and delete a game.
- [ ] `GameFolderTests`: every case in the plan's Verification → Unit → `GameFolder` list. Use temp
      directories.

### Block 2 — migration (sim)
- [ ] `sim/Save/SaveMigration.cs` must follow the plan's §B rules exactly:
  - each v2 slot becomes a game;
  - the global quicksave goes to the game with the newest earlier write, or else to a game named "Quicksave";
  - the shared craft folder is copied into every game, split by header `type` via `CraftDocument`, skipping
    `launch` and `autosave`;
  - if there are craft but no slots, create a game named "Default";
  - move the originals to `_migrated-v2/` and `Craft.migrated/`;
  - a second run changes nothing.
  - Take the saves root and the craft root as arguments. Do not use `Application` paths.
- [ ] `SaveMigrationTests`: the fixture described in the plan, including byte-count equality of the copied
      craft and the second-run no-op.
- [ ] Run the plugin sync.

### Block 3 — Unity service and current game
- [ ] `GameSaveService` delegates to `GameFolder`. The global quicksave slot is gone. `SaveToSlot` becomes
      "save the host into save point X of game G".
- [ ] `WorldState.ActiveGame` and the loaded save point replace `ActiveSaveSlot`. Remove `ActiveSaveSlot` and
      fix every compile error it causes.
- [ ] The resume intent in `EditorLaunchHandoff` carries the game and the save point.
- [ ] Run the migration once in the loading scene before the start menu (confirm the entry point in
      `LoadingSceneManager`), passing `SavesRoot` and `persistentDataPath/Craft`.

### Block 4 — flight host
- [ ] The autosave writes the `persistent` save point of the active game. With no active game it creates a
      "Sandbox" game.
- [ ] F5 writes and F9 reads the active game's `quicksave`. F9 keeps `ActiveGame`.
- [ ] Settings → Save writes a named save point into the active game.
- [ ] A failed resume (missing `.sfs`, empty or unreadable file, or `FromFlightSave` throwing) returns to the
      start menu with a message naming the game and the save point. Suppress the probe fallback for resume
      intents.
- [ ] A launch whose craft path does not resolve goes to the space centre with a message. Keep the probe only
      for a flight entered with no intent.
- [ ] The docking-pair craft resolves from the active game's `Ships/VAB/dock.craft` first.

### Block 5 — editors and craft picker
- [ ] `EditorSaveLoadUI` saves to and lists `<game>/Ships/<facility>/`, newest-first. It sanitises the ship
      name into a file name and prompts before overwriting.
- [ ] Per-facility autosave at `<game>/Editor/autosave-vab.craft` and `autosave-sph.craft`.
- [ ] `EditorLaunchUI` writes `<game>/Editor/launch.craft`, and the autosave copy goes to the facility's
      autosave.
- [ ] `CraftPickerUI` lists `<game>/Ships/VAB/` only.

### Block 6 — start menu
- [ ] The Load list shows games (name, mode, last played, save-point count). Picking one shows its save points.
      Delete is available at both levels through `GameFolder`.
- [ ] Resume loads the newest save point of the game with the latest last-played time. Remove
      `NewestResumableSlot`.
- [ ] New Game creates a game (keeping the overwrite prompt) and sets `ActiveGame`.
- [ ] Show the error message from Block 4 when the menu is returned to after a failed resume.

### Block 7 — harness and verification
- [ ] `PeriapsisHarness`: `ResolveCraftPath` checks the active game's `Ships/VAB` and `Ships/SPH` first and
      keeps the rest of the existing order. `ListCraft` lists the active game. Add new-game and select-game
      helpers for scenarios.
- [ ] Run every row of the plan's in-Editor table. Record what you observed for each row here.
      **Back up `%LOCALAPPDATA%/Periapsis/Saves` and `persistentDataPath/Craft` before the migration row.**
- [ ] The whole sim test suite is green. Report the passed/total count.
- [ ] Mark both entries in `known-bugs.md` as fixed, citing 060.

### Notes
- Grep for `ActiveSaveSlot`, `"Craft"`, `CraftDirectoryName`, `persistentDataPath` and `SavesRoot` when done.
  None of them may still assume the old layout, except the migration and the harness fallbacks.
- The seams to review are paths shared across scenes: editor ↔ flight ↔ menu must agree on the same active
  game. Also review F9 keeping the game, and migration idempotence.
