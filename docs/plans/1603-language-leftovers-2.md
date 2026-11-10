# Plan 1603: language support, slice 7 (more leftovers)

**Branch:** `1603-language-leftovers-2`. Task doc: `1603-language-leftovers-2-task.md`. Stub: `backlog/language-support.md`. Continues plan 1600. Owner (2026-11-10) asked for the known language leftovers to be fixed; no approval stop.

## Problem

After plan 1600 a player in a non-English language still read English in: the science-family flight messages (transmit, lab, scan, survey, asteroid grab and sample), strategy notes and refusals, the "run down" EVA message, the contract reward and reputation lines, the Mission Control parameter and condition rows ("Within ... of the site", "Crew aboard", "Brought home alive", ...) and its penalty note, the flight report rows, the reputation trend tooltip, the recovery caption words, and the alarm clock's refusals, titles and countdown. The editor's symmetry bar state text ("x1, snap 8") ran under the staging column at 1280 px in every language.

## Change

- `data/Strings`: 1689 to 1959 keys (about 270), each in all seven languages (a count-plural text keeps one key per English form; ru folds the count).
- Sim, through `OwnText` (as plan 1600): `DemoFreePlaySession` ScienceTransmit, ScienceLab, Scan, Survey, AsteroidGrab, AsteroidSample, Strategies, EvaHit, ScienceRules, Contracts, Alarms; `ScienceModuleRules` (data); `MissionControlModel` (parameter and condition rows, `AboveSeaLevel` is a property now, penalty notes, declined and cancelled); `StrategyEngine`; `FlightReportModel`; `ReputationTrend`; `RecoveryRules.WhereWords`; `AlarmTexts`, `AlarmEvents`. `DemoFreePlaySession.AlarmMessageTitlePrefix` is a property (the text follows the language).
- Head: `SymmetryBar` is centred in the space left of the staging column (it was centred on the screen).
- Existing keys reused: `#PERI_mc_x_funds`, `_science`, `_reputation`, `#PERI_msg_level_reached`, `#PERI_sim_revert_to_hangar`, `#PERI_sim_revert_to_vab`, `#PERI_mc_agent_default`.
- English wording is unchanged; the English-comparing tests still hold.
