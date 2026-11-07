# Plan 1520: launch clamps default into the launch stage

**Status:** done. **Branch:** 1520-clamp-launch-stage.

## Problem
Owner wish 2026-11-07: a launch clamp placed in the editor should by default go into stage 0, the stage the first press fires, not a stage of its own.

## Diagnosis
`EditorStaging.AutoStagePrimaryParts` treated a clamp as a decoupler: it got a fresh stage (`AddStage`), or shared one with a directly node-connected engine. Numbering: the raw-highest stage fires first and is displayed "Stage 0" (`EditorStaging.DisplayNumber`). The original's stock crafts release their clamps with the first engines (`StagingOrder392Tests` counts clamps released at the first press), so the launch stage is the right default.

## Change
- A clamp (`LaunchClampData.HasClamp`, both the stock and the modded module) is staged into `FindOrCreateLaunchStage`: the raw-highest stage, or a new one when there is no stage yet or the top stage holds only parachutes (their stage fires last).
- A clamp never pairs with an engine in `FindDecouplerEnginePartner`'s use (it keeps no stage of its own with it).
- `OrderBoostersAndDecouplers` treats a top stage of engines and clamps as engines-only, so the first engine placed after a clamp joins its stage.
- After the ordering, a clamp staged in the call, or an auto-placed clamp alone in a clamp-only stage, is moved to the (possibly new) top stage, so an engine or decoupler staged in the same call cannot leave it below. Symmetry copies move with it (`AssignStage` fans over the group).
- A craft that arrives with its parts (a loaded file) is untouched: a clamp with a file stage keeps it, one without stage info stays unstaged. A clamp the player dragged to another stage among other parts stays there.

## Tests
`LaunchClampStage1520Tests`: clamp after the engine, both in one pass, clamp before any engine, a symmetry set of three clamps, a parachute added afterwards, clamp beside only a parachute stage, loaded craft with and without stage info. Quick tier and the staging tests (`SrbStaging411`, `EditorStaging*`, `FuelFlowAsparagus365`) pass. No harness scenario: the rule is pure `sim/` and the unit fixture measures the stage numbers directly.
