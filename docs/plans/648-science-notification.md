# 648 - Science result is a notification, not a dialog

Owner design choices, 2026-10-24 (improve on the original, recorded as such):

1. Running an experiment (part window, action group, crew report, EVA report) no longer opens the science results dialog. It posts a
   Science message with a toast: "<experiment> recorded - <body>, <situation>, <science> science" (the science figure only in a game that
   earns it). The result stays in the part; the part's window ("Review data" / the module's review name) and the pod's "Review stored data"
   open the existing dialog (keep, transmit, reset, discard, ...).
   A science post that asks for a toast gets one in sandbox too (`CareerToasts.Qualifies`), since the toast is the only sign of the run.
2. The plane building is called the Hangar: the pause menu's "Revert to SPH" is "Revert to Hangar", also the flight report's button and the
   revert confirmation title. "Revert to VAB" is unchanged.

## Outcome

- `RunExperiment` posts the toast and enqueues no dialog. Tests that read the dialog after a run now press the review action first
  (`Science405/406/418`, `Ui412`); `Science418` has a toast test.
- `-harness science` (pad, eva) presses Review data before reading the dialog and checks the notification.
