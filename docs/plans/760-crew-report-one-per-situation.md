# 760 - A vessel holds one crew report per situation

**Status:** DONE (2026-10-30). Owner report, approved.

## Cause
Plan 703 exempted the crew report from plan 418's one-result-per-subject rule (`SubjectStacks`), so a pod could run several reports of the same subject (body + situation + biome). The owner wants back-to-back reports of different situations only (plan 746's move into the pod's container), one per subject on the vessel.

## Change
- `DemoFreePlaySession.ScienceRun.cs`: `SubjectStacks` removed; `HeldSubject`, the Collect All duplicate flags and boarding's duplicate test treat the crew report like every other experiment. `ExperimentRunRefusal` still lets a crew report module that holds a result of another subject run (`CrewReportCanStack`); a same-subject run reaches the plan 418 refusal "You already have a crew report from ... aboard".
- `DemoFreePlaySession.CrewReport.cs`: the Crew window's run opens the review only for "holds a result"; the duplicate refusal is returned.
- `godot/Scripts/ScienceCheck.cs`: the harness step now expects the run button disabled after the first report in the same situation.
- Docs: `docs/33` section on duplicates, notes on plans 703 and 746.
- Tests: `Science703Tests` (same situation refused in the experiment and in storage; three situations all held, Collect All takes each), `Science418Tests`, `Science405Tests`, `Ui412Tests` updated.
