# Plan 1583: dragging a manoeuvre node keeps it on its revolution and patch

**Reported (owner, 2026-11-08):** moving a node resets its "next orbit" status.

## Problem

A node stepped one orbit later (plan 791) sits one period after the start of its pre-burn path. The map's pick path for that node is one sampled revolution, so a drag
(`ManoeuvreEditor.Retime`) took the UT of the nearest point on it, which is always in the first revolution: the node jumped back. A drag could also hop from the path's own
first segment onto a later patch (plan 1562) of the same path index.

## Change

- `ManoeuvreEditing.RevolutionShift(nodeUt, pathStartUt, period)`: whole periods the node lies past the loop's start.
- `ManoeuvreEditor.BeginRetimePatch` (at drag start) records the patch the node is on (a later patch covering its time, else the first segment) and the shift; `Retime` adds the
  shift to the hit and only picks on that patch (`TryFindOnLines(..., onlyPatchOf)`). Dragging past the seam wraps within the same revolution.

## Outcome

Unit tests in `ManoeuvreOrbitStepTests` (shift per revolution, step-then-drag). godot builds with 0 warnings. No interactive harness run: the existing manoeuvre scenario drags
a first-revolution node only; the logic is the pure shift above.
