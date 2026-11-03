# Plan 1425: "Clean experiments" warns before throwing away held data

**Branch:** `1425-clean-experiments-warning`. **Task doc:** `1425-clean-experiments-warning-task.md`. **Kind:** `sim/Presentation` rule; head dialog; harness. **Fixes:** nothing in `known-bugs.md` (owner request, 2026-11-02).

## Problem

The lab's "Clean experiments" resets every resettable experiment aboard at once; a result still held in an experiment is thrown away without a word.

## Change

- `sim/Presentation/CleanExperimentsWarning.cs`: `CleanWarningRow` (part, experiment, value) and `CleanConfirmRequest` (the lab, the rows, the dialog text).
- `DemoFreePlaySession.ScienceLab.cs`: `CleanExperimentsHoldingData(vessel)` is the decision (a cleanable experiment whose module holds a result; a deployed one without data does not count). The Clean action (`AskOrCleanExperiments`) cleans at once when that list is empty, else records a `PendingCleanConfirm`; `ConfirmCleanExperiments()` runs the clean, `CancelCleanExperiments()` drops it. `CleanExperiments` itself is unchanged.
- `godot/Scripts/Hud.cs`: `TickCleanConfirm` shows the existing kit `ConfirmDialog` ("Clean experiments?", one line per experiment: part, result title, Mits; Clean / Cancel, Escape cancels) while the session has a pending question.

## Tests

`Science405LabTests`: asks first and Cancel keeps the data, Clean throws it away; cleans at once when nothing holds data. Harness `-harness science -science-script lab` (craft with a pod, the lab and an antenna): the question names the pod and the held crew report, the data stays while asking, Cancel keeps it, Clean removes it; picture `science-clean-confirm.png`. The script's last two checks (lab science sent and banked) fail the same way without this change on the test craft used.
