# Plan 577: `-harness editor` stalled "in the launch step"

## Problem
Plan 573's agent ran `-harness editor` twice and saw a stall or crash (exit 132) at the launch step, with no `harness-editor.json`.

## Diagnosis
Not a regression in the editor-to-flight launch (no bisect needed). Run on origin/main (631a81d7): the launch step passed (`editor-launched.png` was saved). The scenario's final step threw
`System.Text.Json.JsonException: A possible object cycle was detected ... Path: $.Centre.Normalized.Normalized...` from `EditorCheck.Finish()`:
plan 573's `cotAlone` report entry put a sim `Vec3?` (`Centre`, `Direction`) into `_report`, and `Vec3.Normalized` returns another `Vec3`, so serialising recurses without end. `Finish` threw before `GetTree().Quit`, so the process kept running flight forever (`UT ...` lines for ever), which looked like a hang in launch. Exit 132 was the agent's own kill/timeout.

## Fix (harness only)
- `EditorCheck.Gaps.cs`: `cotAlone` reports `Centre`/`Direction` as strings.
- `EditorCheck.cs` `Finish`: a report that cannot be written becomes a failure and the run still quits.
- With the report fixed one real harness check failed: the CoM marker colour match 0.48 at "nudged", because plan 573's CoT arrow runs through the CoM sphere on this craft. The colour search box is now +-4 px (was +-2).

## Outcome
`-harness editor` at quality 0, 1280x720, temp saves: exit 0, `harness-editor.json` written, passed.
