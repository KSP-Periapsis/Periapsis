# 421 task — reputation and the contracts engine

Read `docs/plans/421-career-08-09-reputation-contracts.md` for the full context, and `AGENTS.md` (Agent working rules, hard rules). Stop before committing. Install content is read at run time and never committed. No trademarks in project text (`docs/06-terminology.md`); the game's own strings come from the dictionary at run time.

## Read first

- `sim/Career/CareerState.cs`, `FundsAccount.cs`, `FundsTuning.cs` (the pattern for an account and a tuning table), `GameDifficulty.cs` (the multipliers).
- `sim/Presentation/DemoFreePlaySession.Funds.cs`, `Revert.cs`, `Crew.cs` (`RecordCrewLoss`), `Remove.cs` (recovery), `ScienceRun.cs` (`ScienceEventRaised`), `Facilities.cs` (`ActiveContractLimit`), `CrewExperience.cs` (`TickCrewLog`, `EventsFor`), `VesselList.cs` (`ClassifySituation`).
- `sim/Career/TechRules.cs` (`PartAvailability`), `data/Science/ExperimentCatalogue.cs` (a catalogue reader to copy), `godot/Scripts/Ui/CrewCareerLink.cs` (how a career game is bound).
- `docs/33-science-data.md`, `docs/34-tech-tree.md` (spec style), `docs/04-specification-standard.md`.

## Blocks

1. **Data** (`data/Contracts/`): `ContractsCatalogue` (exists), `TestSubjectData` (ModuleTestSubject of a part definition). Tests in `tests/Periapsis.Data.Tests/Contracts421Tests.cs` pin the corpus counts with denominators.
2. **Reputation**: `ReputationAccount`, `ReputationTuning` (rows with `Source`), `CareerRewards` (apply a reward through the difficulty multipliers, event, modifier list). `CareerState` fields.
3. **Contract model** (`sim/Contracts/`): contract, parameter kinds and states, rewards, prestige, book (serialisable), observation and event records, progress tree, texts (dictionary keys, `<<n>>` placeholders through `LocalizationDictionary.Format`).
4. **Generator**: seeded, gated by progress, weighted, deduplicated, with the minimum rule.
5. **Engine**: accept, decline, cancel, complete, fail, expire; observation and event evaluation; deadlines; weights; advance and rewards through `CareerRewards`; notices event.
6. **Session wiring** (`DemoFreePlaySession.Contracts.cs` and the small hooks): engine property, one-second observation cadence, event forwarding, rescue spawn through a host interface, refusals, lists, cheats, launch mark and restore, contract parts in `PartAvailability`.
7. **Godot hooks**: bind the engine in `CrewCareerLink` for a career game and load the catalogue; debug window cheats (add reputation, refresh offers).
8. **Docs**: `docs/36-contracts.md` (data findings, confidence labels, decode of the situation mask), roadmap marks, project plan evidence.

## Acceptance criteria

- [ ] Corpus test: 19 types, 20 settings, 13/11/8/5 requests, 27 agents, 17 construction parts, zero problems; test-subject parts counted.
- [ ] Reputation clamps to [-1000, 1000], applies gain and loss multipliers, logs 20 entries, restores on revert.
- [ ] A crew death lowers reputation once; a person who goes missing does not.
- [ ] One reward function; contracts, milestones and the death penalty use it; hand-computed reward tests pass.
- [ ] Generator reproducible from the seed; gating tests; cap and minimum; no duplicates.
- [ ] Each parameter kind completes, fails and expires on simulated input; advance on accept; cancel and failure penalties; decline lowers the type weight.
- [ ] A book with every contract state round-trips through `career.json`; old files read.
- [ ] Sandbox and Science mode: no engine, no offers, no reputation change.
- [ ] `dotnet test Periapsis.sln` prints two `Passed!` lines; `sim/` builds for net8.0 and netstandard2.1; `godot/` builds.

## Notes

- Never compare doubles with `==`. Every new file starts with the licence header. No `UnityEngine` in `sim/`. No Unity edits.
- Values not in the data are tuning rows with a source label, never typed as facts; a stand-in derived from other data says so in its note.
- Set `PERIAPSIS_KSP_INSTALL` before the tests (AGENTS.md, Install-backed tests).
