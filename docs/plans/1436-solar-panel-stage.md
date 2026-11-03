# 1436: a stage with only solar panels vanishes

Owner report 2026-11-03: solar panels put alone in a stage, the stage disappears.

## Cause

The editor keeps the stage (`EditorAssemblyDraft` stage slots, `EditorStaging.FilterShowable` shows a deployable panel as a dimmed secondary part). The flight stage stack
(`StageStack.BuildStageStack`) skipped every stage that held no engine, decoupler or parachute, so a panel-only stage had no row in flight, and pressing it deployed nothing
(staging only armed engines, chutes and fairings and cut decouplers).

## Decision (owner, 2026-11-03)

The original game does not let a deployable solar panel be staged (its module has no stage action). Putting one in a stage is our own improvement; it stays. Recorded as an
owner design choice over the original: a stage with panels keeps its row and pressing it deploys them.

## Change

- `PartStagingEligibility.IsDeployableSolarPanel` (module with an `animationName`, the same test as `IsActionGroupCandidate`).
- `StageStack`: a deployable panel counts toward its stage; the row stays and shows one generic (Unknown) icon group with the count.
- `DemoFreePlaySession` stage press: panels of the fired stage start extending (`SetDeployState`).

## Tests

`StagedSolarPanelTests` (flight: row present, press deploys), `EditorStagingTests.A_stage_holding_only_a_solar_panel_stays_through_syncs_and_is_shown`.
