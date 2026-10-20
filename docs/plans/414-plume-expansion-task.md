# 414 task - Plumes expand in thin air

Read `docs/plans/414-plume-expansion.md`, plans 322, 377, 385.

Blocks:
1. `sim/Presentation/ExhaustRules.cs`: `IspRatio`, `NozzleOptimisation`, `NozzleExitPressureAtm`, `Expansion`, `ExpandedSpread`; optional optimisation on `EvaluateFromThrust`; `Expansion` field on `PlumeParameters`.
2. `godot/Scripts/PlumeNodes.cs`: optimisation per plume from the part definition; pass to `EvaluateFromThrust` for non-flame, non-ring plumes; `expand` uniform; `PERIAPSIS_PLUME_EXPAND_OLD`.
3. `godot/Scripts/EffectShaders.cs`: `expand` uniform, softer rim and tail.
4. Gallery `PlumeCensus.Expansion.cs`; tests `PlumeExpansion414Tests`.

Acceptance: pad plume unchanged; vacuum Reliant/Swivel fan about 6 x the bell, Terrier/Poodle about 1.8 x; aerospike unchanged; `dotnet test` green; no commit by the implementer.
