# Plan 1704: a save records the mods loaded now

## Problem

Owner bug: after loading more mods and saving (a new save, a quicksave, an autosave), loading that game again with the same mods gives the "mods differ" warning again. The save keeps the old mod list.

## Cause

A game's mod list is one file, `mods.txt`, beside `game.json` (plan 1449). The start flow reads it (`BootFlow.GuardGameMods`) and compares it with the loaded set (`ModSetDiff.Compare`). It is written in three places only: when the game is created (`NewGameRequested`, `AskRestartForNewGame`), when a game with no list is first loaded (`GuardGameMods`), and when a restart is asked for. No save writes it. So a game made with mods A, loaded with A and B (Load anyway), then saved, still says A, and every later load with B warns.

## Fix

- Every save writes the set loaded in this process into the game's `mods.txt`: `GameFolder.WriteSavePoint` takes the set and writes it after the save files, `FlightSavePoint.Write` and the three `FlightSaveService` saves (quicksave, named, autosave) pass it on, and `QuickSave` supplies it from the head (`Boot`), which reads the installed folders once and takes `ModSelection.LoadedOf`, the same set the start menu shows.
- The warning is unchanged: it fires only when the mods at load (`ModInfo().Loaded`) differ from the game's list. With the list recording the loaded set, a load with the same mods is silent.
- A game with no list keeps its existing rule (given the loaded set on first load).

Scope: the list is per game, as the warning reads it. A save point's own copy is not needed for the warning.

## Verification

Data and sim unit tests (see the task doc): save with set A, read back A and no diff with A loaded; save after loading B, read back B, no diff with B; a load with A against the B list gives the warning (`NeedsRestart`). The head's wiring (the save's mods reach `mods.txt` from the live process) is checked by a harness scenario in `ModListCheck` if it can run in this session; see the outcome.

## Not done

- A save point does not carry its own mod list (the warning compares the game's list, so one is not needed).
