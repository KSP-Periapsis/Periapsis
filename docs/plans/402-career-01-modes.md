# Plan 402: game modes and difficulty (career step 01)

**Status:** IMPLEMENTED (2026-10-20), branch `402-career-01`. Shared `sim/` plus the Godot head (Unity frozen, ADR-017). Step doc: `docs/plans/career/01-modes-and-difficulty.md`. Builds on plans 344 (crew loss by mode), 272 and 328 (new game flow); wired to plans 406 and 407 (science balance, tech state) at merge.

## Goal

A new game is Sandbox, Science or Career. Science and career show a difficulty page (preset plus individual options). The choice is stored in `game.json`, shown in the hub, and read through `GameModeRules` and `GameDifficulty` only. A `CareerState` and `career.json` exist. Sandbox is unchanged.

## Findings (install data)

- **Words.** Every label on the original's new-game page is in `GameData/Squad/Localization/dictionary.cfg`: mode names (`#autoLOC_190706/14/22`), descriptions (190742/43, 190750/51, 190758/59), preset names (7000039-43: Easy, Normal, Moderate, Hard, Custom), option labels (189637-189833, 140966, 900425-900430) and group headings (189661, 189717, 189828). The project writes none of them: `CareerTexts` reads them by key at run time and shows the key (and lists it in `Missing`) when one is absent.
- **Option names and a Normal reading.** The 16 shipped mission and scenario files carry `FLIGHT`, `DIFFICULTY`, `CAREER` and `AdvancedParams` blocks with the original's option names. Their values are a mission's own, not a preset's. Where they agree they are the best reading the install gives of a new Normal game: respawn 7200 s (16/16), starting science and reputation 0 (16/16), quick save on (16/16), quick load, restart, leave-to-editor, entry bypass and missing-crews-respawn on in 15/16, starting funds 25000 in 12/16, multipliers 1 in 12/16 to 13/16. These are `[P]` and sit in `DifficultyPresets` with a source string.
- **Unknown, `[H]`:** the values of Easy, Moderate and Hard (compiled assets, no file). They exist by name with Normal's values, flagged `Known = false`; the page says so. Which options are editable after creation is also unknown, so difficulty is read-only after creation.
- **Respawn delay.** Plan 334's two home days (43,200 s) was our choice `[H]`; the install says 7,200 s. `CrewRoster.RespawnDelaySeconds` is now 7,200 s and each game's own timer is an option.
- **Step doc items with no install counterpart** (not added): launch cost multiplier, recovery multiplier, allow auto-loading to the launch point (nothing in the dictionary or the shipped blocks), pilot-only control and permadeath (stretch). Comm network and resource abundance options belong to their own systems. "Pre-set parts requirement" is the original's "no entry purchase required on research" and "limited crash damage" is its building impact multiplier.

## Design

- `sim/Save/GameModeRules`: a `ModeFlags` table (funds, science, reputation, contracts, facility levels, tech tree, strategies, crew hireable, crew respawn delay, difficulty options): sandbox none, science {science, tech tree, respawn, options}, career all, an unknown mode keeps only plan 344's crew rule. `Canonical`, `Flags`, `HasX`, `CrewReturnsAtOnce` (through the flag), `DisplayName`.
- `sim/Career`: `GameDifficulty` (JSON, absent fields keep Normal), `DifficultyPresets` (the tuning table with `Source`), `DifficultyOptions` (one row per option: dictionary key, group, unit, range, which modes list it, `Active` or `Stored`), `CareerTexts`, `ModeSummary`, `CareerState` (version, funds, science, reputation, tech nodes, strategies, folded science and tech text; implements plan 406's `IScienceBalance`), `CareerStore` (`career.json`, atomic write, missing or damaged reads empty).
- `GameInfo.Difficulty` (optional, absent for sandbox and old games); `GameFolder.CreateGame(name, mode, difficulty)` writes `difficulty` and a `career.json` seeded with the starting values for modes with options; `ReadDifficulty`, `ReadCareer`, `WriteCareer`. `game.json` stays version 3.
- **Takes effect now:** respawn timer and missing-crews-respawn (`World.CrewRespawnDelaySeconds`, `MissingCrewsRespawn`, `MarkMissing`; messages and the terminate confirm say hours, or that they do not return), re-entry heating (convective coefficient times `ReentryHeatScale`), revert to launch and to the building (pause menu and flight report hide a refused one, `RevertRule.CanRevertToLaunch/Editor`), quicksave and quickload (F5 and F9 refuse with a line), the science reward multiplier and starting science. **Stored for later:** funds, reputation, decline penalty, auto-hire, entry purchase, stock vessels, indestructible facilities, building impact.
- Plans 406 and 407 seams: `ScienceModeGate.Enabled` is `GameModeRules.HasScience`; in a science or career game `ScienceStore` and `TechStore` keep their text in `career.json` (`scienceArchive`, `techState`, through `CareerFiles`) and the ledger's balance is `CareerState.Science`; `science.cfg` and `tech.cfg` are still read when `career.json` has no text yet. Sandbox keeps the old behaviour.
- Godot: the New Game page has three mode cards (name button, the install's description); Science and Career go on to the difficulty page (preset row with a "not known yet" note, option rows grouped by the original's headings, On/Off rows and sliders, tooltip saying whether the option acts now); the Load list tags the mode; the hub and the pause menu show "Career, Normal difficulty" (or Custom, or Sandbox).

## Out of scope

Editing difficulty after creation, the rules behind the stored options, the preset values (owner observation), Unity.

## Verification

Unit tests `CareerModes402Tests` (mode table, presets, custom detection, option units, page rows per mode, every dictionary key against the install, game.json and career.json round trips including old games, respawn timer and no-respawn, revert rule, science seam). Harness `modes`. Regression: `pause` (sandbox reverts and F5/F9), unit classes of plans 334, 344, 364, 406, 407.

## Outcome

Harness `modes` passes at 1600x900 (and was read at 1280x720): cards read from the install's dictionary, science page without funds or reputation rows, career page with them, Hard shows the not-known note, a pressed toggle and a moved slider make the preset Custom, `game.json` and `career.json` hold the choice, the hub and pause menu show the mode, revert to the building is hidden and F9 refuses when switched off, science and tech text land in `career.json` and no `science.cfg` is written, a sandbox game has no difficulty or career file and keeps every permission. `pause` still passes.

## Owner observations needed

The Easy, Moderate and Hard values; the starting funds, science and reputation per mode; which options are editable after creation; whether the original restores earned science and funds on a revert.
