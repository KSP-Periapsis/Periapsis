# Plan 1420: Contract Configurator CollectScience (follow-up F of plan 1394)

**Branch:** `1420-cc-collect-science`. **Task doc:** `1420-contract-config-collect-science-task.md`. **Kind:** `sim/` runtime on plans 1396 to 1417; `tests/`. **Fixes:** nothing in `known-bugs.md`.

## 0. Provenance

Public information only, read 2026-11-02, `[P]`. No DLL was opened. Wiki https://github.com/jrossignol/ContractConfigurator/wiki, page `CollectScience-Parameter`: keys `targetBody` (default the contract's body), `biome`, `situation` (`SrfLanded` ... `InSpaceHigh`), `location` (`Surface`, `Space`), `experiment` (several allowed), `subject` (several allowed, replaces the three above), `recoveryMethod` (`None`, `Recover`, `Transmit`, `RecoverOrTransmit`, `Ideal`; Ideal becomes Recover or RecoverOrTransmit by whether transmission gives all the science).
The modded copy (plan 1394, `[C]`): 19 files use it, with `subject` lists made by expressions, or `biome`/`situation`/`experiment` from a subject, and `recoveryMethod` None, Recover, RecoverOrTransmit, Ideal or an expression.

## 1. Built

| File | Holds |
|---|---|
| `sim/Contracts/Config/Runtime/ConfigRun.Science.cs` | `ConfigScienceResult`/`ConfigScienceWay` (one result: subject, experiment, body, situation, how it came home, transmit factor), `ConfigRun.RecordScience` (counts a result for each `CollectScience` node; the match is saved as `sci:<subject>` in the node's `done` list) and the leaf's state (all listed subjects done, or one matching result) |
| `ContractEngine.Config.cs` | `OnScienceResult` for the active configured contracts |
| `DemoFreePlaySession.Contracts.cs` | every science event (collected, transmitted, recovered, lab recovered) goes to `OnScienceResult` |
| `ConfigTypeRegistry.cs`, `ExprValues.cs`, `ConfigRows.cs` | `CollectScience` has a body, keys `location` and `targetBody`, the row title; the `ScienceRecoveryMethod` enum names were wrong (`Recovery`) and are now the wiki's |
| `tests/.../ConfigContractScienceTests.cs` | 7 tests: Recover, None, Ideal, the default, filters, subject lists, save, an undefined method |

## 2. Decisions `[H]`

- The wiki gives no default `recoveryMethod`: RecoverOrTransmit. An undefined method counts nothing (no typo tolerance).
- `Ideal` takes a transmission only when it loses nothing (the event's transmit factor is 1), otherwise the data has to be recovered.
- A result counts from the acceptance on; `LabRecovered` counts as recovered.

## 3. Results (modded copy with SCANsat, `ConfigContractValidator`)

| Measure | Before (main) | After |
|---|---|---|
| ready | 105 of 105 | 105 of 105 |
| playable | 84 of 105 | **97 of 105** |

Still without a body: OrbitGenerator, ReachSpecificOrbit, ChangeVesselOwnership, SpawnKerbal, SpawnVessel, Monolith.

## 4. Not done

`PerformOrbitalSurvey` (no contract of the copy uses it), a row that shows which of a subject list is done.
