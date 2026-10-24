# 596 - A decoupler-only stage shows the TWR of the engines still burning

Owner report 2026-10-24: the stage that drops the boosters (only decouplers in it) showed no TWR, though the core engine lit earlier keeps burning.

## Diagnosis

`StageWalk.Walk` already carries lit, still-attached engines into later stages (plan 365), so their delta-v and thrust were right. `EditorStageAnalysis.Analyse` gated the TWR on the stage's own engine parts (`engineParts.Count > 0`), so a stage with none showed 0.

## Change

`EditorStageAnalysis.Analyse` gates the TWR on the walk's thrust (`thrustN > 0`): any burning engine counts, a stage with no burning engine shows none. The flight stage readout has its own cumulative-engines rule and is unchanged.

## Outcome

Test `Stage_analysis_decoupler_only_stage_shows_twr_of_carried_core_engine` (pod, large tank, core engine and a side decoupler with a tank and engine, both engines at stage 2): stage 2 dV 1621, TWR 0.57 (vac 2.33); the decoupler stage 1 dV 1651, TWR 0.58 (vac 2.36), before 0 and 0. Total delta-v unchanged by the gate (it only touches the TWR). Existing stage-analysis tests pass.
