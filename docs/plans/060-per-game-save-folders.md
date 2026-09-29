# 060-per-game-save-folders.md — One folder per game, holding everything it owns

**Status:** STUB (not researched, not approved). Written 2026-09-29 from a playtest request; the Problem and
Solution below are a direction, not a design. Investigate (stage 2 of `how-to-implement-a-plan.md`) before
filling in File Changes, Implementation Order and the task doc.

## Goal

A game is a thing the player can see and pick. Each game has its own folder with its saves and its craft;
starting a new game gives an empty hangar, Resume continues the game last played, and craft built in one
game do not appear in another.

---

## Problem

### Observed (user, playtest 2026-09-29)
- "Saves are not tied to the game, same with crafts … each game needs its own folder with everything related."
- Resume loaded the fallback craft: it picked the newest slot, an empty `new-game` slot, instead of the
  slot holding the flight (fixed on `059-playtest-fixes` by skipping slots without `persistent.sfs`, but
  the underlying cause is that there is no notion of "the current game").

### Current layout (from the code, not yet verified end to end)
- Save slots: flat, `%LOCALAPPDATA%/Periapsis/Saves/<slot>/` (`GameSaveService.SavesRoot`), each with
  `meta.json` and optionally `persistent.sfs`; quicksave is its own slot (`QuicksaveSlug`).
- Craft: one shared folder, `Application.persistentDataPath/Craft/` (`PeriapsisHarness.CraftDirectoryName`,
  editor save/load, the docking pair's `dock.craft`).
- New game = `CreateSlot`; flight autosave (059) writes to the active slot or an "Autosave" slot.
- `DemoFreePlayHost.craftPath` defaults to `saves/test/Ships/VAB/demo.craft` under the install root.

### To research
- Every reader/writer of the save root and the craft folder (start menu, editor, flight host, harness,
  quicksave, autosave, tests), and what each assumes about the layout.
- The original's save-folder layout as it appears in the corpus (`saves/<game>/persistent.sfs`,
  `quicksave.sfs`, `Ships/VAB`, `Ships/SPH`) — from the shipped files only — and whether matching it lets
  imported saves drop in unchanged.
- What game-level metadata is needed (name, mode, created, last played) and where it lives.
- Migration of existing flat slots and the shared craft folder; what the harness and tests should point at.

---

## Solution (direction only)

- `Saves/<game>/`: `persistent.sfs` (the game's current state), `quicksave.sfs`, autosave and named saves,
  `Ships/VAB/`, `Ships/SPH/`, and a game-level metadata file.
- Start menu: game picker (new / continue / delete); Resume = newest save of the last-played game.
- Editor save/load and the craft picker scoped to the active game; stock/sample craft offered read-only.
- One-time migration: each existing slot becomes a game; the shared craft folder is copied into each, or
  into a default game (decide during research).
- The shared craft folder is migrated, not kept as a library: 060 is per-game only (user, 2026-09-29).
- Pairs with the known-bugs entry "Failed resume or missing craft loads a placeholder instead of an error":
  a missing save or craft inside a game shows an error rather than a fallback craft.

---

## Open questions
1. Are named saves separate games, or save points inside one game?
2. Import path for saves from the reference install: supported, or out of scope?

---

## Future Enhancements
1. **Global craft library** (user, 2026-09-29): a cross-game craft store alongside each game's own craft; the
   craft picker gets **VAB / SPH / Global** tabs. Later addition — 060's layout should leave room for it
   (e.g. `Periapsis/Craft/` beside `Saves/`) but not build it.
