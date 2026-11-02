# Task 1394: Contract Configurator census (investigation)

Done (this plan is a record, not an implementation brief):
1. Branch `1394-contract-configurator-census` from `origin/main`.
2. Instruments `docs/analysis-tools/installprobes/ContractCensus.cs` and `ContractRank.cs` (modes `contract-census`, `contract-rank`).
3. Census on the temp modded install (156 cfg parsed, 102 contract types, 9 groups), the feature tables, the mapping to `sim/Contracts`, the ranked slices: `1394-contract-configurator.md`.
4. `backlog/mod-support-queue.md` item 1 removed.

Next (each its own plan, owner go-ahead needed): A data model, validator, expression language; B runtime tree and base parameters; C kerbals and passengers; D waypoints and orbits; E dialogs and spawned vessel; F science subjects; G SCANsat. See section 7 of the plan.

Rerun: `dotnet run --project docs/analysis-tools/installprobes -- <modded install> contract-census <scratch>/census.tsv`, then `... contract-rank <scratch>/census.tsv`.
