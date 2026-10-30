# 703 - Science: stacking crew reports, Collect All, transmission charge

**Status:** DONE (2026-10-28). **Plan 760 (2026-10-30) reverses the stacking half**: the crew report is no longer exempt from the one-result-per-subject rule for the same subject; Collect All and the charge changes stand.
**Fixes:** known-bugs entries "Science: a second crew report can no longer be stored" (both halves: the second report and the storage unit's Collect All) and "Science: transmission takes its electric charge in one chunk at the end" (deleted from the list).

## Cause
- Plan 418's one-result-per-subject rule (`HeldSubject`) refused a second crew report of the same subject on the whole vessel. Before plan 648 the old flow (dialog opened, Keep, run again) hid it; with the toast flow the refusal shows. Owner design choice 2026-10-27: crew reports are exempt (docs/33 section 11).
- Collect All took only `dataIsCollectable` results; the pod's crew report module states no such flag, so a report still held by the pod's experiment was never gathered (one stored in the pod's container was, since plan 598), and duplicates of a stacked report were discarded.

## Change
- `DemoFreePlaySession.ScienceRun.cs`: `SubjectStacks` (subject of `crewReport`) makes `HeldSubject` and Collect All's duplicate test ignore it; `CollectAllTakes` adds the crew report to what Collect All gathers.
- `DemoFreePlaySession.ScienceTransmit.cs`: the transmission already drew its charge per packet (measured: Science Jr., goo, charge falls 12 EC per second over the 4 s). What was missing was the original's ending: when a packet cannot be paid the transmission is cancelled (`CancelTransmission`); the packets already sent are banked as a partial transmission (their share of the data and value), the rest of the data stays in its holder, and a message says so. The "waiting for charge" state is gone.
- Tests: `Science703Tests` (stacking and Collect All, packet-by-packet charge, cancel keeps the rest); `Science418Tests` and `Science405Tests` updated for the new rules.
