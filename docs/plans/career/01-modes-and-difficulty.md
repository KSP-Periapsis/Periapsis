# Career 01: game modes and new-game difficulty options

**Size:** M. **Depends on:** none. **Ships:** the three modes selectable at new game, a difficulty page, a `CareerState` skeleton and `career.json`, with nothing yet behind career or science.

## Goal

A new game is created as Sandbox, Science or Career. Science and career show a difficulty page (preset plus individual toggles). The choice is stored, shown in the game list and read through one rule class by every later step. Sandbox is unchanged.

## What exists to build on

- `GameInfo.Mode`, `GameFolder.CreateGame(name, mode)`, `GameFolder.ReadMode`, `GameModeRules` (`IsSandbox`, `CrewReturnsAtOnce`), the new-game screen (plans 310, 328, 350), the debug window.
- Plan 344's rule that crew of a lost vessel go missing outside sandbox stays, and moves to `GameModeRules` flags (below).

## Data to decode

- Difficulty preset names and the option set the original offers (preset: easy, normal, moderate, hard, custom). **Where:** probably the localisation dictionary (`docs/` localisation spec; plan notes 12,034 keys) for labels, and defaults in a settings class that is **not** in a cfg. Search `dictionary.cfg` for the option labels first; the preset values themselves are likely `[OBS]`.
- Option list to support (each its own field, default per preset **[OBS]**): funds, science and reputation reward multipliers; starting funds, science, reputation; launch cost multiplier; recovery multiplier; **respawn timer** for crew; allow revert (flight, VAB/SPH); allow quicksave; allow auto-loading to the launch point; **re-entry heating multiplier**; limited crash damage; pre-set parts requirement; **comm network options** are step commnet 08, not here; pilot-only manoeuvre control and hardcore rules (permadeath) listed as stretch.

## New shared sim rules

- `GameModeRules` gains `HasFunds(mode)`, `HasScience(mode)` (science and career), `HasReputation`, `HasContracts`, `HasFacilityLevels`, `HasTechTree`, `HasStrategies`, `CrewHireable`. Table-driven: sandbox none, science {science, tech tree}, career all.
- `GameDifficulty` record (all options above) with `DifficultyPresets` data. A difficulty is stored per game and **fixed at creation except where the original lets it change in game settings** (rewards multipliers, revert permissions, respawn timer: changeable in the pause menu's settings page **[OBS: confirm which]**).
- Rule consumers read `GameDifficulty` through one accessor, so later steps never take raw numbers.
- `CareerState` skeleton (empty collections, version) and `CareerStore` (load and save `career.json`).

## UI

New-game screen: mode picker (three cards with a short description each, wording from the original's dictionary where present), then a difficulty page: preset dropdown, option rows (sliders for multipliers, toggles), a Custom state when any row deviates. Game list shows the mode. Pause menu settings page shows difficulty read-only or editable per the above. Revert and quicksave buttons honour the toggles (`RevertRecord` and the pause menu from plan 324).

## Save format

`game.json`: `mode` (existing), add `difficulty` object (preset name plus resolved values; absent = defaults for the mode). New `career.json` with `version`, empty `funds`, `science`, `reputation` (filled by later steps). Both read missing as sandbox defaults. Revert behaviour of difficulty: none (game-level).

## Verification

Unit: mode table, preset resolution, custom detection, `career.json` round trip and missing-file read, the 344 crew rule through the new flags. Harness: create a game of each mode with a temp saves root, assert the stored fields, that the new-game screen shows the difficulty page for science and career only, and that disabling revert hides the button in flight. Both window sizes.

## Risks

- Preset values are unknown without play: ship presets as `[H]` tuning rows and list them in the owner observation list.
- Scattered mode checks creeping back: the rule class is the only reader.
- `game.json` version bump: avoid one; add optional fields only.

## Owner observations needed

The five presets' option values; which options are editable after creation; the original's wording for the mode cards if not in the dictionary.
