# 870 - Transfer to target: task

Plan: `870-transfer-to-target.md`. Branch `870-transfer-to-target`. Do not start before the owner explicitly says to implement. Owner decisions 2026-11-01 are in the plan: vessel target = departure node only (no intercept search); a vessel around another body is refused; the row is labelled just "Target" (a body target is that body; body rows unchanged); no plane change. Read AGENTS.md "Agent working rules" first; work in a worktree.

## Steps

1. `sim/Vessel/HohmannPlanner.cs`: add `TryPlanToOrbit` (same-dominant-body vessel target via `TransferAim.TryAim` with the target's elements, no SOI offset search; refusals for another body, landed, hyperbolic, same orbit). Reuse the result record; add what the vessel wording needs (target kind, name optional). Do not change `TryPlanToBody`'s behaviour.
2. `sim/Presentation/DemoFreePlaySession.cs` (+ `.Target.cs`): `TransferTargetStatus()`, `TryPlanToTarget(...)` (body -> `TryPlanHohmannTo`, vessel -> `TryPlanToOrbit`, add the departure node, set `LastHohmannPlan`, `PlannedTransferDepartureUt`). Keep `SuggestedTransferTarget`.
3. `sim/Presentation/FlightToolRules.cs` (`TransferToolModel`): wording for a vessel target (result, closest-approach line, refusal texts). No rules in the Godot file.
4. `godot/Scripts/Ui/TransferPanel.cs`: the Target row (toggle in the same group, disabled with the refusal as tooltip and caption), Plan transfer through `TryPlanToTarget`. Use `UiKit` helpers; name controls (`TargetRow`) for the harness.
5. Tests: `tests/Periapsis.Sim.Tests/HohmannPlannerTargetTests.cs` (the numbers in the plan's check section) and session tests in the existing transfer test class; harness `TransferCheck` extended as in the plan.
6. Docs: `docs/00-project-plan.md` line with the numbers; remove nothing else.

## Acceptance

Plan's "Check by numbers" all pass; quick tier green (two `Passed!` lines come from the orchestrator's full run, not yours); `godot/` and `sim/` build with 0 new warnings; `TransferCheck` run with `--max-fps 30 --audio-driver Dummy`, temp `-saves`. Leave the work uncommitted and report.
