# 424 task - strategies in the Administration building

Read `docs/plans/424-career-12-strategies.md` for the full context, `docs/37-strategies.md` for the data, and `AGENTS.md` (Agent working rules, hard rules). Stop before committing. Install content is read at run time and never committed. No trademarks in project text (`docs/06-terminology.md`); the game's own strings come from the dictionary at run time. Unity is frozen.

## Read first

- `sim/Career/CareerRewards.cs`, `FundsAccount.cs`, `ReputationAccount.cs`, `FacilityLimits.cs` (`MaxStrategies`, `MaxCommitmentPercent`), `FacilityLevels.cs`.
- `sim/Presentation/DemoFreePlaySession.Contracts.cs` (how the reward pipeline is bound), `.Funds.cs`, `.Facilities.cs`, `sim/Science/ScienceArchive.cs` (banking).
- `data/Contracts/ContractsCatalogue.cs` (a catalogue reader to copy), `godot/Scripts/Ui/AstronautComplexWindow.cs` and `ScienceArchiveWindow.cs` (window pattern), `godot/Scripts/Boot/FundsCheck.cs` (scenario pattern).

## Blocks

1. **Data**: `data/Strategies/StrategyCatalogue.cs` (departments, strategies, effects, ranges); `FacilityAction.Administration`.
2. **State and engine**: `CareerState.Strategies`, `StrategyEntry`, `StrategyEngine` (activate, deactivate, expiry, `Evaluate`, `Modify`, charge quotes, field science, value factors), `StrategyTuning`, `StrategyTexts`, `StrategyDescriber`; `Strategy` reasons on funds and reputation; `CareerReward.Notes`.
3. **Money paths**: the ledger's `PointsFilter`, recovery bound factors, `FacilityLevels.Upgraded`, the launch charge and entry cost in the session, the building price multiplier in `Boot`.
4. **Session**: `DemoFreePlaySession.Strategies` (bind, tick, helpers), bootstrap loading, `CrewCareerLink` binding.
5. **UI**: `AdministrationModel`, `HubClickKind.OpenAdministration`, `AdministrationWindow`, hub wiring.
6. **Harness**: `StrategiesCheck` and its registration.
7. **Docs**: `docs/37-strategies.md`, roadmap marks (README, step 12), project plan entry, godot README row.

## Acceptance criteria

- [ ] Corpus test: 4 departments, 11 strategies, 21 effects, 0 problems; every title, description and effect phrase resolves.
- [ ] An active conversion at a known commitment changes a reward by the hand-computed factor; total in the input currency is conserved at the stated rate (property test, fixture and install).
- [ ] Group exclusion, the building's count, the commitment cap, the reputation gate, the cost, the duration lock and expiry are tested.
- [ ] `career.json` round trip; old files read with none in force.
- [ ] Sandbox and Science: no engine, the Administration shows a notice.
- [ ] Harness `strategies` passes at 1600x900 and 1280x720 (`--audio-driver Dummy`, temporary saves and settings).
- [ ] `sim/` builds for net8.0 and netstandard2.1; `godot/` builds; tests green (`PERIAPSIS_KSP_INSTALL` set).

## Notes

- Never compare doubles with `==`. Every new file starts with the licence header. No `UnityEngine` in `sim/`.
- Readings the data does not settle are tuning rows with a source label, never typed as facts.
- Do not change the signature of `CareerRewards.Apply`/`Preview`/`Modifiers` (plan 422 uses them).
