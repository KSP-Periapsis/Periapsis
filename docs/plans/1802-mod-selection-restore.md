# Plan 1802: the mods page shows the enabled set it saved

**Status:** implemented on branch `1802-mod-selection-restore` (owner report on the mod branch build 007b63eb, 2026-11-18).

## Problem

The owner reported that the game starts with no mods enabled instead of the set ticked last time. Plan 1746 is the rule: the enabled set is
remembered between starts, and only a mod installed since the save starts disabled.

What was checked on this branch:

- The saved key is written (`EnabledMods` in the Godot head's section of `settings.json`) when a tick changes on the main menu's mods page.
- The start reads the same file (`BootFlow.ApplyModsArgument`, `SettingsService.PathFor`). A normal start (no `-harness`, no `-mods`) given a file with
  `EnabledMods` loads that set (logged, then removed), and the file is not rewritten at start.
- The harness round trip (`-harness modlist -remember first`, then `second` on the same `-game-settings`) restores the set on `main` and on the mod branch.

What was wrong: the main menu's mods page (and its `Mods n/m` count) showed the set this process **loaded** (`ModInfo.Loaded`), not the set **saved**.
The loaded set is the start's set, so it is right on the first open after a start but not after the player changes the ticks in the session:
reopening the page showed "(no mods)" (harness: `reopenedSelection` = "(no mods)" while the file held `ModAlpha,ModBeta`), and the Mods button read
`0/3`. The same happens when the menu comes back after a flight (a new `StartMenu` also used the loaded set). A player who sees the page at zero
ticks, and ticks or un-ticks anything, saves a set built from that display.

## Fix

- `EnabledModsSettings.StartSet(file)`: the start decision (saved set, or none when the file has no key). `BootFlow.ApplyModsArgument` uses it.
- `StartMenu.SavedEnabledMods` (set by `BootFlow.ShowMenu` from `_settings.Current`): the main page and its count show the enabled set, `_mainEnabled`
  (the ticks this menu made) first, then the saved set, then the loaded set. The Restart button still compares the ticks with the loaded set.
- `using Periapsis.Data.Settings` in `BootFlow.cs`.

## Files

- `data/Settings/EnabledModsSettings.cs`: `StartSet`.
- `godot/Scripts/Boot/StartMenu.cs`: `SavedEnabledMods`, used by `OpenMods(false)` and `RefreshMainModsButton`.
- `godot/Scripts/Boot/BootFlow.cs`, `BootFlow.Mods.cs`: the menu gets the saved set; the start uses `StartSet`.
- `godot/Scripts/Harness/Boot/ModListCheck.cs`: the first run reopens the page and checks the ticks (`reopenedSelection`).
- `tests/Periapsis.Data.Tests/EnabledModsSettingsTests.cs`: the start decision (saved set plus a newly installed mod; no saved set).

## Verification

- Quick tier on `main` worktree: two `Passed!` lines (Data 1356, Sim 6205 with one skipped), build 0 warnings for `Periapsis.sln` and
  `godot/Periapsis.Godot.csproj`.
- Harness `modlist -remember first` then `second`, same temporary `-game-settings`: first run passes (reopened page shows ModAlpha, ModBeta; Mods 2/3);
  second run passes (Mods 2/3 at start, both ticked). Before the fix the first run failed at the reopen check.
- The mod branch (with this change merged in) repeats the two runs (see the merge commit's report).
