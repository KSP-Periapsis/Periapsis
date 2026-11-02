# Task 1396: contract-config data model, validator and expression language

Done:
1. Branch `1396-contract-config-model` from `origin/main`.
2. `sim/Contracts/Config/` (model, loader, type registry, scope index, evaluator, validator) and `sim/Contracts/Config/Expressions/` (parser, evaluator, value conversion, library, `ConfigWorld`). No engine type; `sim/` still builds for `net8.0` only.
3. Tests, `tests/Periapsis.Sim.Tests/`: `ConfigExpressionTests` and `ConfigContractModelTests` (fast, no trait), `ConfigContractCorpusTests` (`Tier=Install`: set `PERIAPSIS_KSP_INSTALL` to the modded copy of plan 1394 for that test's own run; passes without Contract Configurator packs).
4. Plan 1394's follow-up table updated (A done, counts, the 26th parameter type).

Not done (see the plan, section 4): any gameplay. Follow-up B starts from `ConfigContractEvaluator` (values), `ConfigTypeRegistry` (flip `Implemented` per type) and the validator's `Playable` count.

Run: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (quick tier) and, for the corpus, `PERIAPSIS_KSP_INSTALL=<modded copy> dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~ConfigContractCorpusTests" --logger "console;verbosity=detailed"` (prints the summary and every problem with file and line).
