# 1741-resume-uses-persistent.md — Resume enters the persistent save, never a quicksave

## Goal

The main menu's Resume (Continue) enters the game's persistent state, the autosave the game writes as it runs and on quit, the same as the original game. A quicksave or a named manual save is loaded only on purpose (F9, the Load page), never by Resume.

## Problem

Owner report, 2026-11-17: after a quicksave (F5) the main menu's Resume loads that quicksave. The original game does not do this.

Root cause: the start menu's Continue button picks the first save point of the most recently played game. `godot/Scripts/Boot/StartMenu.cs` `FindContinue()` took `_folder.ListSavePoints(game.Slug)[0]`, and `sim/Save/GameFolder.cs` `ListSavePoints` sorts every save point of a game newest-first by the sidecar's write time, regardless of its name. The newest save point is whatever was written last: a quicksave written after the last autosave is therefore the one Resume enters. The same first-entry rule also drove the "Continue: <game>, <point>" caption.

Why this matters: the player's Resume silently discards the autosave they expect and loads an older, manual state. It is a correctness bug in the save/load contract, not a display issue.

## Solution

- Resume's target is defined once, in the sim layer: the persistent save (`GameFolder.PersistentName`) of the most recently played game that has one. A new `GameFolder.FindResumePoint()` returns that game and save point, or nothing.
- A game with only quicksaves or named saves is passed over (the next game in last-played order with a persistent save is taken). When no game has a persistent save, Continue is disabled, as it already is when there is no save at all.
- `StartMenu.FindContinue()` asks `FindResumePoint()` instead of taking the newest point. The button's caption and `Continue()` follow it.
- `ListSavePoints` keeps its newest-first order: the Load page still lists every save point, quicksave included, in time order.
- Not changed: the restart path (`BootFlow.Mods.cs` `OpenGameFromArguments`, the newest point after a mod restart) and the failed-load fallback (`BootFlow.cs`, which already enters persistent).

Decision: a game whose only saves are manual is skipped by Resume rather than resumed from its newest manual save, because the owner's rule is that Resume never picks a quicksave or a named save.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Save/GameFolder.cs` | Modify | Add `FindResumePoint()`: the persistent save of the most recently played game that has one |
| `godot/Scripts/Boot/StartMenu.cs` | Modify | `FindContinue()` uses `FindResumePoint()`; Continue summary updated |
| `tests/Periapsis.Sim.Tests/GameFolderTests.cs` | Modify | Two tests: a newer quicksave does not win; manual-only games are passed over |
| `godot/Scripts/Harness/Boot/BootCheck.cs` | Modify | The seeded game gets a persistent save, written first, under its two newer named points; the boot check requires Continue to name `persistent` |
| `docs/plans/1741-resume-uses-persistent.md` | New | This plan |
| `docs/plans/1741-resume-uses-persistent-task.md` | New | Task doc for the implementation |

## Implementation Order

1. Add `FindResumePoint()` to the sim save layer.
2. Point the start menu's Continue at it.
3. Unit tests in `GameFolderTests`.
4. Seed the boot harness with a persistent save and assert Continue names it.

## Verification

- Functional: a game where `quicksave` is newer than `persistent` → Resume picks `persistent` (test `Resume_enters_the_persistent_save_when_a_quicksave_is_newer`).
- Functional: a manual-only game played most recently is passed over for an older game with a persistent save; a game with only manual saves gives no Resume (test `Resume_passes_over_a_game_with_only_manual_saves...`).
- Harness: `-harness boot` (temp saves) reports `continueText` as `Continue: Alpha Station, persistent` while the seeded `orbit-1` and `launch-pad` points are newer.
- Regression: the quick tier (both `Passed!` lines) and the Godot head build with 0 warnings.

| Check | Before | After |
|-------|--------|-------|
| Resume target, quicksave newer than persistent | quicksave (`ListSavePoints[0]`) | persistent |
| Boot harness Continue caption | newest point (`orbit-1` in the seed) | `persistent` |
