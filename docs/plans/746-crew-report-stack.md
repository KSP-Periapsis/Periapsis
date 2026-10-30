# 746 - Crew reports run back to back in a pod

**Status:** DONE (2026-10-29). **Plan 760 (2026-10-30) narrows it**: the move into the container still happens, but only for a report of a different subject; the same subject is refused.

## Cause
Plan 703 exempted the crew report from the one-result-per-subject rule, but the pod's module still held a single result, so its button greyed out ("holds a result") until the player took the data out. The original needed an EVA walk (take, put back) to get several.

## Change
- `DemoFreePlaySession.ScienceRun.cs`: `ExperimentRunRefusal` lets a crew report module that holds a result run again when the part's container takes the held result (`CrewReportCanStack`); `RunExperiment` first moves the earlier result into the part's container. Other experiments are unchanged. A part with the experiment but no container keeps the old refusal (none exists in the install: 15 of 15 have one).
- `DemoFreePlaySession.CrewReport.cs`: the Crew window's run runs the next report when stacking applies, and opens the review only when it cannot.
- Collect All, transmission, review, recovery and EVA take already read the module and the container (`AllData`), so they handle every stacked report.
- Tests: `Science703Tests` (three back to back, transmit one, Collect All takes the rest, goo still refuses), `Ui412Tests`, `Science405Tests`; harness `science` step "the crew report button stays enabled after the first report".
