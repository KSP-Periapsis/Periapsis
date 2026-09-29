# 060-per-game-save-folders.md — One folder per game, holding everything it owns

**Status:** IMPLEMENTED and merged. Amended after review: v2 migration (`SaveMigration`) and the legacy shared `Craft/` fallbacks were dropped (project still in development); with no active game a "Sandbox" game is created on demand (`GameSaveService.EnsureActiveGame`). A resume of a save with no vessels re-enters the space centre. Original status: Branch `060-per-game-save-folders`. Researched 2026-09-29; supersedes the
stub of the same date.

## Goal

A game is a thing the player can see and pick. Each game has its own folder holding its saves and its craft.
Starting a new game gives an empty hangar. Resume continues the game played last. Craft built in one game do not
appear in another. A save or craft that cannot be loaded produces a visible error, never a stand-in probe in
orbit.

---

## Problem

### Observed (user, playtest 2026-09-29)
- "Saves are not tied to the game, same with crafts … each game needs its own folder with everything related."
- Resume loaded the fallback craft because it picked the newest slot, which was an empty `new-game` slot. 059
  patched this in `StartMenuUI.NewestResumableSlot` by skipping slots without `persistent.sfs`. The root cause
  is that the program has no notion of "the current game".

### Root cause: there is no game, only slots and one shared hangar
- **Save slots are flat and independent.** `GameSaveService.SavesRoot` (`unity/Assets/Periapsis/Scripts/GameSaveService.cs`)
  is `%LOCALAPPDATA%/Periapsis/Saves/`. Each `Saves/<slug>/` holds `meta.json` (`sim/Save/GameSave.cs`: name,
  version 2, ut, writeTime, vesselCount, mode), an optional `persistent.sfs`, and `camera.cfg`.
  - Each of these produces a slot that is unrelated to the others: New Game (`CreateSlot`, which writes meta
    only), Settings → Save (`SettingsUI.OnSaveGame`, "Flight save"), quicksave (a single global `quicksave`
    slot), and the flight autosave (`DemoFreePlayHost.AutosaveFlight`, "Autosave" when no slot is active).
- **Craft share one folder.** Every craft goes into `Application.persistentDataPath/Craft/`, a different root
  from the saves. This covers VAB and SPH craft alike, the editor autosave, `launch.craft`, and the harness's
  `dock.craft`.
  - Writers: `EditorSaveLoadUI.SaveDraft` and its 30 s autosave, `EditorLaunchUI.TryWriteLaunchCraft`.
  - Readers: `EditorSaveLoadUI.RefreshFileList`, `CraftPickerUI.RefreshCraftList` (which also lists `launch` and
    `autosave`), `PeriapsisHarness.ListCraft` / `ResolveCraftPath`, `DemoFreePlayHost.ResolveDockingPairCraftPath`.
  - The facility is recorded only in the craft header (`type = VAB|SPH`). The VAB and SPH share a single
    autosave file.
- **"Current" is a static slot that half the code ignores.** `WorldState.ActiveSaveSlot` is set by the start
  menu, Settings → Save and autosave. F9 quickload never sets it. The editors never read it. Exit-to-menu clears
  it.
- **Failure silently degrades.** A resume intent carries no craft, so `DemoFreePlayHost.Start` falls back to the
  inspector default `saves/test/Ships/VAB/demo.craft`, which does not exist. `DemoFreePlaySession.Create` then
  adds the `DemoProbe` fallback vessel. If `ReadPersistentSave` or `World.FromFlightSave` fails, the host only
  logs, and the player is left in orbit in a probe (`docs/plans/known-bugs.md`, "Failed resume or missing
  craft loads a placeholder").
- **Save management has holes.** Delete is a raw `Directory.Delete` in `StartMenuUI.OnDeleteSaveClicked`. The
  Load list shows meta-only slots that cannot load. Nothing has tests: no test touches `GameSaveService`,
  `meta.json` or `SavesRoot`.

### The original's layout (from the shipped files only)
The reference install's `saves/` directory has one folder per game. Each holds `persistent.sfs` (the game's
running state), `quicksave.sfs`, further named `.sfs` files (for example `1.sfs`, `quicksave2.sfs`), a `.loadmeta`
sidecar beside each `.sfs` (format already specified in `docs/` 01), `Backup/` holding timestamped copies of
`persistent`, and `Ships/VAB/` and `Ships/SPH/`. Named saves are therefore **save points inside one game**, not
separate games. That settles open question 1 of the stub.

---

## Solution

### A. The game folder (layout)
- `Saves/<game-slug>/` is a game. It contains:
  - `game.json`: game-level metadata. Display name, mode, created, last played, format version, and the name
    of the most recently written save point.
  - Save points. Each is `<name>.sfs` plus a `<name>.meta.json` sidecar (ut, writeTime, vesselCount, world
    mode: today's `GameSave` fields, minus the game name). A camera file `<name>.camera.cfg` sits beside them.
    Three names are reserved:
    - `persistent`: the game's running state. The flight autosave and the space-centre save write here.
    - `quicksave`: F5 writes it, F9 reads it.
    - Anything else is a named save made from Settings → Save.
  - `Ships/VAB/` and `Ships/SPH/`: the player's craft, split by the facility they were saved in.
  - `Editor/`: files the editor uses internally, which never appear in a picker. These are `launch.craft` and
    one autosave per facility (`autosave-vab.craft`, `autosave-sph.craft`). This also fixes the VAB and SPH
    sharing a single autosave.
- The file and folder names follow the original's so a folder is recognisable. Importing a reference-install
  game is **out of scope** (stub open question 2). The layout is compatible with it, and it is listed under
  Future Enhancements.
- Leave room for a global craft library at `Periapsis/Craft/` beside `Saves/` (stub Future Enhancement 1). Do
  not build it.

### B. Pure layout and migration logic in `sim/Save/` (testable)
- A `GameFolder` model knows the paths of a game folder and does the operations on it: list save points
  newest-first, read and write a save point with its sidecar, read and write `game.json`, list craft per
  facility, delete the game. It works on a root directory given to it, so tests run in temp directories.
  `GameSaveService` becomes a thin Unity-side wrapper that supplies `SavesRoot` and the host-specific save
  (`PrepareWorldForSave` → `ToFlightSaveText`).
- The format version goes to 3. A version-2 flat slot is an old slot, not a game.
- **Migration** runs once at start-up, before the start menu lists games. It is idempotent and never deletes
  anything.
  - Each version-2 slot becomes one game. Its `persistent.sfs`, `camera.cfg` and `meta.json` become the
    `persistent` save point, and its `name` becomes the game name. A slot without `persistent.sfs` becomes an
    empty game.
  - The old global `quicksave` slot is not a game. It becomes the `quicksave` save point of the game it belongs
    to, which is the game with the newest write before the quicksave. If there is none, it goes into a game
    named "Quicksave".
  - The shared `Craft/` folder is copied into **every** migrated game, sorted into `Ships/VAB` or `Ships/SPH` by
    each craft's header `type` (read with `CraftDocument`). `launch.craft` and `autosave.craft` are not copied.
    If there are craft but no slots, a game named "Default" is created to hold them. Per the user (2026-09-29),
    060 is per-game only, and copying is the only choice that loses no craft for any game.
  - The originals are renamed rather than deleted: the old slot folders to `Saves/_migrated-v2/<slug>/`, and
    `Craft/` to `Craft.migrated/`. A second run finds nothing to migrate.

### C. "The current game" is explicit
- `WorldState.ActiveSaveSlot` is replaced by `WorldState.ActiveGame` (a game folder) plus the save point that
  was loaded.
  - The start menu sets them.
  - Exit-to-menu clears them.
  - F9 keeps the active game.
  - Autosave, Settings → Save and F5 always write into the active game. A flight with no active game (entered
    from the Editor Play button or the harness) gets a game created for it on the first save, named "Sandbox".
- The editors, the craft picker, the harness and the docking pair resolve craft against the active game.

### D. Start menu
- **New Game** creates a game and enters the space centre with an empty hangar. The duplicate-name overwrite
  prompt stays, but the delete goes through the `GameFolder` API.
- **Resume** loads the newest save point of the most recently played game (by `game.json` last played). Only
  save points with an `.sfs` count. This replaces `NewestResumableSlot`.
- **Load** is two-level. The list shows games (name, mode, last played, number of save points). Picking a game
  shows its save points, newest first, each with the meta line today's `BuildSaveDisplayText` shows. Delete
  exists at both levels, games and save points, and both go through the API.

### E. Editor and craft picker scoped to the game
- `EditorSaveLoadUI` saves to and lists `<game>/Ships/<facility>/`, sorted newest-first. It also sanitises the
  ship name into a file name and asks before overwriting.
- `EditorLaunchUI` writes the launch craft to `<game>/Editor/launch.craft`.
- `CraftPickerUI` (the pad) lists `<game>/Ships/VAB/` only. The internal files are no longer in any list.
- Stock and sample craft offered read-only are **deferred** (Future Enhancements). The empty hangar is the goal.

### F. Errors instead of the placeholder probe
- If a resume fails (the save is missing or unreadable, or `FromFlightSave` throws), control returns to the
  start menu with a visible message naming the game and the save point. No probe fallback is used for a resume
  intent.
- If a launch has a craft path that does not resolve, the player goes back to the space centre with a message.
  The `DemoProbe` fallback stays only for a flight entered with no intent at all (Editor Play on
  `WorldScene`), which is a developer path.
- This closes the known-bugs entry "Failed resume or missing craft loads a placeholder", together with its
  companion "Saves and craft are not tied to a game".

---

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Save/GameFolder.cs` | New | Game-folder layout: save points, sidecars, `game.json`, craft per facility, delete |
| `sim/Save/GameInfo.cs` | New | `game.json` model (name, mode, created, last played, last save point, version) |
| `sim/Save/GameSave.cs` | Modify | Becomes the save-point sidecar; version 3; fix the wrong-root doc comment |
| `sim/Save/SaveMigration.cs` | New | v2 flat slots + shared `Craft/` → game folders; idempotent, non-destructive |
| `unity/Assets/Periapsis/Scripts/GameSaveService.cs` | Modify | Thin wrapper over `GameFolder`; quicksave/persistent per game; no global quicksave slot |
| `unity/Assets/Periapsis/Scripts/WorldState.cs` | Modify | `ActiveGame` + loaded save point replace `ActiveSaveSlot` |
| `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs` | Modify | Resume intent carries game + save point |
| `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` | Modify | Game list → save-point list; Resume by last played; delete via API; error message on return |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | Save writes a named save point into the active game |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Autosave → `persistent`; F5/F9 per game; resume failure → menu; docking pair craft from game |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveLoadUI.cs` | Modify | `Ships/<facility>/`; per-facility autosave in `Editor/`; sanitise + overwrite prompt |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs` | Modify | `launch.craft` in `<game>/Editor/` |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/CraftPickerUI.cs` | Modify | Lists the game's `Ships/VAB/` |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Resolve and list craft in the active game; new/select game for scenarios |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | Run migration once before the start menu |
| `tests/Periapsis.Sim.Tests/GameFolderTests.cs` | New | See Verification |
| `tests/Periapsis.Sim.Tests/SaveMigrationTests.cs` | New | See Verification |
| `docs/plans/known-bugs.md` | Modify | Close the two entries once verified |

The implementer should confirm the exact test-project folder and the loading-scene entry point before creating
files. The names above are from the investigation.

---

## Implementation Order
1. `GameInfo`, the `GameSave` sidecar change and `GameFolder` in `sim/Save/`, with tests.
2. `SaveMigration`, with tests. Run the plugin sync.
3. `GameSaveService` over `GameFolder`, and `WorldState.ActiveGame` plus the handoff intent. Compile.
4. Flight host: autosave, F5/F9, Settings → Save, and resume failure returning to the menu.
5. Editors and craft picker scoped to the game.
6. Start menu: games, save points, Resume, delete. Migration hooked in at load.
7. Harness updates, then the in-Editor verification below, including a migration of a copy of a real v2 save
   root.

---

## Verification

**Unit (sim):**
- `GameFolder`:
  - A save point round-trips (`.sfs`, sidecar and camera).
  - Save points list newest-first by the sidecar's write time.
  - Reserved names cannot be taken by a named save.
  - Craft list per facility.
  - Delete removes only that game.
- Migration fixture (a temp tree with two v2 slots, one of them meta-only, a global quicksave and a shared
  `Craft/` holding VAB, SPH, `launch` and `autosave` craft):
  - Two games are created.
  - The quicksave lands in the right game.
  - Every non-internal craft is in both games under the facility from its header.
  - `launch` and `autosave` are not copied.
  - The originals are moved, not deleted.
  - A second run is a no-op.
  - Byte counts of the copied craft match the originals.

**In Editor (harness plus a human look):**

| Check | Expected |
|---|---|
| New Game "A", build and save a craft in VAB, save a craft in SPH | Files in `A/Ships/VAB/`, `A/Ships/SPH/` |
| New Game "B", open VAB load list and pad picker | Both empty |
| Launch from A, fly, wait for autosave, exit, Resume | Back in A's flight; `A/persistent.sfs` written |
| F5 in A, fly on, F9 | Quicksave state; active game still A (Settings → Save writes into A) |
| Delete a save point of A from Load | Only that `.sfs` + sidecar removed |
| Rename `A/persistent.sfs`, Resume | Start menu with an error naming A; no probe in orbit |
| Start with a copy of the current v2 root | Every slot is a game; all old craft visible in each game |

**Regression:** the existing sim tests stay green. F5/F9 (plan 056) and the 059 autosave interval behave as
before, now inside the game folder.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Migration loses a player's saves or craft | High | Never delete; move originals to `_migrated-v2` / `Craft.migrated`; fixture test with byte-count check; run on a copy first |
| Copying the shared hangar into every game duplicates craft | Low | Per the user's per-game decision, duplicates beat loss; the future global library replaces it |
| Old quicksave assigned to the wrong game | Low | Newest-earlier-write rule, tested; worst case it sits in "Quicksave" game |
| Something still reads `ActiveSaveSlot` or `Craft/` | Medium | Remove the member (compile errors find readers); grep for `"Craft"` and `persistentDataPath` |
| Harness scenarios that assumed `persistentDataPath/Craft` break | Medium | Harness keeps absolute-path and install-root resolution; adds active-game first |
| Removing the probe fallback for launches hides a dev convenience | Low | Kept for intent-less Editor Play only |

## Future Enhancements
1. **Global craft library**: `Periapsis/Craft/` beside `Saves/`, with **VAB / SPH / Global** tabs in the
   picker (user, 2026-09-29).
2. Import a reference-install game folder (reading `.loadmeta` in place of the sidecar).
3. Stock and sample craft offered read-only in the pickers.
4. `Backup/` rotation of `persistent` on each autosave, as the original keeps.
5. Persist the selected craft path in `game.json`, so Revert works after a resume.
