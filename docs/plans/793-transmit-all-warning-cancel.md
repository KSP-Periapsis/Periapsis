# Plan 793: Transmit all warns first and turns into Cancel while it sends

**Fixes:** known-bugs entry "Transmit All: no warning, and no cancel while sending" (removed).

## Problem

An antenna's "Transmit all" (plan 773) sent at once. The original asks before sending data worth less transmitted than
recovered (its "Warning!" dialog, answers "Transmit Anyway" / "Cancel", install localization `#autoLOC_236416`,
`#autoLOC_236426`, `#autoLOC_236427`) and shows a charge warning when the antenna cannot finish. Nor could the queue be
stopped once started.

## Change

- `sim`: `AssessTransmitAll` (results sendable, how many are worth less sent than recovered by `ScienceValueEstimate`,
  science if sent and if recovered, EC the packets need against the pool) with a `Message` for either warning.
  `IsTransmittingThrough`, `CancelTransmitAll` (removes every job of the antenna; the one under way banks its sent share
  as `CancelTransmission` does for a flat battery, the waiting ones stay aboard) and the part action
  `ScienceTransmitAllCancel`, offered in place of "Transmit all" while a job runs through the antenna.
- `godot`: `PartWindows` asks (`ConfirmDialog`, "Warning!" / "Transmit Anyway") when `AssessTransmitAll(...).Message` is set;
  `ExecuteAction` itself stays direct so scripts and tests are unchanged.

## Outcome

Tests (`ScienceTransmitAllTests`): the value warning (goo at 0.3 is 1 of 2 worth less; a full-scalar result none), the
charge warning (needed over available), cancel (job count 0, first result keeps the remainder, the others untouched, no
further draw, the button returns). Harness `-harness science -science-script transmitall` asks, declines, confirms,
shows Cancel, cancels, sends again: all checks pass.
