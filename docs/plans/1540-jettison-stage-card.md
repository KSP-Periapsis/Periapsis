# Plan 1540: a stage card for a part whose only stage action is a jettison

**Branch:** `1540-jettison-stage-card`. **Task doc:** `1540-jettison-stage-card-task.md`. **Builds on:** 1534 (`ModuleMultiJettison`, the generic debris spawn), 052 (stage icons), 1436 (a staged deployable keeps its row).

## 1. Problem

Plan 1534 reported `-harness staging` failing on its modded craft (a pod over `nfe-reactor-25-1`): no stage cards. `StageStack.BuildStageStack` only counts engines, decouplers, parachutes and deployable panels, so a staged part whose module lets go of named objects made no row, and the stage list showed nothing for it (the press still fired it).

## 2. Check that 1534 did not regress the stock scenario

`-harness staging` (stock install, Kerbal X) on `65255421^` and on `origin/main`: both `pass = true`, 8 cards before the first stage, 8 after, 7 after the second (unchanged). No regression.

## 3. Change

`BuildStageStack` counts a part with `ModuleBehaviourRegistry.ObjectJettisonOf(def)` (and not the released piece, `JettisonOnly`) as `JettisonCount`; the row exists for it, and its icon group is `DecouplerRadial` (the panels leave sideways; the original gives a decoupler-like card). No new classifier kind: the existing atlas cell is reused. `IsActionGroupCandidate` is unchanged (still offered dimmed in the editor).

## 3b. The stage card's blue bar did not follow the Δv text (owner report 2026-11-07)

Cause: the bar drew `StageStackRow.FuelFraction`, the fuel share of the tank group that drops next (plan 085), while the text is the stage's Δv from the stage walk. Fuel is not linear in Δv (a log), the drop group is not the whole feed set, and an empty top group reads 0 on purpose (the "time to stage" cue) while the lower tanks the engine still draws from hold Δv: the owner's "1k Δv left and the bar is gone".

Change: `StageStackRow.DeltaVFraction` (the Δv now over the most that stage was seen to have, kept per stage and per vessel pid in the session), set where the Δv is merged into the rows; `StageStackView` draws it, falling back to `FuelFraction` when the Δv is unknown. Limit: a flight resumed mid-burn has no earlier maximum, so its bar starts full for the stage. `FuelFraction` itself is unchanged (icons, IVA gauges and the dry state still use it).

## 4. Verification

Unit: `MultiJettisonTests.Install_a_staged_jettison_only_part_gets_a_decoupler_like_stage_card_until_it_has_gone` (modded copy). Harness numbers: see the task doc.
