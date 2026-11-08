# Task 1579: contract texts show their DATA values

Branch `1579-contract-text-data-placeholders`. Change: `ConfigWorld.Localize`, `ContractTexts.Template`, `ConfigContractMaker.ResolveText`, `ConfigRows.TitleOf`,
`DemoFreePlaySession.ConfigContracts`. Tests: `ConfigContractTextTests` (probe pack with DATA_EXPAND; unresolvable text refuses the offer; corpus pass,
`PERIAPSIS_KSP_INSTALL` = the mods install).

## Outcome
Mods install (`KSP-modtest`): it holds 3 Contract Configurator types, all SCANsat's. Before: 7 of the 12 title/synopsis/completedMessage texts of the 3 types held a
placeholder once localized (all those shown raw). After: 0 of 10 texts (title, synopsis, completed message, parameter titles) of the 2 contracts this career can
make (SCAN_Significant needs a requirement this career lacks) hold one; 0 offers refused for a placeholder. Shown: "Conduct a High Resolution Resource SCANsat
survey of Kerbin." / "Perform a simple scan of Kerbin".
