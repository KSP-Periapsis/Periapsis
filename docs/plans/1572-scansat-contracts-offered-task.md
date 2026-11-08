# Task 1572: SCANsat's contracts are offered

Done in one branch; see `1572-scansat-contracts-offered.md` for the diagnosis and the three changes (`ExprParser.ReadBareWord`, the product of `DATA_EXPAND` lists in `ConfigContractEvaluator`, the combination search in `ConfigContractMaker.TryMake`).

Acceptance: `ConfigContractScansatOfferTests` passes with `PERIAPSIS_KSP_INSTALL` set to a folder holding SCANsat and Contract Configurator; the Contract and ConfigContract test classes stay green (the three corpus-size tests of `ConfigContractCorpusTests` expect the 105-type modded copy of plan 1394 and fail on a smaller one, as before).
